using System.IO;
using System.Runtime.InteropServices;

namespace wim_updater.Services;

public sealed record UpdateRequest(
    string SourceWim,
    ImageEdition Edition,
    IReadOnlyList<string> Packages,
    string OutputWim,
    bool OverwriteOutput,
    bool CleanUp);

public enum StepState { Pending, Active, Done, Warning, Failed, Cancelled }

public enum UpdateStatus { Succeeded, Failed, Cancelled }

public sealed record UpdateOutcome(UpdateStatus Status, string Message, bool LeftMounted = false);

/// <summary>Receives progress from the thread running the update.</summary>
public interface IUpdateReporter
{
    void StepChanged(int step, StepState state, string? detail = null);
    void Progress(int step, double fraction);
    void CancellableChanged(bool cancellable);
}

/// <summary>
/// Updates one edition of a WIM. All work happens on a private copy, and the result only appears
/// at the output path once everything has succeeded, so the source is never written to.
/// </summary>
public sealed partial class UpdateRunner(IImageServicing servicing, string workRoot, long workspaceBytes = 20L << 30)
{
    public static IReadOnlyList<string> PlanSteps(UpdateRequest request) =>
    [
        "Copy the edition",
        "Mount the copy",
        .. request.Packages.Select(path => $"Install {Models.UpdateFile.TitleFor(path)}"),
        .. request.CleanUp ? ["Remove superseded components"] : Array.Empty<string>(),
        "Save changes",
        "Export the finished WIM"
    ];

