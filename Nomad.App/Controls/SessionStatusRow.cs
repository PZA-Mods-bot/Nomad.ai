using Avalonia;
using Avalonia.Controls;

namespace Nomad.App.Controls;

/// <summary>
/// Move the model controls below the project controls when their combined width exceeds the prompt.
/// </summary>
public sealed class SessionStatusRow : Grid
{
    /// <summary>
    /// Keep the status row's Grid styles.
    /// </summary>
    protected override Type StyleKeyOverride => typeof(Grid);

    /// <summary>
    /// Measure the groups independently so stacking does not change the threshold for returning to one line.
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        if (Parent is SessionLayout { ChatStyle: false }) return base.MeasureOverride(availableSize);

        var width = Math.Min(availableSize.Width, MaxWidth);
        Classes.Set("short", width < 820);
        Classes.Set("tiny", width < 490);
        var required = 0d;
        foreach (var group in Children)
        {
            group.Measure(Size.Infinity);
            required += group.DesiredSize.Width;
        }

        Classes.Set("stacked", required > width);
        return base.MeasureOverride(availableSize);
    }
}
