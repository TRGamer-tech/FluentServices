using System.ServiceProcess;
using FluentServices.TestService;

try
{
    ServiceBase.Run(new Service(args));
}
catch (InvalidOperationException)
{
    // The start that was to fail. Windows has been told; a crash report on top of it helps nobody.
}
