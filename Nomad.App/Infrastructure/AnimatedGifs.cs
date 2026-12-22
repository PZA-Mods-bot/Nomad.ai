using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Nomad.App.Infrastructure;

/// <summary>A decoded animated GIF: its frames (at the shown image's size) and how long each stays up.</summary>
internal sealed record GifFrames(IReadOnlyList<Bitmap> Frames, IReadOnlyList<TimeSpan> Durations, TimeSpan Total);

/// <summary>
/// The animated GIFs behind shown images: <see cref="Register"/> keeps a GIF's bytes beside the still image made from it (its first
/// frame), and <see cref="FramesOf"/> decodes the frames once, off the UI thread, for every control that shows that image.
/// </summary>
internal static class AnimatedGifs
{
    /// <summary>Frames past this many bytes in all (width × height × 4 × frames) are not decoded: the GIF stays a still image.</summary>
    private const long MaxDecodedBytes = 256L * 1024 * 1024;

    private static readonly ConditionalWeakTable<Bitmap, Lazy<Task<GifFrames?>>> Gifs = new();

    /// <summary>Remembers that <paramref name="still"/> shows the GIF <paramref name="data"/>; nothing is decoded yet.</summary>
    public static void Register(Bitmap still, byte[] data)
    {
        var size = still.PixelSize;
        Gifs.AddOrUpdate(still, new Lazy<Task<GifFrames?>>(() => Task.Run(() => Decode(data, size))));
    }

    /// <summary>The frames of the GIF <paramref name="still"/> shows, or null when it is no animated GIF (or too large to animate).</summary>
    public static Task<GifFrames?>? FramesOf(Bitmap? still) =>
        still is not null && Gifs.TryGetValue(still, out var frames) ? frames.Value : null;

    private static GifFrames? Decode(byte[] data, PixelSize size)
    {
        try
        {
            using var codec = SKCodec.Create(new MemoryStream(data));
            if (codec is null || codec.FrameCount < 2)
            {
                return null;
            }

            var infos = codec.FrameInfo;
            if ((long)size.Width * size.Height * 4 * infos.Length > MaxDecodedBytes)
            {
                return null;
            }

            var full = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var shown = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var canvases = new SKBitmap?[infos.Length];
            var frames = new List<Bitmap>(infos.Length);
            var durations = new List<TimeSpan>(infos.Length);
            try
            {
                for (var i = 0; i < infos.Length; i++)
                {
                    // A frame drawn over an earlier one starts from that one's pixels.
                    var canvas = new SKBitmap(full);
                    var required = infos[i].RequiredFrame;
                    if (required >= 0 && canvases[required] is { } prior)
                    {
                        prior.CopyTo(canvas);
                    }
                    else
                    {
                        canvas.Erase(SKColors.Transparent);
                        required = -1;
                    }

                    var result = codec.GetPixels(full, canvas.GetPixels(), new SKCodecOptions(i, required));
                    if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
                    {
                        canvas.Dispose();
                        return null;
                    }

                    canvases[i] = canvas;
                    frames.Add(ToBitmap(canvas, shown));

                    // As browsers do: a frame of 10 ms or less (often 0) stays up 100 ms.
                    durations.Add(TimeSpan.FromMilliseconds(infos[i].Duration <= 10 ? 100 : infos[i].Duration));
                }
            }
            finally
            {
                foreach (var canvas in canvases)
                {
                    canvas?.Dispose();
                }
            }

            return new GifFrames(frames, durations, TimeSpan.FromTicks(durations.Sum(d => d.Ticks)));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OutOfMemoryException or ExternalException)
        {
            return null;
        }
    }

    /// <summary>A frame as an Avalonia bitmap at the shown image's size.</summary>
    private static Bitmap ToBitmap(SKBitmap frame, SKImageInfo shown)
    {
        using var scaled = shown.Width == frame.Width && shown.Height == frame.Height
            ? null
            : frame.Resize(shown, new SKSamplingOptions(SKCubicResampler.Mitchell));
        var source = scaled ?? frame;
        return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, source.GetPixels(), new PixelSize(source.Width, source.Height),
            new Vector(96, 96), source.RowBytes);
    }
}
