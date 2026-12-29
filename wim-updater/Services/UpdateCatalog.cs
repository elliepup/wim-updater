using System.Buffers;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace wim_updater.Services;

public enum UpdateKind { Windows, DotNet }

/// <param name="Revision">The part after the dot in "26200.10253", when the title gives it.</param>
public sealed record CatalogUpdate(
    string Id, string Kb, UpdateKind Kind, bool IsPreview, DateOnly Released, long Bytes, int? Revision);

public sealed record CatalogFile(Uri Url, string Name, string? Sha256, string? Sha1);

public sealed class CatalogException(string message) : Exception(message);

public interface IUpdateCatalog
{
    /// <summary>Cumulative updates for one release and architecture, newest first.</summary>
    Task<IReadOnlyList<CatalogUpdate>> SearchAsync(WindowsRelease release, string architecture, CancellationToken token);

    /// <summary>The update's own file and any prerequisites it needs.</summary>
    Task<IReadOnlyList<CatalogFile>> GetFilesAsync(CatalogUpdate update, CancellationToken token);

    /// <summary>Downloads and verifies a file, or reuses a verified copy. Reports bytes received and the total.</summary>
    Task<string> DownloadAsync(CatalogFile file, string directory, Action<long, long?> progress, CancellationToken token);
}

/// <summary>
/// Reads the Microsoft Update Catalog website. It has no API, so this parses its pages; if Microsoft
/// changes them, searches fail with a clear message and updates can still be added by hand.
/// </summary>
public sealed partial class UpdateCatalog : IUpdateCatalog
{
    private const string Site = "https://www.catalog.update.microsoft.com";
    private const string PageChanged = "The Update Catalog's page wasn't in the expected format. Download the updates in a browser and add the files instead.";
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;

