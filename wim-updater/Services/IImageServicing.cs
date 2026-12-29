namespace wim_updater.Services;

public sealed record ImageEdition(int Index, string Name, string Version, string Architecture)
{
    public string Details => $"{Version} · {Architecture}";
}

/// <summary>The DISM operations an update needs. Every call blocks, so call from a background thread.</summary>
public interface IImageServicing
{
    /// <summary>Where DISM writes its own log.</summary>
    string? LogPath { get; set; }

    IReadOnlyList<ImageEdition> GetEditions(string wimPath);

    void ExportEdition(string sourceWim, int index, string destinationWim, Action<double> progress, CancellationToken token);

    void Mount(string wimPath, string mountDir, Action<double> progress, CancellationToken token);

    void AddPackage(string mountDir, string packagePath, Action<double> progress, CancellationToken token);

    /// <summary>The name and state of every package in the image.</summary>
    IReadOnlySet<string> GetPackages(string mountDir);

    void CleanUpComponents(string mountDir, Action<double> progress, CancellationToken token);

    void Commit(string mountDir, Action<double> progress);

    void Discard(string mountDir);

    IReadOnlyList<string> GetMountedDirectories();
}
