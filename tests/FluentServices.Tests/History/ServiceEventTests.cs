using System.Globalization;
using FluentServices.History;
using FluentServices.Services;
using FluentServices.Tests.Support;

namespace FluentServices.Tests.History;

[Collection(LocalizedTextCollection.Name)]
public sealed class ServiceEventTests : IDisposable
{
    private static readonly DateTimeOffset Time = new(2026, 12, 20, 8, 30, 0, TimeSpan.Zero);

    private readonly LocalizedText _english = new();
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public ServiceEventTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        _english.Dispose();
    }

    private static ServiceEvent Read(int id, string[] parameters, string binary = "") =>
        ServiceEvent.From(ScmRecords.Create(id, Time, parameters, binary)) ?? throw new InvalidOperationException($"Event {id} was passed over.");

    private static ServiceInfo Service(string name, string displayName) =>
        new(new ServiceStatus(name, displayName, ServiceState.Running), ServiceConfiguration.Unreadable, ServiceProgram.Unknown);

    /// <summary>Windows 11, German: the words are German, the binary part is what it is everywhere.</summary>
    [Theory]
    [InlineData("Spooler/4", ServiceEventKind.Started, "Started")]
    [InlineData("Spooler/1", ServiceEventKind.Stopped, "Stopped")]
    public void AChangeOfState_IsUnderstoodInEveryLanguageOfWindows(string binary, ServiceEventKind kind, string label)
    {
        ServiceEvent e = Read(7036, ["Druckwarteschlange", "beendet"], binary);

        Assert.Equal((kind, "Druckwarteschlange", "Spooler"), (e.Kind, e.Service, e.Name));
        Assert.Equal(label, HistoryText.Label(e));
        Assert.Equal("", HistoryText.Detail(e));
        Assert.False(e.IsProblem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Spooler/7")]
    public void AnotherState_IsToldInTheWordsOfWindows(string binary)
    {
        ServiceEvent e = Read(7036, ["Druckwarteschlange", "angehalten"], binary);

        Assert.Equal(ServiceEventKind.StateChanged, e.Kind);
        Assert.Equal("angehalten", HistoryText.Detail(e));
    }

    [Fact]
    public void ACrash_SaysHowOftenItHappened_AndWhatWindowsDoesAboutIt()
    {
        ServiceEvent plain = Read(7034, ["Print Spooler", "3"], "Spooler");
        ServiceEvent handled = Read(7031, ["Print Spooler", "1", "60000", "1", "Restart the service"], "Spooler");

        Assert.All([plain, handled], e => Assert.Equal((ServiceEventKind.Crashed, true), (e.Kind, e.IsProblem)));
        Assert.Equal("Stopped unexpectedly", HistoryText.Label(plain));
        Assert.Contains("3", HistoryText.Detail(plain));
        Assert.EndsWith("Restart the service", HistoryText.Detail(handled));
    }

    [Theory]
    [InlineData(7000, new[] { "Print Spooler", "%%2" }, ServiceEventKind.CouldNotStart)]
    [InlineData(7023, new[] { "Print Spooler", "%%2" }, ServiceEventKind.EndedWithError)]
    [InlineData(7024, new[] { "Print Spooler", "%%2" }, ServiceEventKind.EndedWithError)]
    public void AnErrorNumber_IsPutIntoWords(int id, string[] parameters, ServiceEventKind kind)
    {
        ServiceEvent e = Read(id, parameters);

        Assert.Equal(kind, e.Kind);
        Assert.Equal(ServiceErrors.TextOf(2), HistoryText.Detail(e));
    }

    [Fact]
    public void AnErrorThatIsInWordsAlready_StaysAsItIs() =>
        Assert.Equal("The system cannot find the file specified.", HistoryText.Detail(Read(7000, ["Print Spooler", "The system cannot find the file specified."])));

    [Fact]
    public void AStartThatFailedForAnotherService_NamesThatOne()
    {
        string detail = HistoryText.Detail(Read(7001, ["Print Spooler", "Remote Procedure Call (RPC)", "%%1058"]));

        Assert.Contains("Remote Procedure Call (RPC)", detail);
        Assert.EndsWith(ServiceErrors.TextOf(1058), detail);
        Assert.Contains("HTTP", HistoryText.Detail(Read(7003, ["Print Spooler", "HTTP"])));
    }

    [Theory]
    [InlineData(7009, new[] { "30000", "Print Spooler" }, "30")]
    [InlineData(7011, new[] { "2500", "Print Spooler" }, "2.5")]
    [InlineData(7022, new[] { "Print Spooler" }, "")]
    public void AServiceThatDidNotAnswer_SaysHowLongWindowsWaited(int id, string[] parameters, string seconds)
    {
        ServiceEvent e = Read(id, parameters);

        Assert.Equal((ServiceEventKind.DidNotAnswer, "Print Spooler", true), (e.Kind, e.Service, e.IsProblem));
        Assert.Contains(seconds, HistoryText.Detail(e));
    }

    [Fact]
    public void AnAccountThatCouldNotLogOn_IsNamed()
    {
        ServiceEvent e = Read(7038, ["Backup", @".\backup", "%%1326"]);

        Assert.Equal(ServiceEventKind.CouldNotLogOn, e.Kind);
        Assert.StartsWith(@"Account: .\backup", HistoryText.Detail(e));
    }

    [Fact]
    public void ANewStartupType_ShowsTheOldAndTheNew_AndBelongsToTheServiceByItsName()
    {
        ServiceEvent e = Read(7040, ["Background Intelligent Transfer Service", "auto start", "demand start", "BITS"]);

        Assert.Equal((ServiceEventKind.StartupChanged, "BITS"), (e.Kind, e.Name));
        Assert.Equal("Automatic → Manual", HistoryText.Detail(e));
        // Another language of Windows has words that people know.
        Assert.Equal("Automatisch starten → Disabled", HistoryText.Detail(Read(7040, ["BITS", "Automatisch starten", "disabled", "BITS"])));
    }

    [Fact]
    public void ANewService_ShowsItsProgram()
    {
        // The one event whose values have names.
        var record = new LogRecord(ServiceEvent.Source, 7045, Time, new Dictionary<string, string>
        {
            ["ServiceName"] = "Backup Agent", ["ImagePath"] = @"""C:\Program Files\Backup\agent.exe""", ["ServiceType"] = "user mode service", ["StartType"] = "auto start", ["AccountName"] = "LocalSystem"
        });

        ServiceEvent e = ServiceEvent.From(record)!;

        Assert.Equal((ServiceEventKind.Installed, "Backup Agent"), (e.Kind, e.Service));
        Assert.Equal(@"""C:\Program Files\Backup\agent.exe""", HistoryText.Detail(e));
    }

    [Theory]
    [InlineData("Service Control Manager", 7026)] // drivers that did not load
    [InlineData("Service Control Manager", 7042)]
    [InlineData("Some other source", 7036)]
    public void WhatIsNotAboutOneService_IsPassedOver(string source, int id) =>
        Assert.Null(ServiceEvent.From(new LogRecord(source, id, Time, new Dictionary<string, string> { ["param1"] = "x" })));

    [Fact]
    public void AnEvent_BelongsToAServiceByEitherName_ButTheUniqueOneDecides()
    {
        ServiceInfo spooler = Service("Spooler", "Print Spooler");

        Assert.True(Read(7034, ["Print Spooler", "1"]).IsAbout(spooler));
        Assert.True(Read(7011, ["30000", "spooler"]).IsAbout(spooler));
        Assert.True(Read(7036, ["Druckwarteschlange", "beendet"], "Spooler/1").IsAbout(spooler));
        Assert.False(Read(7036, ["Print Spooler", "stopped"], "OtherSpooler/1").IsAbout(spooler));
        Assert.False(Read(7034, ["Windows Update", "1"]).IsAbout(spooler));
    }

    [Theory]
    [InlineData("zz")]
    [InlineData("4100")]
    [InlineData("410")]
    [InlineData("0100")]
    public void ABinaryPartThatIsSomethingElse_DoesNoHarm(string binary)
    {
        LogRecord record = ScmRecords.Create(7034, Time, ["Print Spooler", "1"]) with { Binary = binary };

        Assert.Equal("Print Spooler", ServiceEvent.From(record)!.Service);
    }

    [Fact]
    public void AsCsv_EventsReadTheSameEverywhere()
    {
        // One event calls the service by its name for people, the other by the one that identifies it.
        byte[] csv = HistoryText.ToCsv([Read(7034, ["Print Spooler", "1"]), Read(7036, ["Print Spooler", "stopped"], "Spooler/1")], "Spooler", TimeZoneInfo.Utc);

        string[] lines = System.Text.Encoding.UTF8.GetString(csv).TrimStart('\uFEFF').Split("\r\n");
        Assert.Equal("Time,EventId,Service,Event,Details", lines[0]);
        Assert.StartsWith("2026-12-20T08:30:00.000+00:00,7034,Spooler,Stopped unexpectedly,", lines[1]);
        Assert.Equal("2026-12-20T08:30:00.000+00:00,7036,Spooler,Stopped,", lines[2]);
    }
}
