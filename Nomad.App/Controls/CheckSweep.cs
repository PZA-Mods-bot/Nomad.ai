using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Nomad.App.Controls;

/// <summary>
/// A single drag over a list of independent checkboxes. Capture keeps the gesture local to the original list.
/// </summary>
internal sealed class CheckSweep<T>(ItemsControl list, IPointer pointer, Rect column, bool target, Func<T, bool> read, Action<T> toggle)
{
    /// <summary>
    /// Previous pointer position for moves that skip over entire rows.
    /// </summary>
    private double _lastY;

    /// <summary>
    /// Apply the initial click and capture only if the underlying command accepted the change.
    /// </summary>
    public static void Begin(Button button, PointerPressedEventArgs e, T item, Func<T, bool> read, Action<T> toggle)
    {
        if (button.FindAncestorOfType<ItemsControl>() is not { } items || button.TranslatePoint(default, items) is not { } origin) return;

        e.Handled = true;
        var desired = !read(item);
        toggle(item);
        if (read(item) != desired) return;

        var bounds = new Rect(origin, button.Bounds.Size).Inflate(14);
        var drag = new CheckSweep<T>(items, e.Pointer, bounds, desired, read, toggle);
        drag._lastY = e.GetPosition(items).Y;
        e.Pointer.Capture(items);
        items.PointerMoved += drag.Move;
        items.PointerReleased += drag.Release;
        items.PointerCaptureLost += drag.End;
    }

    /// <summary>
    /// Set every crossed row to the initial target state, including on a reverse pass.
    /// </summary>
    private void Move(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != pointer) return;

        var point = e.GetPosition(list);
        var low = Math.Min(point.Y, _lastY);
        var high = Math.Max(point.Y, _lastY);
        _lastY = point.Y;
        if (point.X < column.Left || point.X > column.Right) return;

        foreach (var container in list.GetRealizedContainers())
        {
            if (container.DataContext is not T item || read(item) == target) continue;
            if (container.TranslatePoint(default, list) is not { } origin) continue;
            if (origin.Y >= high || origin.Y + container.Bounds.Height <= low) continue;

            toggle(item);
        }
    }

    /// <summary>
    /// Include the last pointer position even when no move event preceded release.
    /// </summary>
    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != pointer) return;

        Move(sender, e);
        pointer.Capture(null);
        e.Handled = true;
    }

    /// <summary>
    /// Release all references when the gesture ends or capture is interrupted.
    /// </summary>
    private void End(object? sender, PointerCaptureLostEventArgs e)
    {
        if (e.Pointer != pointer) return;

        list.PointerMoved -= Move;
        list.PointerReleased -= Release;
        list.PointerCaptureLost -= End;
    }
}
