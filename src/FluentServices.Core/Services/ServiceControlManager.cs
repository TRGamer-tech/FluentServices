using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FluentServices.Services;

/// <summary>The functions of advapi32.dll that <see cref="WindowsServiceStore"/> is made of, with their numbers and structures.</summary>
internal static class ServiceControlManager
{
    [Flags]
    public enum ManagerAccess
    {
        Connect = 0x1,
        EnumerateServices = 0x4
    }

    [Flags]
    public enum ServiceRights
    {
        QueryConfiguration = 0x1,
        ChangeConfiguration = 0x2,
        QueryStatus = 0x4,
        EnumerateDependents = 0x8,
        Start = 0x10,
        Stop = 0x20,
        PauseContinue = 0x40
    }

    public const int MoreData = 234;
    public const int ProcessInformation = 0;

    /// <summary>Services with a process of their own and those that share one, but no drivers.</summary>
    public const int Win32Services = 0x30;

    /// <summary>In the type of a service: it is the copy for one user of a service that Windows makes for each.</summary>
    public const int UserServiceInstance = 0x80;

    /// <summary>Services that are not stopped, those that are, or both.</summary>
    public const int ActiveState = 1, AnyState = 3;

    public const int AcceptStop = 0x1, AcceptPauseContinue = 0x2;
    public const int ControlStop = 1, ControlPause = 2, ControlContinue = 3;
    public const int AutoStart = 2, DemandStart = 3, DisabledStart = 4;
    public const int NoChange = -1;
    public const uint Never = uint.MaxValue;

    /// <summary>Before the name of a group in the list of what a service depends on.</summary>
    public const char GroupPrefix = '+';

    // The settings that came to Windows later and are read and written one by one.
    public const int ExtraDescription = 1, ExtraFailureActions = 2, ExtraDelayedStart = 3, ExtraFailureFlag = 4, ExtraTriggers = 8;

    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessStatus
    {
        public int ServiceType, State, Accepts, ExitCode, ServiceExitCode, CheckPoint, WaitHint, ProcessId, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ServiceEntry
    {
        public nint Name, DisplayName;
        public ProcessStatus Status;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PlainStatus
    {
        public int ServiceType, State, Accepts, ExitCode, ServiceExitCode, CheckPoint, WaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DependentEntry
    {
        public nint Name, DisplayName;
        public int ServiceType, State, Accepts, ExitCode, ServiceExitCode, CheckPoint, WaitHint;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ServiceSetup
    {
        public int ServiceType, StartType, ErrorControl;
        public nint CommandLine, LoadOrderGroup;
        public int TagId;
        public nint Dependencies, Account, DisplayName;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FailureActions
    {
        public uint ResetPeriod;
        public nint RebootMessage, Command;
        public int Count;
        public nint Actions;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FailureAction
    {
        public int Type;
        public uint Delay;
    }

    /// <summary>A service, or the manager of them all.</summary>
    public sealed class ServiceHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
    {
        protected override bool ReleaseHandle() => CloseServiceHandle(handle);
    }

    private const string Library = "advapi32.dll";

    [DllImport(Library, EntryPoint = "OpenSCManagerW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern ServiceHandle OpenSCManager(string? machine, string? database, ManagerAccess access);

    [DllImport(Library, EntryPoint = "OpenServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern ServiceHandle OpenService(ServiceHandle manager, string name, ServiceRights access);

    [DllImport(Library)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CloseServiceHandle(nint handle);

    [DllImport(Library, EntryPoint = "EnumServicesStatusExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool EnumServicesStatusEx(ServiceHandle manager, int level, int type, int state, nint answer, int size, out int needed, out int count, ref int next, string? group);

    [DllImport(Library, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool QueryServiceStatusEx(ServiceHandle service, int level, out ProcessStatus status, int size, out int needed);

    [DllImport(Library, EntryPoint = "GetServiceDisplayNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool GetServiceDisplayName(ServiceHandle manager, string name, [Out] char[] displayName, ref int length);

    [DllImport(Library, EntryPoint = "QueryServiceConfigW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool QueryServiceConfig(ServiceHandle service, nint answer, int size, out int needed);

    [DllImport(Library, EntryPoint = "QueryServiceConfig2W", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool QueryServiceConfig2(ServiceHandle service, int level, nint answer, int size, out int needed);

    [DllImport(Library, EntryPoint = "ChangeServiceConfigW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool ChangeServiceConfig(ServiceHandle service, int type, int startType, int errorControl, string? commandLine, string? group, nint tagId, string? dependencies, string? account, string? password, string? displayName);

    [DllImport(Library, EntryPoint = "ChangeServiceConfig2W", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool ChangeServiceConfig2(ServiceHandle service, int level, ref int value);

    [DllImport(Library, EntryPoint = "ChangeServiceConfig2W", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool ChangeServiceConfig2(ServiceHandle service, int level, ref FailureActions actions);

    [DllImport(Library, EntryPoint = "EnumDependentServicesW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool EnumDependentServices(ServiceHandle service, int state, nint answer, int size, out int needed, out int count);

    [DllImport(Library, EntryPoint = "StartServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool StartService(ServiceHandle service, int argumentCount, nint arguments);

    [DllImport(Library, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static extern bool ControlService(ServiceHandle service, int control, out PlainStatus status);
}
