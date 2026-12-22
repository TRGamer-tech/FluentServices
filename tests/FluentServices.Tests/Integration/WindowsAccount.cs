using System.Security.Principal;

namespace FluentServices.Tests.Integration;

/// <summary>The Windows account the tests run as.</summary>
internal static class WindowsAccount
{
    public static bool IsElevated
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return false;
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}
