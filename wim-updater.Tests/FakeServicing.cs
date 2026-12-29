using System.IO;
using wim_updater.Services;

namespace wim_updater.Tests;

/// <summary>Stands in for DISM: records calls, tracks what's mounted, and fails where told to.</summary>
internal sealed class FakeServicing : IImageServicing
{
    private readonly List<string> _mounted = [];
    private readonly HashSet<string> _packages = ["base"];

    public List<string> Calls { get; } = [];

    /// <summary>Runs before each call, named as it appears in <see cref="Calls"/>. Throw to make that call fail.</summary>
    public Action<string> Before { get; set; } = _ => { };

    public string? LogPath { get; set; }

    public IReadOnlyList<ImageEdition> GetEditions(string wimPath) => [];

    public void ExportEdition(string sourceWim, int index, string destinationWim, Action<double> progress, CancellationToken token)
    {
        Record($"export {index}", token);
        File.WriteAllText(destinationWim, "exported");
    }

    public void Mount(string wimPath, string mountDir, Action<double> progress, CancellationToken token)
    {
        Record("mount", token);
        _mounted.Add(mountDir);
    }

    /// <summary>Updates DISM claims to install but doesn't.</summary>
    public HashSet<string> SilentlySkipped { get; } = [];

    public void AddPackage(string mountDir, string packagePath, Action<double> progress, CancellationToken token)
    {
        var name = Path.GetFileName(packagePath);
        Record($"add {name}", token);
        if (!SilentlySkipped.Contains(name))
        {
            _packages.Add(name);
        }
    }

    public IReadOnlySet<string> GetPackages(string mountDir) => _packages.ToHashSet();

    public void CleanUpComponents(string mountDir, Action<double> progress, CancellationToken token) =>
        Record("cleanup", token);

    public void Commit(string mountDir, Action<double> progress)
    {
        Record("commit", CancellationToken.None);
        _mounted.Remove(mountDir);
    }

    public void Discard(string mountDir)
    {
        Record("discard", CancellationToken.None);
        _mounted.Remove(mountDir);
    }

    public IReadOnlyList<string> GetMountedDirectories() => [.. _mounted];

    public void PretendMounted(string mountDir) => _mounted.Add(mountDir);

    private void Record(string call, CancellationToken token)
    {
        Calls.Add(call);
        Before(call);
        token.ThrowIfCancellationRequested();
    }
}
