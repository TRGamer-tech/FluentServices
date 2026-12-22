namespace FluentServices.ViewModels;

/// <summary>What a page can ask of the window it is shown in.</summary>
public interface IShellNavigator
{
    /// <summary>
    /// Switches to the list and selects the service, scrolled into view. The list goes on showing
    /// what it shows if the service is among that, and otherwise shows all services.
    /// </summary>
    void ShowService(string name);
}
