using System.IO;
using System.Text.RegularExpressions;

namespace wim_updater.Models;

public sealed partial record UpdateFile(string Path, string Size)
{
    /// <summary>Extra detail for the list, such as bundled prerequisites.</summary>
    public string? Note { get; init; }

    public string Title => TitleFor(Path);
    public string FileName => System.IO.Path.GetFileName(Path);

    public static UpdateFile FromPath(string path) =>
        new(path, FileManager.BytesToString(new FileInfo(path).Length));

    public static string TitleFor(string path) =>
        KbNumber(path) is { } kb ? $"KB{kb}" : System.IO.Path.GetFileNameWithoutExtension(path);

    /// <summary>Checkpoint updates have lower KB numbers than the updates that build on them.</summary>
    public static int? KbNumber(string path)
    {
        var match = KbPattern().Match(System.IO.Path.GetFileName(path));
        return match.Success ? int.Parse(match.Groups[1].Value) : null;
    }

    /// <summary>The architecture in a catalog file name such as "windows11.0-kb5043080-x64_9534.msu", if any.</summary>
    public static string? ArchitectureOf(string path)
    {
        var match = ArchitecturePattern().Match(System.IO.Path.GetFileName(path));
        return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
    }

    [GeneratedRegex(@"-(x64|x86|arm64)(?=[-_.])", RegexOptions.IgnoreCase)]
    private static partial Regex ArchitecturePattern();

    [GeneratedRegex(@"kb(\d{6,8})", RegexOptions.IgnoreCase)]
    private static partial Regex KbPattern();
}