    public UpdateCatalog() : this(new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        DefaultProxyCredentials = CredentialCache.DefaultCredentials
    })
    {
    }

    public UpdateCatalog(HttpMessageHandler handler)
    {
        // Downloads can take a long time, so each request and read has its own limit instead.
        _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US");
    }

    public async Task<IReadOnlyList<CatalogUpdate>> SearchAsync(WindowsRelease release, string architecture, CancellationToken token)
    {
        // Results come 25 to a page, so search for each kind separately to get enough of both.
        var target = $"{release.Product} version {release.Version} {architecture}";
        var pages = await Task.WhenAll(
            GetPageAsync($"Cumulative Update {target}", token),
            GetPageAsync($"Cumulative Update .NET Framework {target}", token));

        return pages
            .SelectMany(html => ParseSearch(html, release, architecture))
            .DistinctBy(update => update.Id)
            .OrderByDescending(update => update.Released)
            .ThenByDescending(update => update.Revision ?? 0)
            .ToList();
    }

    public async Task<IReadOnlyList<CatalogFile>> GetFilesAsync(CatalogUpdate update, CancellationToken token)
    {
        var ids = JsonSerializer.Serialize(new[] { new { size = 0, languages = "", uidInfo = update.Id, updateID = update.Id } });
        using var form = new FormUrlEncodedContent([new("updateIDs", ids)]);
        using var limit = Limit(token);
        using var response = await _http.PostAsync($"{Site}/DownloadDialog.aspx", form, limit.Token);
        response.EnsureSuccessStatusCode();
        return ParseFiles(await response.Content.ReadAsStringAsync(limit.Token));
    }

    public async Task<string> DownloadAsync(CatalogFile file, string directory, Action<long, long?> progress, CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, file.Name);
        if (File.Exists(path) && await MatchesAsync(path, file, token))
        {
            return path;
        }

        var partial = path + ".partial";
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(StallLimit);
            using var response = await _http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength;
            RequireSpace(directory, total);

            await using (var source = await response.Content.ReadAsStreamAsync(limit.Token))
            await using (var target = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = ArrayPool<byte>.Shared.Rent(1 << 20);
                try
                {
                    long received = 0;
                    int read;
                    while ((read = await source.ReadAsync(buffer, limit.Token)) > 0)
                    {
                        limit.CancelAfter(StallLimit);
                        await target.WriteAsync(buffer.AsMemory(0, read), limit.Token);
                        received += read;
                        progress(received, total);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                }
            }

            if (!await MatchesAsync(partial, file, token))
            {
                throw new CatalogException($"{file.Name} was damaged during download. Try again.");
            }

            File.Move(partial, path, overwrite: true);
            return path;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new CatalogException("The download stalled. Check your connection and try again.");
        }
        finally
        {
            File.Delete(partial);
        }
    }

    public static IReadOnlyList<CatalogUpdate> ParseSearch(string html, WindowsRelease release, string architecture)
    {
        var rows = RowPattern().Matches(html);
        if (rows.Count == 0)
        {
            return html.Contains("noResultText", StringComparison.Ordinal) ? [] : throw new CatalogException(PageChanged);
        }

        var forRelease = new Regex(
            $@"\b{Regex.Escape(release.Product)},? version {Regex.Escape(release.Version)}\b.*\b{Regex.Escape(architecture)}\b",
            RegexOptions.IgnoreCase);

        var updates = new List<CatalogUpdate>();
        foreach (Match row in rows)
        {
            var cells = CellPattern().Matches(row.Value)
                .Select(cell => WebUtility.HtmlDecode(TagPattern().Replace(cell.Groups[1].Value, " ")).Trim())
                .ToList();
            if (cells.Count < 7)
            {
                throw new CatalogException(PageChanged);
            }

            // Leaves out Dynamic Updates, which are for setup media and WinRE rather than the main image.
            var title = TitlePattern().Match(cells[1]);
            if (!title.Success || !forRelease.IsMatch(cells[1]))
            {
                continue;
            }

            var size = OriginalSizePattern().Match(row.Value);
            if (!DateOnly.TryParse(cells[4], CultureInfo.GetCultureInfo("en-US"), out var released) || !size.Success)
            {
                throw new CatalogException(PageChanged);
            }

            var revision = RevisionPattern().Match(cells[1]);
            updates.Add(new CatalogUpdate(
                row.Groups[1].Value,
                title.Groups["kb"].Value,
                title.Groups["dotnet"].Success ? UpdateKind.DotNet : UpdateKind.Windows,
                title.Groups["preview"].Success,
                released,
                long.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture),
                revision.Success ? int.Parse(revision.Groups[1].Value, CultureInfo.InvariantCulture) : null));
        }

        return updates;
    }

    public static IReadOnlyList<CatalogFile> ParseFiles(string html)
    {
        var files = new SortedDictionary<int, Dictionary<string, string>>();
        foreach (Match match in FileFieldPattern().Matches(html))
        {
            var index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            if (!files.TryGetValue(index, out var fields))
            {
                files[index] = fields = [];
            }

            fields[match.Groups[2].Value] = match.Groups[3].Value;
        }

        if (files.Count == 0)
        {
            throw new CatalogException(PageChanged);
        }

        return files.Values.Select(ToFile).ToList();
    }

    private static CatalogFile ToFile(Dictionary<string, string> fields)
    {
        var name = fields.GetValueOrDefault("fileName", "");
        var sha256 = NullIfEmpty(fields.GetValueOrDefault("sha256"));
        var sha1 = NullIfEmpty(fields.GetValueOrDefault("digest"));

        // The app runs as an administrator, so don't trust the page to name any path, host or unverifiable file.
        if (!Uri.TryCreate(fields.GetValueOrDefault("url"), UriKind.Absolute, out var url) ||
            !IsMicrosoftHost(url) ||
            !FileNamePattern().IsMatch(name) ||
            (sha256 is null && sha1 is null))
        {
            throw new CatalogException(PageChanged);
        }

        return new CatalogFile(new UriBuilder(url) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri, name, sha256, sha1);
    }

    private static bool IsMicrosoftHost(Uri url) =>
        url.Scheme is "https" or "http" &&
        (url.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase) ||
         url.Host.EndsWith(".windowsupdate.com", StringComparison.OrdinalIgnoreCase));

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private async Task<string> GetPageAsync(string query, CancellationToken token)
    {
        using var limit = Limit(token);
        try
        {
            return await _http.GetStringAsync($"{Site}/Search.aspx?q={Uri.EscapeDataString(query)}", limit.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new CatalogException("The Update Catalog didn't respond. Try again in a few minutes.");
        }
    }

    private static CancellationTokenSource Limit(CancellationToken token)
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(StallLimit);
        return limit;
    }

    private static async Task<bool> MatchesAsync(string path, CatalogFile file, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        var actual = file.Sha256 is not null
            ? await SHA256.HashDataAsync(stream, token)
            : await SHA1.HashDataAsync(stream, token);
        return Convert.ToBase64String(actual) == (file.Sha256 ?? file.Sha1);
    }

    private static void RequireSpace(string directory, long? bytes)
    {
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory))!);
        if (bytes > drive.AvailableFreeSpace)
        {
            throw new CatalogException(
                $"Drive {drive.Name} needs {Models.FileManager.BytesToString(bytes.Value)} free for this download.");
        }
    }

    [GeneratedRegex(@"<tr id=""([0-9a-f-]{36})_R\d+"".*?</tr>", RegexOptions.Singleline)]
    private static partial Regex RowPattern();

    [GeneratedRegex("<td[^>]*>(.*?)</td>", RegexOptions.Singleline)]
    private static partial Regex CellPattern();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"_originalSize"">(\d+)<")]
    private static partial Regex OriginalSizePattern();

    [GeneratedRegex(@"^\d{4}-\d{2} Cumulative Update(?<preview> Preview)? for (?:(?<dotnet>\.NET Framework)|Windows).*\((?<kb>KB\d+)\)", RegexOptions.IgnoreCase)]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"\(\d{5}\.(\d+)\)")]
    private static partial Regex RevisionPattern();

    [GeneratedRegex(@"downloadInformation\[\d+\]\.files\[(\d+)\]\.(url|digest|sha256|fileName)\s*=\s*'([^']*)'")]
    private static partial Regex FileFieldPattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*\.(msu|cab)$", RegexOptions.IgnoreCase)]
    private static partial Regex FileNamePattern();
}
