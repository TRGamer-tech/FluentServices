using FluentServices.Services;
using FluentServices.Tests.Support;

namespace FluentServices.Tests.Services;

[Collection(LocalizedTextCollection.Name)]
public sealed class ServiceTextTests : IDisposable
{
    private readonly LocalizedText _english = new();

    public void Dispose() => _english.Dispose();

    private static ServiceInfo Service(string account = "", bool isPerUser = false, bool readable = true) => new(
        new ServiceStatus("svc", "Service", ServiceState.Running) { IsPerUser = isPerUser },
        readable ? new ServiceConfiguration { Startup = StartupType.Manual, Account = account } : ServiceConfiguration.Unreadable,
        ServiceProgram.Unknown);

    [Theory]
    [InlineData("LocalSystem", "Local System")]
    [InlineData("localSystem", "Local System")]
    [InlineData("", "Local System")]
    [InlineData(@"NT AUTHORITY\LocalService", "Local Service")]
    [InlineData(@"NT Authority\NetworkService", "Network Service")]
    [InlineData(@"NT SERVICE\MSSQLSERVER", @"NT SERVICE\MSSQLSERVER")]
    [InlineData(@".\martha", @".\martha")]
    public void AnAccount_GoesByTheNameWindowsConsoleShows(string account, string expected) =>
        Assert.Equal(expected, ServiceText.Account(Service(account)));

    [Fact]
    public void TheServiceOfOneUser_RunsAsThatUser() => Assert.Equal("The signed-in user", ServiceText.Account(Service("LocalSystem", isPerUser: true)));

    [Fact]
    public void AnAccountThatIsNotKnown_IsNotMadeUp() => Assert.Equal("", ServiceText.Account(Service(readable: false)));

    [Fact]
    public void TheStartupType_SaysWhenTriggersStartTheServiceToo()
    {
        Assert.Equal("Automatic (delayed)", ServiceText.Startup(new ServiceConfiguration { Startup = StartupType.AutomaticDelayed }));
        Assert.Equal("Manual (trigger start)", ServiceText.Startup(new ServiceConfiguration { Startup = StartupType.Manual, HasTriggers = true }));
    }

    [Theory]
    [InlineData(ServiceState.Stopped, 0, 0, "")]
    [InlineData(ServiceState.Stopped, 1077, 0, "")]
    [InlineData(ServiceState.Running, 5, 0, "")]
    [InlineData(ServiceState.Stopped, 1066, 42, "Error 42 of the service itself")]
    public void TheLastError_IsOnlyThatOfAServiceThatEndedWithOne(ServiceState state, int exitCode, int ownExitCode, string expected) =>
        Assert.Equal(expected, ServiceText.LastError(new ServiceStatus("svc", "Service", state) { ExitCode = exitCode, OwnExitCode = ownExitCode }));

    [Fact]
    public void AnErrorOfWindows_KeepsTheNumberPeopleSearchFor() =>
        Assert.EndsWith(" (1053)", ServiceText.LastError(new ServiceStatus("svc", "Service", ServiceState.Stopped) { ExitCode = 1053 }));

    [Theory]
    [InlineData(ServiceVerb.Stop, ServiceErrors.AccessDenied, true, "protected")]
    [InlineData(ServiceVerb.Configure, ServiceErrors.AccessDenied, false, "administrator")]
    [InlineData(ServiceVerb.Start, ServiceErrors.Disabled, true, "disabled")]
    [InlineData(ServiceVerb.Start, ServiceErrors.NotRunning, true, "right away")]
    [InlineData(ServiceVerb.Stop, ServiceErrors.TimedOut, true, "in time")]
    [InlineData(ServiceVerb.Start, ServiceErrors.LogonFailed, true, "account")]
    [InlineData(ServiceVerb.Pause, ServiceErrors.NotRunning, true, "(1062)")]
    [InlineData(ServiceVerb.Start, 2, true, "(2)")]
    [InlineData(ServiceVerb.Start, unchecked((int)0x80070005), true, "(0x80070005)")]
    public void AFailure_NamesTheService_AndSaysWhatIsTheMatter(ServiceVerb verb, int code, bool isElevated, string expected)
    {
        string text = ServiceText.Failure("Print Spooler", verb, code, status: null, isElevated);

        Assert.Contains("Print Spooler", text);
        Assert.Contains(expected, text, StringComparison.OrdinalIgnoreCase);
    }
}
