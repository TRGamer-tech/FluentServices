using System.Diagnostics;
using System.ServiceProcess;

namespace FluentServices.TestService;

/// <summary>A service that does nothing but run, unless it is told to misbehave; see <see cref="Does"/>.</summary>
internal sealed class Service : ServiceBase
{
    private static readonly TimeSpan ShortLife = TimeSpan.FromSeconds(2);

    private readonly string[] _always;

    public Service(string[] always)
    {
        _always = always;
        // Windows goes by the name it was installed under and does not look at this one.
        ServiceName = "FluentServices.TestService";
        AutoLog = false;
        CanPauseAndContinue = always.Contains(Does.Pause);
    }

    protected override void OnStart(string[] args)
    {
        string[] told = [.. _always, .. args];
        if (Does.Number(told, "--start-slowly=") is { } seconds)
        {
            RequestAdditionalTime((seconds + 10) * 1000);
            Thread.Sleep(TimeSpan.FromSeconds(seconds));
        }
        if (Does.Number(told, "--fail-to-start=") is { } reason)
        {
            ExitCode = reason;
            throw new InvalidOperationException("The service was told not to start.");
        }
        if (Does.Number(told, "--end-with-error=") is { } error) After(ShortLife, () =>
        {
            ExitCode = error;
            Stop();
        });
        if (told.Contains(Does.Crash)) After(ShortLife, () => Process.GetCurrentProcess().Kill());
    }

    private static void After(TimeSpan time, Action act) =>
        new Thread(() =>
        {
            Thread.Sleep(time);
            act();
        }) { IsBackground = true }.Start();
}
