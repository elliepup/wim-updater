namespace wim_updater.Services;

public sealed class ServicingException : Exception
{
    public ServicingException(string message, int errorCode) : base(message) => HResult = errorCode;
}

public static class DismError
{
    public const int PendingOperations = unchecked((int)0x800F0806);

    /// <summary>dism.exe exits with either an HRESULT or a plain Win32 code. Normalises both to an HRESULT.</summary>
    public static int FromExitCode(int exitCode) =>
        exitCode is > 0 and <= 0xFFFF ? unchecked((int)0x80070000) | exitCode : exitCode;

    public static string Describe(Exception error)
    {
        var explanation = unchecked((uint)error.HResult) switch
        {
            0x800F081E => "This update doesn't apply to the image. Check that it matches the image's Windows version and architecture.",
            0x800F0823 => "This update needs a newer servicing stack or an earlier update. Add the prerequisite and place it first.",
            0x800F0838 => "An earlier checkpoint update is probably missing. Download every file the Update Catalog lists for this update, and keep them in the same folder.",
            0x800F0806 => "The image has pending operations that only finish when Windows starts.",
            0x80070070 => "There isn't enough free disk space.",
            0x800702E4 => "DISM needs administrator rights. Restart the app as an administrator.",
            0x80070020 => "Another program is using a file. Close any Explorer windows or antivirus scans on the image and try again.",
            _ => null
        };

        // Ordinary .NET errors already read well; the code only helps for servicing failures.
        if (explanation is null)
        {
            return error is ServicingException or Microsoft.Dism.DismException or System.Runtime.InteropServices.ExternalException
                ? $"{error.Message.Trim()} (0x{error.HResult:X8})"
                : error.Message;
        }

        return $"{explanation} (0x{error.HResult:X8})";
    }
}
