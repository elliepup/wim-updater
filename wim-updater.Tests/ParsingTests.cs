using wim_updater.Models;
using wim_updater.Services;
using Xunit;

namespace wim_updater.Tests;

public class ParsingTests
{
    [Theory]
    [InlineData("[==========                 18.4%                          ] ", 0.184)]
    [InlineData("[==========================100.0%==========================] ", 1.0)]
    [InlineData("The operation completed successfully.", null)]
    [InlineData("Error: 0x800f0806", null)]
    public void Reads_dism_progress(string line, double? expected) =>
        Assert.Equal(expected, DismImageServicing.ParseProgress(line));

    [Theory]
    [InlineData(@"C:\x\windows11.0-kb5043080-x64_953449672073f8.msu", "KB5043080")]
    [InlineData(@"C:\kb1234567\custom.cab", "custom")]
    public void Names_updates_by_kb_number(string path, string expected) =>
        Assert.Equal(expected, UpdateFile.TitleFor(path));

    [Theory]
    [InlineData("windows11.0-kb5043080-x64_953449672073f8.msu", "x64")]
    [InlineData("windows11.0-kb5137282-arm64-ndp481_7f67.msu", "arm64")]
    [InlineData("custom.cab", null)]
    public void Reads_architecture_from_the_file_name(string path, string? expected) =>
        Assert.Equal(expected, UpdateFile.ArchitectureOf(path));

    [Theory]
    [InlineData(740, 0x800702E4)]
    [InlineData(unchecked((int)0x800F0806), 0x800F0806)]
    public void Normalises_exit_codes(int exitCode, uint expected) =>
        Assert.Equal(expected, unchecked((uint)DismError.FromExitCode(exitCode)));
}
