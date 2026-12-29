using System.Diagnostics;
using System.IO;
using wim_updater.Services;
using Xunit;

namespace wim_updater.Tests;

public sealed class ProtectedFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("wim-updater-delete").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Deletes_read_only_hidden_and_system_files()
    {
        var target = Directory.CreateDirectory(Path.Combine(_root, "work", "Windows")).FullName;
        var file = Path.Combine(target, "protected.dll");
        File.WriteAllText(file, "");
        File.SetAttributes(file, FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System);

        ProtectedFolder.Delete(Path.Combine(_root, "work"));

        Assert.False(Directory.Exists(Path.Combine(_root, "work")));
    }

    [Fact]
    public void Removes_junctions_without_touching_what_they_point_to()
    {
        var outside = Directory.CreateDirectory(Path.Combine(_root, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "keep");
        var work = Directory.CreateDirectory(Path.Combine(_root, "work")).FullName;
        var junction = Path.Combine(work, "Documents and Settings");
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{outside}\"") { CreateNoWindow = true })!)
        {
            mklink.WaitForExit();
        }

        Assert.True(File.Exists(Path.Combine(junction, "keep.txt")));

        ProtectedFolder.Delete(work);

        Assert.False(Directory.Exists(work));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(outside, "keep.txt")));
    }
}
