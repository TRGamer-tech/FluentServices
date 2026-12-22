using FluentServices.Services;

namespace FluentServices.Tests.Services;

/// <summary>What is handed to a copy of the app that runs as administrator has to arrive as it was sent, and nothing else may be taken for a command.</summary>
public class ServiceCommandTests
{
    public static TheoryData<string> Commands => new(Samples.Keys);

    private static readonly Dictionary<string, ServiceCommand> Samples = new()
    {
        ["one"] = new(ServiceVerb.Start, ["Spooler"]),
        ["several, with characters a command line cares about"] = new(ServiceVerb.Restart, ["A \"quoted\" name", @"back\slash\", "with spaces", "ドライバー"]),
        ["startup"] = new(ServiceVerb.Configure, ["Spooler"]) { Startup = StartupType.AutomaticDelayed },
        ["recovery"] = new(ServiceVerb.Configure, ["Spooler"])
        {
            Recovery = new RecoverySettings
            {
                Steps = [new(RecoveryAction.RestartService, TimeSpan.FromMinutes(2)), new(RecoveryAction.RunProgram, TimeSpan.Zero), new(RecoveryAction.RestartInOwnProcess, TimeSpan.FromMilliseconds(1500))],
                ForgetAfter = TimeSpan.FromDays(3),
                Program = @"""C:\Program Files\Alarm\alarm.exe"" /fail=%1%",
                AlsoAfterErrors = true
            }
        },
        ["recovery that never forgets"] = new(ServiceVerb.Configure, ["Spooler"]) { Startup = StartupType.Manual, Recovery = new RecoverySettings { ForgetAfter = null } }
    };

    [Theory, MemberData(nameof(Commands))]
    public void ACommand_IsReadTheWayItWasWritten(string sample)
    {
        ServiceCommand command = Samples[sample];

        Assert.Equal(command, ServiceCommand.Parse(command.ToText()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Start Spooler")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"Verb":"Start"}""")]
    [InlineData("""{"Verb":"Start","Services":null}""")]
    [InlineData("""{"Verb":"Start","Services":[]}""")]
    [InlineData("""{"Verb":"Start","Services":[""]}""")]
    [InlineData("""{"Verb":"Start","Services":["Spooler",null]}""")]
    [InlineData("""{"Verb":"Delete","Services":["Spooler"]}""")]
    [InlineData("""{"Verb":1,"Services":["Spooler"]}""")]
    [InlineData("""{"Verb":"Start","Services":["Spooler"],"Program":"cmd.exe"}""")]
    [InlineData("""{"Verb":"Start","Services":["Spooler"],"Startup":"Disabled"}""")]
    [InlineData("""{"Verb":"Configure","Services":["Spooler"]}""")]
    [InlineData("""{"Verb":"Configure","Services":["Spooler"],"Startup":"Unknown"}""")]
    [InlineData("""{"Verb":"Configure","Services":["Spooler"],"Startup":"Sometimes"}""")]
    public void AnythingElse_IsNoCommand(string text)
    {
        Assert.Null(ServiceCommand.Parse(text));
    }
}
