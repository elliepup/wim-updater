using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Dism;

namespace wim_updater.Services;

public sealed partial class DismImageServicing : IImageServicing
{
    // DismApi is initialised per process, so only one operation may use it at a time.
    private readonly Lock _gate = new();

    public string? LogPath { get; set; }

    public IReadOnlyList<ImageEdition> GetEditions(string wimPath) => WithApi(() =>
        DismApi.GetImageInfo(wimPath)
            .Select(image => new ImageEdition(
                image.ImageIndex,
                string.IsNullOrWhiteSpace(image.ImageName) ? $"Image {image.ImageIndex}" : image.ImageName,
                image.ProductVersion?.ToString() ?? "Unknown version",
                DescribeArchitecture(image.Architecture)))
            .ToList());

    // The managed API has no export or component cleanup, so those two go through dism.exe.
    // Matching the usual "max" compression lets DISM copy existing data without recompressing it.
    public void ExportEdition(string sourceWim, int index, string destinationWim, Action<double> progress, CancellationToken token) =>
        RunDism(progress, token,
            "/Export-Image",
            $"/SourceImageFile:{sourceWim}",
            $"/SourceIndex:{index}",
            $"/DestinationImageFile:{destinationWim}",
            "/Compress:max",
            "/CheckIntegrity");

    public void CleanUpComponents(string mountDir, Action<double> progress, CancellationToken token) =>
        RunDism(progress, token, $"/Image:{mountDir}", "/Cleanup-Image", "/StartComponentCleanup", "/ResetBase");

    public void Mount(string wimPath, string mountDir, Action<double> progress, CancellationToken token) =>
        WithApi(() => DismApi.MountImage(wimPath, mountDir, 1, false, Callback(progress, token)));

    public void AddPackage(string mountDir, string packagePath, Action<double> progress, CancellationToken token) =>
        WithApi(() =>
        {
            using var session = DismApi.OpenOfflineSession(mountDir);
            DismApi.AddPackage(session, packagePath, ignoreCheck: false, preventPending: false, Callback(progress, token));
        });

    public IReadOnlySet<string> GetPackages(string mountDir) => WithApi(() =>
    {
        using var session = DismApi.OpenOfflineSession(mountDir);
        return DismApi.GetPackages(session)
            .Select(package => $"{package.PackageName} {package.PackageState}")
            .ToHashSet();
    });

    public void Commit(string mountDir, Action<double> progress) =>
        WithApi(() => DismApi.UnmountImage(mountDir, true, Callback(progress, CancellationToken.None)));

    public void Discard(string mountDir) => WithApi(() =>
    {
        try
        {
            DismApi.UnmountImage(mountDir, false);
        }
        catch (DismException)
        {
            // A mount that outlived a crash or reboot has to be reattached before it can be discarded.
            DismApi.RemountImage(mountDir);
            DismApi.UnmountImage(mountDir, false);
        }
    });

    public IReadOnlyList<string> GetMountedDirectories() =>
        WithApi(() => DismApi.GetMountedImages().Select(image => image.MountPath).ToList());

    /// <summary>Reads the percentage out of a dism.exe progress line such as "[=====  42.0%   ]".</summary>
    public static double? ParseProgress(string line)
    {
        var match = ProgressPattern().Match(line);
        return match.Success
            ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) / 100
            : null;
    }

    [GeneratedRegex(@"^\s*\[.*?(\d{1,3}(?:\.\d+)?)%.*\]\s*$")]
    private static partial Regex ProgressPattern();

    private static string DescribeArchitecture(DismProcessorArchitecture architecture) => architecture switch
    {
        DismProcessorArchitecture.AMD64 => "x64",
        DismProcessorArchitecture.Intel => "x86",
        _ => architecture.ToString().ToLowerInvariant()
    };

    private static DismProgressCallback Callback(Action<double> report, CancellationToken token) => progress =>
    {
        if (token.IsCancellationRequested)
        {
            progress.Cancel = true;
        }

        if (progress.Total > 0)
        {
            report(Math.Clamp((double)progress.Current / progress.Total, 0, 1));
        }
    };

    private void WithApi(Action action) => WithApi(() =>
    {
        action();
        return true;
    });

    private T WithApi<T>(Func<T> action)
    {
        lock (_gate)
        {
            if (LogPath is null)
            {
                DismApi.Initialize(DismLogLevel.LogErrorsWarnings);
            }
            else
            {
                DismApi.Initialize(DismLogLevel.LogErrorsWarnings, LogPath);
            }

            try
            {
                return action();
            }
            finally
            {
                DismApi.Shutdown();
            }
        }
    }

    private void RunDism(Action<double> progress, CancellationToken token, params string[] arguments)
    {
        token.ThrowIfCancellationRequested();

        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "dism.exe"))
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add("/English");
        if (LogPath is not null)
        {
            start.ArgumentList.Add($"/LogPath:{LogPath}");
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        lock (_gate)
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("dism.exe didn't start.");
            using var cancellation = token.Register(() =>
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // It exited first.
                }
            });

            var output = new List<string>();
            while (process.StandardOutput.ReadLine() is { } line)
            {
                if (ParseProgress(line) is { } fraction)
                {
                    progress(fraction);
                }
                else if (!string.IsNullOrWhiteSpace(line))
                {
                    output.Add(line.Trim());
                }
            }

            process.WaitForExit();
            token.ThrowIfCancellationRequested();

            if (process.ExitCode != 0)
            {
                // dism.exe prints "Error: <code>" and then the explanation.
                var error = output.FindIndex(line => line.StartsWith("Error:", StringComparison.OrdinalIgnoreCase));
                var message = error >= 0 && error + 1 < output.Count ? output[error + 1] : "DISM failed.";
                throw new ServicingException(message, DismError.FromExitCode(process.ExitCode));
            }
        }
    }
}