    public UpdateOutcome Run(UpdateRequest request, IUpdateReporter reporter, CancellationToken token)
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        var jobDir = Path.Combine(workRoot, id);
        var mountDir = Path.Combine(jobDir, "mount");
        var workingWim = Path.Combine(jobDir, "image.wim");
        var partialOutput = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(request.OutputWim))!,
            $"{Path.GetFileNameWithoutExtension(request.OutputWim)}.{id}.partial.wim");

        var step = -1;
        var warning = "";

        void Step(Action<Action<double>> work)
        {
            step++;
            token.ThrowIfCancellationRequested();
            var current = step;
            reporter.StepChanged(current, StepState.Active);
            work(fraction => reporter.Progress(current, fraction));
            reporter.StepChanged(current, StepState.Done);
        }

        KeepAwake(true);
        try
        {
            CheckPreconditions(request, partialOutput);
            Directory.CreateDirectory(mountDir);
            reporter.CancellableChanged(true);

            Step(p => servicing.ExportEdition(request.SourceWim, request.Edition.Index, workingWim, p, token));
            Step(p => servicing.Mount(workingWim, mountDir, p, token));

            IReadOnlySet<string>? installed = null;
            foreach (var package in request.Packages)
            {
                Step(p =>
                {
                    installed ??= servicing.GetPackages(mountDir);
                    servicing.AddPackage(mountDir, package, p, token);

                    // DISM can report success without installing anything, for example when the
                    // update is for another architecture, so check that the image really changed.
                    var after = servicing.GetPackages(mountDir);
                    if (after.SetEquals(installed))
                    {
                        throw new InvalidOperationException(
                            "DISM didn't install this update. It's either already in the image, or for a different Windows version or architecture. Prerequisite files don't need their own entry; keep them in the same folder as the main update.");
                    }

                    installed = after;
                });
            }

            if (request.CleanUp)
            {
                var skipped = false;
                Step(p =>
                {
                    try
                    {
                        servicing.CleanUpComponents(mountDir, p, token);
                    }
                    catch (Exception e) when (e.HResult == DismError.PendingOperations)
                    {
                        // Some updates only finish at first boot, and DISM then refuses to clean up.
                        // The image is still good, just larger.
                        skipped = true;
                    }
                });

                if (skipped)
                {
                    warning = " Cleanup was skipped because an update finishes at first boot, so the file is larger than usual.";
                    reporter.StepChanged(step, StepState.Warning, "Skipped: an update finishes at first boot");
                }
            }

            // Interrupting a commit can corrupt the working copy.
            reporter.CancellableChanged(false);
            Step(p => servicing.Commit(mountDir, p));
            reporter.CancellableChanged(true);

            Step(p =>
            {
                servicing.ExportEdition(workingWim, 1, partialOutput, p, token);
                File.Move(partialOutput, request.OutputWim, request.OverwriteOutput);
            });

            return new UpdateOutcome(UpdateStatus.Succeeded, $"Saved to {request.OutputWim}.{warning}");
        }
        catch (Exception e)
        {
            // DISM reports cancellation as various errors, so trust the token.
            var cancelled = token.IsCancellationRequested;
            reporter.CancellableChanged(false);
            if (step >= 0)
            {
                reporter.StepChanged(step, cancelled ? StepState.Cancelled : StepState.Failed,
                    cancelled ? null : DismError.Describe(e));
            }

            var leftMounted = !TryDiscard(mountDir);
            // A failed step shows its own error, so the summary says what it means for the user.
            var message = cancelled ? "Nothing was saved. Your original WIM is unchanged."
                : step >= 0 ? $"{PlanSteps(request)[step]} didn't finish. Nothing was saved, and your original WIM is unchanged."
                : DismError.Describe(e);
            if (leftMounted)
            {
                message += " The working copy is still mounted. Restart the app to clean it up.";
            }

            return new UpdateOutcome(cancelled ? UpdateStatus.Cancelled : UpdateStatus.Failed, message, leftMounted);
        }
        finally
        {
            TryDelete(partialOutput);
            if (!MayBeMounted(mountDir))
            {
                TryDelete(jobDir);
            }

            KeepAwake(false);
        }
    }

    /// <summary>Working folders left by a run that crashed or couldn't clean up.</summary>
    public IReadOnlyList<string> FindLeftovers() =>
        Directory.Exists(workRoot) ? Directory.GetDirectories(workRoot) : [];

    public void RemoveLeftovers()
    {
        foreach (var jobDir in FindLeftovers())
        {
            var mountDir = Path.Combine(jobDir, "mount");
            if (IsMounted(mountDir))
            {
                servicing.Discard(mountDir);
            }

            Directory.Delete(jobDir, recursive: true);
        }
    }

    private void CheckPreconditions(UpdateRequest request, string partialOutput)
    {
        if (SamePath(request.SourceWim, request.OutputWim))
        {
            throw new IOException("Choose a different output file. The original WIM is never overwritten.");
        }

        if (File.Exists(request.OutputWim) && !request.OverwriteOutput)
        {
            throw new IOException($"{request.OutputWim} already exists. Choose another name.");
        }

        if (request.Packages.FirstOrDefault(path => !File.Exists(path)) is { } missing)
        {
            throw new FileNotFoundException($"Can't find {missing}.");
        }

        if (request.Packages.FirstOrDefault(path =>
                Models.UpdateFile.ArchitectureOf(path) is { } architecture &&
                !architecture.Equals(request.Edition.Architecture, StringComparison.OrdinalIgnoreCase)) is { } mismatch)
        {
            throw new InvalidOperationException(
                $"{Models.UpdateFile.TitleFor(mismatch)} is for {Models.UpdateFile.ArchitectureOf(mismatch)}, but this image is {request.Edition.Architecture}. Download the {request.Edition.Architecture} version from the Update Catalog.");
        }

        // Find out now, not an hour in, that the output folder is read-only.
        using (File.Create(partialOutput, 1, FileOptions.DeleteOnClose))
        {
        }

        Directory.CreateDirectory(workRoot);
        var needed = new FileInfo(request.SourceWim).Length + workspaceBytes;
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(workRoot))!);
        if (drive.AvailableFreeSpace < needed)
        {
            throw new IOException(
                $"Drive {drive.Name} needs about {Models.FileManager.BytesToString(needed)} free and has {Models.FileManager.BytesToString(drive.AvailableFreeSpace)}.");
        }
    }

    private bool IsMounted(string mountDir) =>
        servicing.GetMountedDirectories().Any(path => SamePath(path, mountDir));

    private bool MayBeMounted(string mountDir)
    {
        try
        {
            return Directory.Exists(mountDir) && IsMounted(mountDir);
        }
        catch (Exception)
        {
            // Never delete a folder that could be a live mount.
            return true;
        }
    }

    private bool TryDiscard(string mountDir)
    {
        try
        {
            if (Directory.Exists(mountDir) && IsMounted(mountDir))
            {
                servicing.Discard(mountDir);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else
            {
                File.Delete(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A leftover working folder is offered for cleanup on the next start.
        }
    }

    private static bool SamePath(string a, string b) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        StringComparison.OrdinalIgnoreCase);

    // Applies to the calling thread, which is the one running the whole update.
    private static void KeepAwake(bool on) =>
        SetThreadExecutionState(on ? 0x80000001 : 0x80000000);

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);
}
