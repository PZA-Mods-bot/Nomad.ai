using Avalonia;
using Avalonia.Controls;

namespace Nomad.App.Controls;

/// <summary>
/// Adapts the session controls to the active style and the space left by the side panels.
/// </summary>
public sealed class SessionLayout : Grid
{
    /// <summary>
    /// Tracks the application style across live appearance changes.
    /// </summary>
    public static readonly StyledProperty<bool> ChatStyleProperty =
        AvaloniaProperty.Register<SessionLayout, bool>(nameof(ChatStyle));

    /// <summary>
    /// Enables the Chat layout for new and existing sessions.
    /// </summary>
    public bool ChatStyle
    {
        get => GetValue(ChatStyleProperty);
        set => SetValue(ChatStyleProperty, value);
    }

    /// <summary>
    /// Keep a usable text field when the sidebar or a split pane leaves little room.
    /// </summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("stacked", e.NewSize.Width < 780);
        Classes.Set("small", e.NewSize.Width < 540);
        Classes.Set("mini", e.NewSize.Width < 400);
    }

    /// <summary>
    /// Update the layout when the interface style changes.
    /// </summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ChatStyleProperty) Classes.Set("chat", ChatStyle);
    }
}
