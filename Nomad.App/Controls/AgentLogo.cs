using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Nomad.Core.Agents;

namespace Nomad.App.Controls;

/// <summary>
/// Draws the session's provider mark, using theme colours for ChatGPT and OpenCode.
/// </summary>
public sealed class AgentLogo : Control
{
    public static readonly StyledProperty<string?> BackendProperty =
        AvaloniaProperty.Register<AgentLogo, string?>(nameof(Backend));

    /// <summary>
    /// Optional monochrome ink for provider marks in the session list.
    /// </summary>
    public static readonly StyledProperty<IBrush?> TintProperty =
        AvaloniaProperty.Register<AgentLogo, IBrush?>(nameof(Tint));

    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<AgentLogo, double>(nameof(Size), 12);

    /// <summary>
    /// Alpha applied directly to the logo's fill brushes (avoids a compositor SaveLayer from <see cref="Visual.Opacity"/>).
    /// </summary>
    public static readonly StyledProperty<double> FillOpacityProperty =
        AvaloniaProperty.Register<AgentLogo, double>(nameof(FillOpacity), 1.0);

    private (Geometry Geometry, IBrush Brush)[]? _parts;

    static AgentLogo()
    {
        AffectsRender<AgentLogo>(BackendProperty, FillOpacityProperty, TintProperty);
        AffectsMeasure<AgentLogo>(SizeProperty);
        VerticalAlignmentProperty.OverrideDefaultValue<AgentLogo>(Avalonia.Layout.VerticalAlignment.Center);
        HorizontalAlignmentProperty.OverrideDefaultValue<AgentLogo>(Avalonia.Layout.HorizontalAlignment.Center);
    }

    public AgentLogo()
    {
        // Its brushes are looked up while drawing: a theme or colour change redraws it.
        ResourcesChanged += (_, _) => InvalidateParts();
        ActualThemeVariantChanged += (_, _) => InvalidateParts();
    }

    public string? Backend
    {
        get => GetValue(BackendProperty);
        set => SetValue(BackendProperty, value);
    }

    /// <summary>
    /// A single brush in place of the provider's colors and opacity.
    /// </summary>
    public IBrush? Tint
    {
        get => GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    /// <summary>Rendered size in pixels.</summary>
    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public double FillOpacity
    {
        get => GetValue(FillOpacityProperty);
        set => SetValue(FillOpacityProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BackendProperty || change.Property == FillOpacityProperty)
        {
            _parts = null;
        }
    }

    private void InvalidateParts()
    {
        _parts = null;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext context)
    {
        var parts = _parts ??= ResolveParts();
        if (parts.Length == 0)
        {
            return;
        }

        var scale = Size / 24.0;
        var offset = new Point((Bounds.Width - Size) / 2, (Bounds.Height - Size) / 2);
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset.X, offset.Y)))
        {
            var tint = Tint;
            foreach (var (geometry, brush) in parts)
            {
                context.DrawGeometry(tint ?? brush, null, geometry);
            }
        }
    }

    private (Geometry Geometry, IBrush Brush)[] ResolveParts()
    {
        var backend = AgentBackends.Normalize(Backend);
        if (backend == AgentBackends.OpenCode)
        {
            return Collect(Part("IconOpenCodeBlock", "TextMutedBrush"), Part("IconOpenCodeFrame", "TextPrimaryBrush"));
        }

        if (backend == AgentBackends.Codex)
        {
            return Collect(Part("IconChatGPT", "TextPrimaryBrush"));
        }

        if (backend == AgentBackends.Antigravity)
        {
            return Collect(Part("IconAntigravity", "AntigravityBrandBrush"));
        }

        return Collect(Part("IconClaude", "ClaudeBrandBrush"));
    }

    private (Geometry Geometry, IBrush Brush)? Part(string geometry, string brush)
    {
        if (this.TryFindResource(geometry, out var g) && g is Geometry data
            && this.TryFindResource(brush, ActualThemeVariant, out var b) && b is IBrush fill)
        {
            var alpha = Math.Clamp(FillOpacity, 0, 1);
            if (alpha < 1.0 && fill is ISolidColorBrush solid)
            {
                fill = new ImmutableSolidColorBrush(solid.Color, solid.Opacity * alpha);
            }

            if (alpha < 1.0 && fill is LinearGradientBrush gradient)
            {
                fill = new LinearGradientBrush
                {
                    StartPoint = gradient.StartPoint,
                    EndPoint = gradient.EndPoint,
                    GradientStops = gradient.GradientStops,
                    Opacity = gradient.Opacity * alpha,
                };
            }

            return (data, fill);
        }

        return null;
    }

    private static (Geometry Geometry, IBrush Brush)[] Collect(params (Geometry Geometry, IBrush Brush)?[] items)
    {
        var count = 0;
        foreach (var item in items)
        {
            if (item.HasValue) count++;
        }

        if (count == 0)
        {
            return [];
        }

        var result = new (Geometry Geometry, IBrush Brush)[count];
        var i = 0;
        foreach (var item in items)
        {
            if (item.HasValue) result[i++] = item.Value;
        }

        return result;
    }
}
