using System.Text.Json;
using FluentServices.Cli;
using FluentServices.History;
using FluentServices.Services;
using FluentServices.Tests.Support;

namespace FluentServices.Tests.Cli;

public sealed class CommandLineTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FakeServiceStore _store = new();
    private readonly FakeEventLog _log = new();
    private readonly StringWriter _output = new();

    public void Dispose() => _folder.Dispose();

    private int Run(params string[] arguments) =>
        new CommandLine(_store, new ServiceCommandRunner(_store, wait: _ => { }), new ServiceHistory(_log), _output).Run(arguments);

    [Theory]
    [InlineData("--list", true)]
    [InlineData("--LIST", true)]
    [InlineData("--lsit", true)]
    [InlineData("-h", true)]
    [InlineData("/?", true)]
    [InlineData("Spooler", false)]
    [InlineData("--veloapp-install", false)]
    [InlineData("-ToastActivated", false)]
    [InlineData(AppArguments.AfterRestart, false)]
    [InlineData(AppArguments.ElevatedCommand, false)]
    public void ASwitch_IsForTheCommandLine_UnlessAnotherProgramOrTheAppItselfMadeIt(string argument, bool expected) =>
        Assert.Equal(expected, CommandLine.Handles([argument]));

    [Fact]
    public void WithoutArguments_TheWindowOpens() => Assert.False(CommandLine.Handles([]));

    [Fact]
    public void List_WritesEveryServiceAsJson()
    {
        _store.Add("Zeta", ServiceState.Stopped, StartupType.AutomaticDelayed).Add("Alpha", displayName: "Überwachung & 監視", account: @"NT AUTHORITY\LocalService");

        Assert.Equal(CommandLine.Success, Run("--list"));

        using JsonDocument list = JsonDocument.Parse(_output.ToString());
        Assert.Equal(["Alpha", "Zeta"], list.RootElement.EnumerateArray().Select(service => service.GetProperty("Name").GetString()));
        JsonElement alpha = list.RootElement[0], zeta = list.RootElement[1];
        Assert.Equal("Überwachung & 監視", alpha.GetProperty("DisplayName").GetString());
        Assert.Equal("Running", alpha.GetProperty("State").GetString());
        Assert.True(alpha.GetProperty("ProcessId").GetInt32() > 0);
        Assert.Equal("AutomaticDelayed", zeta.GetProperty("StartupType").GetString());
    }

    /// <summary>What is saved to a file arrives in the code page of the console. It has to survive any of them.</summary>
    [Fact]
    public void List_IsPlainAscii()
    {
        _store.Add("Zeta", displayName: "Überwachung™ & 監視 🔧", commandLine: @"""C:\Programme für alle\zeta.exe"" -k");

        Assert.Equal(CommandLine.Success, Run("--list"));

        Assert.DoesNotContain(_output.ToString(), character => character > 127);
        using JsonDocument list = JsonDocument.Parse(_output.ToString());
        Assert.Equal("Überwachung™ & 監視 🔧", list.RootElement[0].GetProperty("DisplayName").GetString());
        Assert.Equal(@"""C:\Programme für alle\zeta.exe"" -k", list.RootElement[0].GetProperty("CommandLine").GetString());
    }

    [Fact]
    public void SeveralServices_AreStartedInOneGo_ByEitherName()
    {
        _store.Add("Spooler", ServiceState.Stopped, displayName: "Print Spooler").Add("Audiosrv", ServiceState.Stopped);

        Assert.Equal(CommandLine.Success, Run("--start", "print spooler", "audiosrv"));

        Assert.Equal(["Start Spooler", "Start Audiosrv"], _store.Calls);
        Assert.Contains("Started: Spooler", _output.ToString());
    }

    [Fact]
    public void OneServiceThatFails_MakesTheCommandFail_ButNotTheOthers()
    {
        _store.Add("A", ServiceState.Stopped).Add("B", ServiceState.Stopped);

        Assert.Equal(CommandLine.Failed, Run("--start", "A", "Gone", "B"));

        Assert.Equal(["Start A", "Start B"], _store.Calls);
        Assert.Contains("Service not found: Gone", _output.ToString());
    }

    [Theory]
    [InlineData("--stop", "Not stopped")]
    [InlineData("--restart", "Not restarted")]
    public void WhatOthersNeed_IsLeftAlone_UntilTheCallerSaysSo(string command, string expected)
    {
        _store.Add("Base").Add("Top", dependsOn: ["Base"]);

        Assert.Equal(CommandLine.Failed, Run(command, "Base"));
        Assert.Empty(_store.Calls);
        Assert.Contains(expected, _output.ToString());
        Assert.Contains("Top", _output.ToString());

        Assert.Equal(CommandLine.Success, Run(command, "Base", "--with-dependents"));
        Assert.Equal(["Stop Top", "Stop Base"], _store.Calls.Take(2));
    }

    [Fact]
    public void PauseAndResume_DoWhatTheySay()
    {
        _store.Add("Player", canPause: true);

        Assert.Equal(CommandLine.Success, Run("--pause", "Player"));
        Assert.Equal(CommandLine.Success, Run("--resume", "Player"));

        Assert.Equal(["Pause Player", "Resume Player"], _store.Calls);
    }

    [Theory]
    [InlineData("automatic", StartupType.Automatic)]
    [InlineData("Delayed", StartupType.AutomaticDelayed)]
    [InlineData("manual", StartupType.Manual)]
    [InlineData("disabled", StartupType.Disabled)]
    public void TheStartupType_CanBeSet(string word, StartupType expected)
    {
        _store.Add("Spooler", startup: StartupType.Unknown);

        Assert.Equal(CommandLine.Success, Run("--set-startup", "Spooler", word));

        Assert.Equal(expected, _store.ConfigurationOf("Spooler").Startup);
    }

    [Fact]
    public void WithoutTheRights_TheCallerIsToldWhatToDo()
    {
        _store.Add("Spooler").Protect("Spooler");

        Assert.Equal(CommandLine.Failed, Run("--stop", "Spooler"));

        Assert.Contains("Run the command as administrator", _output.ToString());
    }

    [Theory]
    [InlineData("--lsit")]
    [InlineData("--list", "Spooler")]
    [InlineData("--start")]
    [InlineData("--stop", "--with-dependents")]
    [InlineData("--start", "Spooler", "--with-dependents")]
    [InlineData("--set-startup", "Spooler")]
    [InlineData("--set-startup", "Spooler", "sometimes")]
    [InlineData("--export-history")]
    [InlineData("--export-history", "Spooler", "history.csv")]
    public void WhatIsNotUnderstood_IsAnsweredWithTheUsage_AndACodeOfItsOwn(params string[] arguments)
    {
        _store.Add("Spooler");

        Assert.Equal(CommandLine.UsageError, Run(arguments));

        Assert.Empty(_store.Calls);
        Assert.Contains("--set-startup", _output.ToString());
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("/?")]
    public void Help_IsNoError(string argument)
    {
        Assert.Equal(CommandLine.Success, Run(argument));
        Assert.StartsWith("FluentServices.exe usage:", _output.ToString());
    }

    [Fact]
    public void TheHistory_IsExportedToTheFileNamed()
    {
        _store.Add("Spooler", displayName: "Print Spooler");
        _log.Write(ScmRecords.Create(7034, DateTimeOffset.UnixEpoch, ["Print Spooler", "1"]), ScmRecords.Create(7034, DateTimeOffset.UnixEpoch, ["Windows Update", "1"]));
        string file = _folder.File("spooler.csv");

        Assert.Equal(CommandLine.Success, Run("--export-history", "Spooler", "--output", file));

        Assert.Equal(2, File.ReadAllLines(file).Length);
        Assert.Contains("Exported 1 events of Spooler", _output.ToString());
    }

    [Fact]
    public void WhateverGoesWrong_EndsInAMessageAndAFailingCode()
    {
        _store.ListingFails = 1722;

        Assert.Equal(CommandLine.Failed, Run("--list"));

        Assert.StartsWith("Error: ", _output.ToString());
    }

    [Fact]
    public void ADisplayNameThatTwoServicesShare_NamesNeither()
    {
        _store.Add("A", displayName: "Twin").Add("B", displayName: "Twin");

        Assert.Equal(CommandLine.Failed, Run("--stop", "Twin"));

        Assert.Empty(_store.Calls);
    }
}
