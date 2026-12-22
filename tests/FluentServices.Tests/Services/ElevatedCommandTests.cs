using FluentServices.Services;
using FluentServices.Tests.Support;

namespace FluentServices.Tests.Services;

/// <summary>The way from the process with administrator rights back to the app: a single number.</summary>
public class ElevatedCommandTests
{
    private readonly FakeServiceStore _store = new();

    private IReadOnlyList<ServiceFailure> Carry(ServiceCommand command) => ElevatedResult.Read(ElevatedCommand.Run(command.ToText(), _store), command.Services);

    [Fact]
    public void ACommandThatSucceeds_IsReportedAsSuchByExitCode0()
    {
        _store.Add("Spooler", ServiceState.Stopped);
        var command = new ServiceCommand(ServiceVerb.Start, ["Spooler"]);

        Assert.Equal(0, ElevatedCommand.Run(command.ToText(), _store));

        Assert.Equal(["Start Spooler"], _store.Calls);
    }

    [Fact]
    public void AFailure_ArrivesWithItsServiceAndItsError()
    {
        _store.Add("Spooler", ServiceState.Stopped);
        _store.Fail("Spooler", "Start", ServiceErrors.LogonFailed);

        Assert.Equal([new ServiceFailure("Spooler", ServiceErrors.LogonFailed)], Carry(new ServiceCommand(ServiceVerb.Start, ["Spooler"])));
    }

    [Fact]
    public void OfSeveralFailures_TheFirstArrivesWhole_AndTheOthersAreCounted()
    {
        _store.Add("A", ServiceState.Stopped).Add("B", ServiceState.Stopped, StartupType.Disabled).Add("C", ServiceState.Stopped, StartupType.Disabled).Add("D", ServiceState.Stopped);

        IReadOnlyList<ServiceFailure> failures = Carry(new ServiceCommand(ServiceVerb.Start, ["A", "B", "C", "D"]));

        Assert.Equal([new("B", ServiceErrors.Disabled), new("", 0)], failures);
        Assert.Equal(["Start A", "Start D"], _store.Calls);
    }

    [Fact]
    public void WhereTheListIsVeryLong_TheErrorArrives_WithoutBlamingTheWrongService()
    {
        string[] names = [.. Enumerable.Range(0, 300).Select(number => $"S{number}")];
        foreach (string name in names) _store.Add(name, ServiceState.Stopped);
        _store.Fail("S280", "Start", ServiceErrors.Disabled);

        Assert.Equal([new ServiceFailure("", ServiceErrors.Disabled)], Carry(new ServiceCommand(ServiceVerb.Start, names)));
    }

    [Fact]
    public void MoreFailuresThanTheNumberHasRoomFor_AreStillFailures()
    {
        string[] names = [.. Enumerable.Range(0, 200).Select(number => $"S{number}")];

        IReadOnlyList<ServiceFailure> failures = Carry(new ServiceCommand(ServiceVerb.Start, names));

        Assert.Equal(new ServiceFailure("S0", ServiceErrors.NotFound), failures[0]);
        Assert.Equal(126, failures.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2147467259)]
    [InlineData(0x10000)]
    public void AnErrorThatDoesNotFit_IsReportedWithoutItsNumber(int code)
    {
        int exitCode = ElevatedResult.Write([new ServiceFailure("Spooler", code)], ["Spooler"]);

        Assert.Equal([new ServiceFailure("Spooler", ServiceErrors.Unspecified)], ElevatedResult.Read(exitCode, ["Spooler"]));
    }

    /// <summary>What a process ends with that never got to answer: crashed, ended from outside, or stopped by a guard of Windows.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(unchecked((int)0xE0434352))]
    [InlineData(unchecked((int)0xC0000005))]
    [InlineData(0x40010004)]
    [InlineData(ElevatedResult.NotUnderstood)]
    public void ANumberThatIsNoAnswer_MeansThatAllOfItFailed(int exitCode)
    {
        Assert.Equal([new("A", ServiceErrors.Unspecified), new("B", ServiceErrors.Unspecified)], ElevatedResult.Read(exitCode, ["A", "B"]));
    }

    [Fact]
    public void SomethingThatIsNoCommand_IsNotCarriedOut()
    {
        _store.Add("Spooler");

        Assert.Equal(ElevatedResult.NotUnderstood, ElevatedCommand.Run("""{"Verb":"Stop"}""", _store));

        Assert.Empty(_store.Calls);
    }
}
