using System.IO;
using wim_updater.Services;
using Xunit;

namespace wim_updater.Tests;

public sealed class UpdateRunnerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("wim-updater-tests").FullName;
    private readonly FakeServicing _dism = new();
    private readonly CancellationTokenSource _cancel = new();
    private readonly StepLog _steps = new();

    private string Source => Path.Combine(_root, "install.wim");
    private string Output => Path.Combine(_root, "out", "updated.wim");
    private string WorkRoot => Path.Combine(_root, "work");

    public UpdateRunnerTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "out"));
        File.WriteAllText(Source, "original");
        File.WriteAllText(Path.Combine(_root, "a.msu"), "");
        File.WriteAllText(Path.Combine(_root, "b.msu"), "");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private UpdateRunner Runner => new(_dism, WorkRoot, workspaceBytes: 0);

    private UpdateRequest Request => new(
        Source, new ImageEdition(3, "Windows 11 Enterprise", "10.0", "x64"),
        [Path.Combine(_root, "a.msu"), Path.Combine(_root, "b.msu")],
        Output, OverwriteOutput: false, CleanUp: true);

    private UpdateOutcome Run(UpdateRequest? request = null) => Runner.Run(request ?? Request, _steps, _cancel.Token);

    private void FailAt(string call, int code = unchecked((int)0x80004005)) =>
        _dism.Before = c =>
        {
            if (c == call)
            {
                throw new ServicingException("It broke.", code);
            }
        };

    private void AssertNothingLeftBehind()
    {
        Assert.Equal("original", File.ReadAllText(Source));
        Assert.Empty(Directory.GetFileSystemEntries(WorkRoot));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "out"), "*.partial.wim"));
    }

    [Fact]
    public void Exports_the_chosen_edition_and_applies_everything_in_order()
    {
        var outcome = Run();

        Assert.Equal(UpdateStatus.Succeeded, outcome.Status);
        Assert.Equal(["export 3", "mount", "add a.msu", "add b.msu", "cleanup", "commit", "export 1"], _dism.Calls);
        Assert.Equal("exported", File.ReadAllText(Output));
        AssertNothingLeftBehind();
        Assert.Equal(UpdateRunner.PlanSteps(Request).Count, _steps.States.Count);
        Assert.All(_steps.States.Values, state => Assert.Equal(StepState.Done, state));
    }

    [Theory]
    [InlineData("export 3", false)]
    [InlineData("mount", false)]
    [InlineData("add b.msu", true)]
    [InlineData("cleanup", true)]
    [InlineData("commit", true)]
    [InlineData("export 1", false)]
    public void A_failure_at_any_point_discards_the_copy_and_saves_nothing(string failingCall, bool discards)
    {
        FailAt(failingCall);

        var outcome = Run();

        Assert.Equal(UpdateStatus.Failed, outcome.Status);
        Assert.Equal(discards, _dism.Calls.Contains("discard"));
        Assert.False(File.Exists(Output));
        Assert.Contains(StepState.Failed, _steps.States.Values);
        AssertNothingLeftBehind();
    }

    [Fact]
    public void An_update_that_DISM_silently_skips_is_a_failure()
    {
        _dism.SilentlySkipped.Add("b.msu");

        var outcome = Run();

        Assert.Equal(UpdateStatus.Failed, outcome.Status);
        Assert.Equal(["export 3", "mount", "add a.msu", "add b.msu", "discard"], _dism.Calls);
        Assert.False(File.Exists(Output));
        AssertNothingLeftBehind();
    }

    [Fact]
    public void An_update_for_another_architecture_is_refused_before_any_work()
    {
        var arm = Path.Combine(_root, "windows11.0-kb5137282-arm64-ndp481_7f67.msu");
        File.WriteAllText(arm, "");

        var outcome = Run(Request with { Packages = [arm] });

        Assert.Equal(UpdateStatus.Failed, outcome.Status);
        Assert.Contains("KB5137282 is for arm64, but this image is x64", outcome.Message);
        Assert.Empty(_dism.Calls);
    }

    [Fact]
    public void Cancelling_discards_the_copy()
    {
        _dism.Before = call =>
        {
            if (call == "add a.msu")
            {
                _cancel.Cancel();
            }
        };

        var outcome = Run();

        Assert.Equal(UpdateStatus.Cancelled, outcome.Status);
        Assert.Equal(["export 3", "mount", "add a.msu", "discard"], _dism.Calls);
        Assert.False(File.Exists(Output));
        AssertNothingLeftBehind();
    }

    [Fact]
    public void Cleanup_blocked_by_pending_operations_is_a_warning()
    {
        FailAt("cleanup", DismError.PendingOperations);

        var outcome = Run();

        Assert.Equal(UpdateStatus.Succeeded, outcome.Status);
        Assert.Contains("Cleanup was skipped", outcome.Message);
        Assert.Contains(StepState.Warning, _steps.States.Values);
        Assert.True(File.Exists(Output));
    }

    [Fact]
    public void A_copy_that_cannot_be_unmounted_is_kept_for_later_cleanup()
    {
        _dism.Before = call =>
        {
            if (call is "add a.msu" or "discard")
            {
                throw new ServicingException("It broke.", 1);
            }
        };

        Assert.True(Run().LeftMounted);
        Assert.Single(Runner.FindLeftovers());

        _dism.Before = _ => { };
        Runner.RemoveLeftovers();

        Assert.Empty(Runner.FindLeftovers());
        Assert.Empty(_dism.GetMountedDirectories());
    }

    [Fact]
    public void Removing_leftovers_ignores_other_tools_mounts()
    {
        _dism.PretendMounted(@"C:\someone-elses-mount");
        Directory.CreateDirectory(Path.Combine(WorkRoot, "crashed", "mount"));

        Runner.RemoveLeftovers();

        Assert.Empty(Runner.FindLeftovers());
        Assert.DoesNotContain("discard", _dism.Calls);
    }

    [Fact]
    public void Refuses_to_write_over_the_source()
    {
        var outcome = Run(Request with { OutputWim = Source.ToUpperInvariant(), OverwriteOutput = true });

        Assert.Equal(UpdateStatus.Failed, outcome.Status);
        Assert.Empty(_dism.Calls);
        Assert.Equal("original", File.ReadAllText(Source));
    }

    [Fact]
    public void Replaces_an_existing_output_only_when_confirmed()
    {
        File.WriteAllText(Output, "existing");

        Assert.Equal(UpdateStatus.Failed, Run().Status);
        Assert.Empty(_dism.Calls);
        Assert.Equal("existing", File.ReadAllText(Output));

        Assert.Equal(UpdateStatus.Succeeded, Run(Request with { OverwriteOutput = true }).Status);
        Assert.Equal("exported", File.ReadAllText(Output));
    }

    private sealed class StepLog : IUpdateReporter
    {
        public Dictionary<int, StepState> States { get; } = [];
        public void StepChanged(int step, StepState state, string? detail) => States[step] = state;
        public void Progress(int step, double fraction) { }
        public void CancellableChanged(bool cancellable) { }
    }
}
