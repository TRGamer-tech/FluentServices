using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FluentServices.Services;

/// <summary>Switches on a privilege that an administrator's process has but may only use once it asked for it.</summary>
internal static class Privileges
{
    /// <summary>To restart the computer, and to have Windows do so when a service fails.</summary>
    public const string Shutdown = "SeShutdownPrivilege";

    private const int AdjustPrivileges = 0x20, Query = 0x8, Enabled = 0x2;

    /// <exception cref="ServiceException">This process does not have the privilege.</exception>
    public static void Enable(string privilege)
    {
        if (!OpenProcessToken(GetCurrentProcess(), AdjustPrivileges | Query, out SafeAccessTokenHandle token)) throw Refusal();
        using (token)
        {
            var wanted = new TokenPrivileges { Count = 1, Attributes = Enabled };
            if (!LookupPrivilegeValue(null, privilege, out wanted.Privilege)) throw Refusal();

            // Succeeds also when the token does not have the privilege, and only the error number tells.
            if (!AdjustTokenPrivileges(token, false, ref wanted, 0, 0, 0) || Marshal.GetLastWin32Error() != 0) throw Refusal();
        }
    }

    private static ServiceException Refusal() => new("", Marshal.GetLastWin32Error());

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges
    {
        public int Count;
        public long Privilege;
        public int Attributes;
    }

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool OpenProcessToken(nint process, int access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", EntryPoint = "LookupPrivilegeValueW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool LookupPrivilegeValue(string? machine, string name, out long privilege);

    [DllImport("advapi32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool AdjustTokenPrivileges(SafeAccessTokenHandle token, bool disableAll, ref TokenPrivileges wanted, int size, nint before, nint needed);
}
