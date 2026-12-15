using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Nomad.App.Infrastructure;

/// <summary>
/// <c>--dev-perf &lt;file&gt;</c>: measures a scripted run (startup milestones, memory when idle and after scrolling, frame times
/// while the transcript scrolls every frame) and writes them to a JSON file, so builds can be compared.
/// </summary>
internal static class PerfProbe
{
    #region Startup milestones

    /// <summary>
    /// The milestones so far: a name and the milliseconds since the process started.
    /// </summary>
    private static readonly List<(string Name, double Ms)> Marks = [];

    /// <summary>
    /// When the OS started this process (read on first use, so a normal run never asks).
    /// </summary>
    private static DateTime? _processStart;

    /// <summary>
    /// Records a startup milestone (only in a <c>--dev-perf</c> run).
    /// </summary>
    public static void Mark(string name, DateTime? at = null)
    {
        if (Program.Dev.PerfPath is null) return;

        Marks.Add((name, ((at ?? DateTime.Now) - ProcessStart).TotalMilliseconds));
    }

    /// <summary>
    /// Records a milestone once the UI thread has finished the frame in progress (layout and render included).
    /// </summary>
    public static void MarkAfterRender(string name) =>
        Dispatcher.UIThread.Post(() => Mark(name), DispatcherPriority.Background);

    /// <summary>
    /// Records a milestone once the window has drawn its first frame.
    /// </summary>
    public static void MarkFirstFrame(TopLevel top) => top.RequestAnimationFrame(_ => MarkAfterRender("firstFrameMs"));

    /// <summary>
    /// When the OS started this process.
    /// </summary>
    private static DateTime ProcessStart => _processStart ??= Process.GetCurrentProcess().StartTime;

    #endregion

    #region Benchmark

    /// <summary>
    /// Pixels the transcript scrolls by on every frame (about 2400 px/s at 60 Hz: a brisk wheel scroll).
    /// </summary>
    private const double ScrollStep = 40;

    /// <summary>
    /// Waits for the run to settle, samples memory, scrolls the transcript every frame for a while, samples again, and saves
    /// everything to <paramref name="path"/>.
    /// </summary>
    public static async Task RunAsync(TopLevel top, ScrollViewer? scroller, string path, double settleSeconds, double scrollSeconds)
    {
        var settled = DateTime.Now - ProcessStart;
        if (settled.TotalSeconds < settleSeconds) await Task.Delay(TimeSpan.FromSeconds(settleSeconds) - settled);

        var idle = MemorySample.Take();
        var frames = scroller is null ? new FrameStats() : await ScrollAsync(top, scroller, scrollSeconds);
        var scrolled = MemorySample.Take();

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await File.WriteAllTextAsync(path, Json(idle, scrolled, frames));
    }

    /// <summary>
    /// Scrolls the transcript by <see cref="ScrollStep"/> on every frame (up first, turning at either end) and times the frames.
    /// </summary>
    private static Task<FrameStats> ScrollAsync(TopLevel top, ScrollViewer scroller, double seconds)
    {
        var stats = new FrameStats();
        var done = new TaskCompletionSource<FrameStats>();
        var clock = Stopwatch.StartNew();
        var cpuStart = Process.GetCurrentProcess().TotalProcessorTime;
        var direction = -1.0;
        var last = 0.0;

        void Frame(TimeSpan _)
        {
            var now = clock.Elapsed.TotalMilliseconds;
            if (last > 0) stats.Intervals.Add(now - last);

            last = now;
            if (now >= seconds * 1000)
            {
                stats.WallMs = now;
                stats.CpuMs = (Process.GetCurrentProcess().TotalProcessorTime - cpuStart).TotalMilliseconds;
                done.TrySetResult(stats);
                return;
            }

            direction = NextDirection(scroller, direction);
            scroller.Offset += new Avalonia.Vector(0, direction * ScrollStep);
            Dispatcher.UIThread.Post(() => stats.Busy.Add(clock.Elapsed.TotalMilliseconds - now), DispatcherPriority.Background);
            top.RequestAnimationFrame(Frame);
        }

        top.RequestAnimationFrame(Frame);
        return done.Task;
    }

