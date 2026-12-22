using FluentServices.Localization;
using Microsoft.UI.Xaml.Controls;

namespace FluentServices.Dialogs;

/// <summary>A key combination and what it does.</summary>
public sealed record Shortcut(string Keys, string Action);

/// <summary>The keyboard shortcuts of the list.</summary>
public sealed partial class ShortcutsDialog : ContentDialog
{
    public ShortcutsDialog() => InitializeComponent();

    // Only a list: the keyboard accelerators of the page with the services carry the shortcuts
    // out, and this has to be kept in line with them.
    public IReadOnlyList<Shortcut> Shortcuts { get; } =
    [
        new(WithCtrl("F"), Loc.Get("Shortcuts.Search")),
        new(WithCtrl(Loc.Get("Shortcuts.Key.Enter")), Loc.Get("Shortcuts.Start")),
        new(WithCtrl($"{Loc.Get("Shortcuts.Key.Shift")}+{Loc.Get("Shortcuts.Key.Enter")}"), Loc.Get("Shortcuts.Stop")),
        new(WithCtrl("R"), Loc.Get("Shortcuts.Restart")),
        new(WithCtrl("E"), Loc.Get("Shortcuts.Edit")),
        new(WithCtrl("D"), Loc.Get("Shortcuts.Pin")),
        new("F5", Loc.Get("Shortcuts.Refresh")),
        new("F1", Loc.Get("Shortcuts.Help"))
    ];

    // Keys are named as on the keyboard of the language: Ctrl is Strg on a German one.
    private static string WithCtrl(string key) => $"{Loc.Get("Shortcuts.Key.Ctrl")}+{key}";
}
