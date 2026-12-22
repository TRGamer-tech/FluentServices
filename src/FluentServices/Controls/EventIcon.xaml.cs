using FluentServices.History;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentServices.Controls;

/// <summary>Shows of which kind an event of a service is, as an icon in the colour of its kind.</summary>
public sealed partial class EventIcon : UserControl
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(ServiceEventKind), typeof(EventIcon), new PropertyMetadata(ServiceEventKind.StateChanged, (d, _) => ((EventIcon)d).Show()));

    public static readonly DependencyProperty IsProblemProperty = DependencyProperty.Register(
        nameof(IsProblem), typeof(bool), typeof(EventIcon), new PropertyMetadata(false, (d, _) => ((EventIcon)d).Show()));

    public EventIcon()
    {
        InitializeComponent();
        Loaded += (_, _) => Show();
    }

    public ServiceEventKind Kind
    {
        get => (ServiceEventKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public bool IsProblem
    {
        get => (bool)GetValue(IsProblemProperty);
        set => SetValue(IsProblemProperty, value);
    }

    private void Show() => VisualStateManager.GoToState(this, LookOf(), useTransitions: false);

    private string LookOf() => IsProblem ? "Problem" : Kind is ServiceEventKind.Started or ServiceEventKind.Stopped ? Kind.ToString() : "Change";
}
