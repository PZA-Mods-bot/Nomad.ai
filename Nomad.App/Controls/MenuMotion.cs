using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace Nomad.App.Controls;

/// <summary>
/// Fades a menu in on each attachment. On dismissal the popup releases input immediately and only its last frame fades out.
/// </summary>
public static class MenuMotion
{
    /// <summary>
    /// Opt in on the menu surface inside an overlay popup.
    /// </summary>
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("IsEnabled", typeof(MenuMotion));

    /// <summary>
    /// Flyouts reuse presenters, so listen for every visit to the visual tree.
    /// </summary>
    static MenuMotion()
    {
        IsEnabledProperty.Changed.AddClassHandler<Control>(OnEnabledChanged);
    }

    /// <summary>
    /// Whether this menu animates.
    /// </summary>
    public static bool GetIsEnabled(Control control) => control.GetValue(IsEnabledProperty);

    /// <summary>
    /// Enable or disable motion for this menu.
    /// </summary>
    public static void SetIsEnabled(Control control, bool value) => control.SetValue(IsEnabledProperty, value);

    /// <summary>
    /// A style may be applied during attachment, after the initial event.
    /// </summary>
    private static void OnEnabledChanged(Control menu, AvaloniaPropertyChangedEventArgs change)
    {
        menu.AttachedToVisualTree -= OnAttached;
        if (!GetIsEnabled(menu)) return;

        menu.AttachedToVisualTree += OnAttached;
        if (menu.IsAttachedToVisualTree()) Open(menu);
    }

    /// <summary>
    /// Start a fresh entrance even when a menu was reopened before the previous fade completed.
    /// </summary>
    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e) => Open((Control)sender!);

    /// <summary>
    /// Move the popup host so the menu keeps its own transforms and can take focus immediately.
    /// </summary>
    private static void Open(Control menu)
    {
        if (menu.FindAncestorOfType<OverlayPopupHost>() is not { } host || host.Opacity == 0) return;
        if (host.GetVisualParent() is not Canvas layer) return;

        // A quick reopen continues from the departing menu's opacity.
        var previous = layer.Children
            .OfType<Image>()
            .FirstOrDefault(image => ReferenceEquals(image.Tag, menu));
        var opacity = previous?.Opacity ?? 0;
        if (previous is not null) layer.Children.Remove(previous);

        Animate(host, opacity, 1, 150);
        menu.DetachedFromVisualTree += OnDetached;

        void OnDetached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            menu.DetachedFromVisualTree -= OnDetached;
            if (host.Opacity <= 0 || menu.Bounds.Width <= 0 || menu.Bounds.Height <= 0) return;
            if (TopLevel.GetTopLevel(layer) is not { IsVisible: true } top) return;

            FadeOut(menu, host, layer, top.RenderScaling);
        }
    }

    /// <summary>
    /// The popup host is removed synchronously. Its noninteractive copy needs no focus, capture or delayed close.
    /// </summary>
    private static void FadeOut(Control menu, Control host, Canvas layer, double scale)
    {
        var size = menu.Bounds.Size;
        var bitmap = new RenderTargetBitmap(PixelSize.FromSize(size, scale), new Vector(96 * scale, 96 * scale));
        try
        {
            bitmap.Render(menu);
        }
        catch (InvalidOperationException)
        {
            // The window can tear down the menu's render resources before the popup detaches.
            bitmap.Dispose();
            return;
        }

        var copy = new Image { Tag = menu, Source = bitmap, Width = size.Width, Height = size.Height, IsHitTestVisible = false };
        Canvas.SetLeft(copy, host.Bounds.X + menu.Bounds.X);
        Canvas.SetTop(copy, host.Bounds.Y + menu.Bounds.Y);
        copy.DetachedFromVisualTree += (_, _) => bitmap.Dispose();
        layer.Children.Add(copy);

        Animate(copy, host.Opacity, 0, 120, () => layer.Children.Remove(copy));
    }

    /// <summary>
    /// A short vertical glide with cubic easing. Stop as soon as the surface leaves the window.
    /// </summary>
    private static void Animate(Control surface, double from, double to, double duration, Action? completed = null)
    {
        var slide = new TranslateTransform(0, 4 * (1 - from));
        surface.RenderTransform = slide;
        surface.Opacity = from;

        TimeSpan? start = null;
        FrameLoop? loop = null;
        loop = new FrameLoop(surface, Step);
        loop.Update(true);

        void Step(TimeSpan time)
        {
            start ??= time;
            var progress = Math.Clamp((time - start.Value).TotalMilliseconds / duration, 0, 1);
            var opacity = to + (from - to) * Math.Pow(1 - progress, 3);
            surface.Opacity = opacity;
            slide.Y = 4 * (1 - opacity);
            if (progress < 1) return;

            loop!.Stop();
            surface.RenderTransform = null;
            completed?.Invoke();
        }
    }
}
