namespace wim_updater.Services;

/// <summary>A Windows version as the Update Catalog names it, such as "Windows 11" "25H2".</summary>
public sealed record WindowsRelease(string Product, string Version, int Build)
{
    public string Name => $"{Product} {Version}";

    /// <summary>Newest first. Add new releases here.</summary>
    public static IReadOnlyList<WindowsRelease> All { get; } =
    [
        new("Windows 11", "26H2", 26300),
        new("Windows 11", "26H1", 28000),
        new("Windows 11", "25H2", 26200),
        new("Windows 11", "24H2", 26100),
        new("Windows 11", "23H2", 22631),
        new("Windows 11", "22H2", 22621),
        new("Windows 10", "22H2", 19045)
    ];

    /// <summary>
    /// The release for a build number, or null if it isn't certain. Updated 23H2 images can still
    /// say 22621 (22H2) in the WIM header, so that build is never assumed.
    /// </summary>
    public static WindowsRelease? ForBuild(int build) =>
        build == 22621 ? null : All.FirstOrDefault(release => release.Build == build);
}
