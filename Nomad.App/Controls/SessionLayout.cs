using Avalonia;
using Avalonia.Controls;

namespace Nomad.App.Controls;

/// <summary>
/// Centers a new Chat prompt by sharing spare height between the transcript and a trailing spacer.
/// The same composer stays focused as the spacer collapses on the first turn.
/// </summary>
public sealed class SessionLayout : Grid
{
    /// <summary>
    /// Tracks the application style across live appearance changes.
    /// </summary>
    public static readonly StyledProperty<bool> ChatStyleProperty =
        AvaloniaProperty.Register<SessionLayout, bool>(nameof(ChatStyle));

    /// <summary>
    /// Animated share of the remaining space below the status row, relative to the transcript.
    /// </summary>
    public static readonly StyledProperty<double> SpacerWeightProperty =
        AvaloniaProperty.Register<SessionLayout, double>(nameof(SpacerWeight));

    /// <summary>
    /// Transcript, auxiliary content, composer, status and trailing space.
    /// </summary>
    public SessionLayout()
    {
        RowDefinitions = new RowDefinitions("*,Auto,Auto,Auto,0*");
    }

    /// <summary>
    /// Enables the Chat layout for new and existing sessions.
    /// </summary>
    public bool ChatStyle
    {
        get => GetValue(ChatStyleProperty);
        set => SetValue(ChatStyleProperty, value);
    }

    /// <summary>
    /// One centers the composer and zero docks it at the bottom.
    /// </summary>
    public double SpacerWeight
    {
        get => GetValue(SpacerWeightProperty);
        set => SetValue(SpacerWeightProperty, value);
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
    /// Update the layout as the style changes or the prompt moves.
    /// </summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ChatStyleProperty) Classes.Set("chat", ChatStyle);
        if (change.Property == SpacerWeightProperty) RowDefinitions[4].Height = new GridLength(SpacerWeight, GridUnitType.Star);
    }
}
