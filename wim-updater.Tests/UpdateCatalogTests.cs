using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using wim_updater.Services;
using Xunit;

namespace wim_updater.Tests;

public sealed class UpdateCatalogTests : IDisposable
{
    private static readonly WindowsRelease Release = new("Windows 11", "25H2", 26200);
    private readonly string _directory = Directory.CreateTempSubdirectory("wim-updater-catalog").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static string Row(string title, string date = "12/8/2026", int id = 1) => $"""
        <tr id="00000000-0000-0000-0000-{id:D12}_R0"><td> </td><td id="x"><a href="javascript:void(0);">
          {title} </a></td><td>Windows 11</td><td>Updates</td><td> {date} </td><td>n/a</td>
          <td><span id="a_size">92.6 MB</span><span class="noDisplay" id="a_originalSize">97073543</span></td><td></td></tr>
        """;

    private static string Fields(string url, string name, string sha256 = "aGFzaA==", int index = 0) => $"""
        downloadInformation[0].files[{index}].url = '{url}';
        downloadInformation[0].files[{index}].digest = '';
        downloadInformation[0].files[{index}].sha256 = '{sha256}';
        downloadInformation[0].files[{index}].fileName = '{name}';
        """;

    [Fact]
    public void Reads_a_cumulative_update()
    {
        var update = Assert.Single(UpdateCatalog.ParseSearch(
            Row("2026-12 Cumulative Update for Windows 11, version 25H2 for x64-based Systems (KB5143899) (26200.10253)"), Release, "x64"));

        Assert.Equal("KB5143899", update.Kb);
        Assert.Equal(UpdateKind.Windows, update.Kind);
        Assert.False(update.IsPreview);
        Assert.Equal(new DateOnly(2026, 12, 8), update.Released);
        Assert.Equal(97073543, update.Bytes);
        Assert.Equal(10253, update.Revision);
    }

    [Fact]
    public void Recognises_dotnet_previews()
    {
        var update = Assert.Single(UpdateCatalog.ParseSearch(
            Row("2026-11 Cumulative Update Preview for .NET Framework 3.5 and 4.8.1 for Windows 11, version 25H2 for x64 (KB5137003)"), Release, "x64"));

        Assert.Equal(UpdateKind.DotNet, update.Kind);
        Assert.True(update.IsPreview);
        Assert.Null(update.Revision);
    }

    [Theory]
    [InlineData("2026-12 Cumulative Update for Windows 11, version 25H2 for arm64-based Systems (KB5143899) (26200.10253)")]
    [InlineData("2026-12 Cumulative Update for Windows 11, version 24H2 for x64-based Systems (KB5143899) (26100.10253)")]
    [InlineData("2026-12 Safe OS Dynamic Update for Windows 11, version 25H2 for x64-based Systems (KB5135568)")]
    public void Skips_updates_that_are_not_for_the_image(string title) =>
        Assert.Empty(UpdateCatalog.ParseSearch(Row(title), Release, "x64"));

    [Fact]
    public void Tells_no_results_apart_from_a_changed_page()
    {
        Assert.Empty(UpdateCatalog.ParseSearch("<span id=\"ctl00_catalogBody_noResultText\">", Release, "x64"));
        Assert.Throws<CatalogException>(() => UpdateCatalog.ParseSearch("<html>redesigned</html>", Release, "x64"));
    }

    [Fact]
    public void Reads_the_update_and_its_prerequisite()
    {
        var files = UpdateCatalog.ParseFiles(
            Fields("https://catalog.sf.dl.delivery.mp.microsoft.com/a.msu", "windows11.0-kb5143899-x64_1.msu") +
            Fields("http://catalog.s.download.windowsupdate.com/b.msu", "windows11.0-kb5043080-x64_2.msu", index: 1));

        Assert.Equal(["windows11.0-kb5143899-x64_1.msu", "windows11.0-kb5043080-x64_2.msu"], files.Select(f => f.Name));
        Assert.All(files, file => Assert.Equal("https", file.Url.Scheme));
    }

    [Theory]
    [InlineData("https://example.com/a.msu", "a.msu", "aGFzaA==")]
    [InlineData("https://evilmicrosoft.com/a.msu", "a.msu", "aGFzaA==")]
    [InlineData("https://x.microsoft.com/a.msu", @"..\..\a.msu", "aGFzaA==")]
    [InlineData("https://x.microsoft.com/a.exe", "a.exe", "aGFzaA==")]
    [InlineData("https://x.microsoft.com/a.msu", "a.msu", "")]
    public void Rejects_untrusted_hosts_unsafe_names_and_missing_hashes(string url, string name, string sha256) =>
        Assert.Throws<CatalogException>(() => UpdateCatalog.ParseFiles(Fields(url, name, sha256)));

    [Fact]
    public async Task Downloads_once_and_reuses_the_verified_copy()
    {
        var server = new FakeServer("contents");
        var catalog = new UpdateCatalog(server);
        var file = FileWithHashOf("contents");

        var path = await catalog.DownloadAsync(file, _directory, (_, _) => { }, default);
        await catalog.DownloadAsync(file, _directory, (_, _) => { }, default);

        Assert.Equal("contents", File.ReadAllText(path));
        Assert.Equal(1, server.Requests);
    }

    [Fact]
    public async Task Replaces_a_cached_file_that_was_altered()
    {
        File.WriteAllText(Path.Combine(_directory, "a.msu"), "tampered");

        var path = await new UpdateCatalog(new FakeServer("contents"))
            .DownloadAsync(FileWithHashOf("contents"), _directory, (_, _) => { }, default);

        Assert.Equal("contents", File.ReadAllText(path));
    }

    [Fact]
    public async Task Discards_a_download_that_fails_verification()
    {
        var catalog = new UpdateCatalog(new FakeServer("corrupt"));

        await Assert.ThrowsAsync<CatalogException>(() =>
            catalog.DownloadAsync(FileWithHashOf("contents"), _directory, (_, _) => { }, default));

        Assert.Empty(Directory.GetFiles(_directory));
    }

    private static CatalogFile FileWithHashOf(string contents) => new(
        new Uri("https://x.microsoft.com/a.msu"), "a.msu",
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(contents))), null);

    private sealed class FakeServer(string body) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}