    /// <summary>
    /// The direction to scroll in next: turns around at the top and at the bottom of the transcript.
    /// </summary>
    private static double NextDirection(ScrollViewer scroller, double direction)
    {
        var y = scroller.Offset.Y;
        var bottom = scroller.Extent.Height - scroller.Viewport.Height;
        if (direction < 0 && y <= 0) return 1;
        if (direction > 0 && y >= bottom - 1) return -1;

        return direction;
    }

    #endregion

    #region Report

    /// <summary>
    /// The report: build flavour, milestones, both memory samples and the frame statistics.
    /// </summary>
    private static string Json(MemorySample idle, MemorySample scrolled, FrameStats frames)
    {
        var json = new StringBuilder("{\n");
        var flavour = !System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported ? "aot" : "jit";
        json.Append(CultureInfo.InvariantCulture, $"  \"runtime\": \"{flavour}\",\n");
        foreach (var (name, ms) in Marks)
        {
            json.Append(CultureInfo.InvariantCulture, $"  \"{name}\": {ms:F0},\n");
        }

        json.Append("  \"idle\": ").Append(idle.Json()).Append(",\n");
        json.Append("  \"afterScroll\": ").Append(scrolled.Json()).Append(",\n");
        json.Append("  \"scroll\": ").Append(frames.Json()).Append('\n');
        return json.Append("}\n").ToString();
    }

    /// <summary>
    /// The process's memory at one moment, in MB.
    /// </summary>
    private sealed record MemorySample(double WorkingSet, double Private, double PeakWorkingSet, double GcHeap)
    {
        /// <summary>
        /// Samples the memory now.
        /// </summary>
        public static MemorySample Take()
        {
            var process = Process.GetCurrentProcess();
            const double mb = 1024 * 1024;
            var heap = GC.GetGCMemoryInfo().HeapSizeBytes;
            return new MemorySample(process.WorkingSet64 / mb, process.PrivateMemorySize64 / mb, process.PeakWorkingSet64 / mb, heap / mb);
        }

        /// <summary>
        /// The sample as a JSON object.
        /// </summary>
        public string Json() => string.Create(CultureInfo.InvariantCulture,
            $"{{ \"workingSetMb\": {WorkingSet:F0}, \"privateMb\": {Private:F0}, \"peakWorkingSetMb\": {PeakWorkingSet:F0}, \"gcHeapMb\": {GcHeap:F0} }}");
    }

    /// <summary>
    /// Frame timings of the scroll: the time between frames and the UI thread's time per frame (scroll, layout, render).
    /// </summary>
    private sealed class FrameStats
    {
        /// <summary>
        /// Milliseconds between consecutive frames.
        /// </summary>
        public List<double> Intervals { get; } = [];

        /// <summary>
        /// Milliseconds the UI thread spent on each frame.
        /// </summary>
        public List<double> Busy { get; } = [];

        /// <summary>
        /// How long the scroll ran.
        /// </summary>
        public double WallMs { get; set; }

        /// <summary>
        /// CPU time the whole process used meanwhile (every thread).
        /// </summary>
        public double CpuMs { get; set; }

        /// <summary>
        /// The statistics as a JSON object.
        /// </summary>
        public string Json()
        {
            if (Intervals.Count == 0) return "null";

            var median = Percentile(Intervals, 50);
            var janky = Intervals.Count(i => i > median * 1.5);
            return string.Create(CultureInfo.InvariantCulture,
                $"{{ \"frames\": {Intervals.Count}, \"fps\": {Intervals.Count / (Intervals.Sum() / 1000):F1}, " +
                $"\"intervalP50\": {median:F1}, \"intervalP95\": {Percentile(Intervals, 95):F1}, \"intervalP99\": {Percentile(Intervals, 99):F1}, " +
                $"\"intervalMax\": {Intervals.Max():F1}, \"janky\": {janky}, " +
                $"\"busyP50\": {Percentile(Busy, 50):F2}, \"busyP95\": {Percentile(Busy, 95):F2}, \"busyMax\": {Busy.DefaultIfEmpty().Max():F1}, " +
                $"\"cpuPct\": {CpuMs / WallMs * 100:F0} }}");
        }

        /// <summary>
        /// The value below which <paramref name="percent"/> % of the values fall.
        /// </summary>
        private static double Percentile(List<double> values, double percent)
        {
            if (values.Count == 0) return 0;

            var sorted = values.Order().ToList();
            var index = (int)Math.Ceiling(percent / 100 * sorted.Count) - 1;
            return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
        }
    }

    #endregion
}
