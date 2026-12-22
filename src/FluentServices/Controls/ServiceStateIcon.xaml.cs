using FluentServices.Localization;
using FluentServices.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace FluentServices.Controls;

/// <summary>Shows what a service is doing as an icon, and as a progress ring while that changes.</summary>
public sealed partial class ServiceStateIcon : UserControl
{
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(ServiceState), typeof(ServiceStateIcon), new PropertyMetadata(ServiceState.Unknown, (d, _) => ((ServiceStateIcon)d).Show()));

    public static readonly DependencyProperty IsChangingProperty = DependencyProperty.Register(
        nameof(IsChanging), typeof(bool), typeof(ServiceStateIcon), new PropertyMetadata(false, (d, _) => ((ServiceStateIcon)d).Show()));

    public static readonly DependencyProperty ShouldBeRunningProperty = DependencyProperty.Register(
        nameof(ShouldBeRunning), typeof(bool), typeof(ServiceStateIcon), new PropertyMetadata(false, (d, _) => ((ServiceStateIcon)d).Show()));

    public ServiceStateIcon()
    {
        InitializeComponent();
        Loaded += (_, _) => Show();
    }

    public ServiceState State
    {
        get => (ServiceState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>True from the moment something is asked of the service here, before Windows reports that its state changes.</summary>
    public bool IsChanging
    {
        get => (bool)GetValue(IsChangingProperty);
        set => SetValue(IsChangingProperty, value);
    }

    /// <summary>It is stopped, although it starts with Windows.</summary>
    public bool ShouldBeRunning
    {
        get => (bool)GetValue(ShouldBeRunningProperty);
        set => SetValue(ShouldBeRunningProperty, value);
    }

    private void Show()
    {
        string look = IsChanging || State.IsPending() ? "Changing" : ShouldBeRunning ? "Amiss" : State.ToString();
        VisualStateManager.GoToState(this, look, useTransitions: false);

        // Glyph and colour are all that tell the states apart on screen; screen readers get the word.
        string text = ServiceText.State(State);
        AutomationProperties.SetName(this, ShouldBeRunning ? Loc.Format("Text.DetailFormat", text, Loc.Get("Services.ShouldBeRunning")) : text);
    }

    // A user control has no automation peer of its own, so without one its name would reach no one.
    protected override AutomationPeer OnCreateAutomationPeer() => new StateIconAutomationPeer(this);

    private sealed class StateIconAutomationPeer(ServiceStateIcon owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => nameof(ServiceStateIcon);
    }
}
