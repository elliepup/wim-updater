using System.IO;
using System.Runtime.InteropServices;

namespace wim_updater.Services;

/// <summary>
/// Deletes folders that hold Windows system files. Cancelling a mount can leave some behind, and
/// their permissions stop even administrators from deleting them the usual way.
/// </summary>
public static partial class ProtectedFolder
{
    public static void Delete(string path)
    {
        // Administrators hold these but they start switched off. Without them this acts like a normal delete.
        EnablePrivilege("SeBackupPrivilege");
        EnablePrivilege("SeRestorePrivilege");
        DeleteTree(new DirectoryInfo(path));
    }

    private static void DeleteTree(DirectoryInfo directory)
    {
        // Windows images contain junctions to real paths such as C:\Users. Remove the link, never follow it.
        if (!directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            var everything = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
            foreach (var entry in directory.EnumerateFileSystemInfos("*", everything).ToList())
            {
                if (entry is DirectoryInfo child)
                {
                    DeleteTree(child);
                }
                else
                {
                    ClearReadOnly(entry);
                    entry.Delete();
                }
            }
        }

        ClearReadOnly(directory);
        directory.Delete(recursive: false);
    }

    private static void ClearReadOnly(FileSystemInfo entry)
    {
        if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
        {
            entry.Attributes &= ~FileAttributes.ReadOnly;
        }
    }

    private static void EnablePrivilege(string name)
    {
        const uint adjustPrivileges = 0x20;
        if (!OpenProcessToken(GetCurrentProcess(), adjustPrivileges, out var token))
        {
            return;
        }

        try
        {
            var privilege = new TokenPrivilege { Count = 1, Attributes = 2 /* enabled */ };
            if (LookupPrivilegeValue(null, name, out privilege.Luid))
            {
                AdjustTokenPrivileges(token, false, in privilege, 0, 0, 0);
            }
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivilege
    {
        public uint Count;
        public long Luid;
        public uint Attributes;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool LookupPrivilegeValue(string? system, string name, out long luid);

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustTokenPrivileges(
        nint token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, in TokenPrivilege state, uint length, nint previous, nint returned);
}
