using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Nomad.App.Infrastructure;

/// <summary>
/// The whip's sound: a clip of a whip being cracked ("Whip" on myinstants.com, uploaded by cacovsky; it states no licence),
/// a swish and, 0.24 s in, the crack. It is played whole from the start of a swing, so the crack always follows the swish as
/// it does in the clip; the whip shows its crack when the sound gets there.
/// </summary>
internal static partial class WhipSound
{
    /// <summary>
    /// The clip among the app's assets.
    /// </summary>
    private const string Asset = "whip.wav";

    /// <summary>
    /// <c>SND_ASYNC</c>: PlaySound returns at once and the sound plays on.
    /// </summary>
    private const uint PlayAsync = 0x0001;

    /// <summary>
    /// <c>SND_NODEFAULT</c>: silence rather than the system's default sound when this one can't be played.
    /// </summary>
    private const uint PlayNoDefault = 0x0002;

    /// <summary>
    /// <c>SND_MEMORY</c>: the sound is a WAV file in memory, not a file's name.
    /// </summary>
    private const uint PlayFromMemory = 0x0004;

    /// <summary>
    /// The clip as a WAV file in memory, pinned: Windows plays it from there after <see cref="PlaySound"/> has returned.
    /// </summary>
    private static readonly Lazy<byte[]> Wav = new(Load);

    /// <summary>
    /// The clip as a file, for the players other systems have (they play files, not memory).
    /// </summary>
    private static readonly Lazy<string> WavFile = new(WriteFile);

    /// <summary>
    /// Guards <see cref="_last"/>.
    /// </summary>
    private static readonly Lock Gate = new();

    /// <summary>
    /// The last play or stop asked for; the next one runs after it, so they happen in the order they were asked.
    /// </summary>
    private static Task _last = Task.CompletedTask;

    /// <summary>
    /// The command that played the clip last time, tried first the next.
    /// </summary>
    private static string? _player;

    /// <summary>
    /// The player playing the clip, on systems that play it with one; null when none was started.
    /// </summary>
    private static Process? _playing;

    /// <summary>
    /// Nothing is played: a scripted run whose window stays invisible (a screenshot) must not be heard either.
    /// </summary>
    public static bool IsMuted { get; set; }

    /// <summary>
    /// Plays the clip from its start, cutting off one still playing. It doesn't wait: starting the audio device can take a
    /// moment, so that happens off the UI thread. The clip itself is read here, on the UI thread, where the app's assets are.
    /// </summary>
    public static void Play()
    {
        if (IsMuted) return;

        try
        {
            var wav = Wav.Value;
            Enqueue(() => PlayNow(wav));
        }
        catch (Exception)
        {
            // The clip can't be read: the whip is silent.
        }
    }

    /// <summary>
    /// Stops the clip where it is.
    /// </summary>
    public static void Stop()
    {
        if (!IsMuted) Enqueue(StopNow);
    }

    /// <summary>
    /// Runs a play or a stop off the UI thread, after the ones asked for before it.
    /// </summary>
    private static void Enqueue(Action action)
    {
        lock (Gate)
        {
            _last = _last.ContinueWith(_ => Quietly(action), TaskScheduler.Default);
        }
    }

    /// <summary>
    /// Runs it; with no audio device or no player, the whip is silent.
    /// </summary>
    private static void Quietly(Action action)
    {
        try
        {
            action();
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// Plays the clip, the way this system can.
    /// </summary>
    private static void PlayNow(byte[] wav)
    {
        if (OperatingSystem.IsWindows())
        {
            PlayFromPinned(wav);
            return;
        }

        StopNow();
        PlayFile(WavFile.Value);
    }

    /// <summary>
    /// Stops the clip, the way this system can.
    /// </summary>
    private static void StopNow()
    {
        if (OperatingSystem.IsWindows())
        {
            PlaySound(0, 0, 0);
            return;
        }

        using var playing = _playing;
        _playing = null;
        if (playing is { HasExited: false }) playing.Kill();
    }

    /// <summary>
    /// Windows: plays the WAV file straight from memory; a sound still playing is cut off by the new one.
    /// </summary>
    private static unsafe void PlayFromPinned(byte[] wav)
    {
        // The array is on the pinned heap, so its address stays good while the sound plays.
        fixed (byte* start = wav)
        {
            PlaySound((nint)start, 0, PlayFromMemory | PlayAsync | PlayNoDefault);
        }
    }

    /// <summary>
    /// Linux and macOS: plays the file with the first command-line player that is installed.
    /// </summary>
    private static void PlayFile(string path)
    {
        string[] players = OperatingSystem.IsMacOS() ? ["afplay"] : ["paplay", "pw-play", "aplay"];
        foreach (var player in players.OrderByDescending(p => p == _player))
        {
            if (Start(player, path) is not { } started) continue;

            _player = player;
            _playing = started;
            return;
        }
    }

    /// <summary>
    /// Starts a player on the file. Null when it isn't installed.
    /// </summary>
    private static Process? Start(string player, string path)
    {
        try
        {
            var start = new ProcessStartInfo(player) { UseShellExecute = false };
            start.ArgumentList.Add(path);
            return Process.Start(start);
        }
        catch (Exception)
        {
            return null; // Not installed.
        }
    }

    /// <summary>
    /// Reads the clip from the app's assets onto the pinned heap.
    /// </summary>
    private static byte[] Load()
    {
        using var asset = AssetLoader.Open(new Uri($"avares://Nomad.ai/Assets/{Asset}"));
        var wav = GC.AllocateArray<byte>((int)asset.Length, pinned: true);
        asset.ReadExactly(wav);
        return wav;
    }

    /// <summary>
    /// Writes the clip to the temporary folder, for a player to read.
    /// </summary>
    private static string WriteFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Nomad");
        Directory.CreateDirectory(folder);

        var path = Path.Combine(folder, Asset);
        File.WriteAllBytes(path, Wav.Value);
        return path;
    }

    /// <summary>
    /// Windows' PlaySound: plays a WAV file, here one in memory; with no sound given, stops the one playing.
    /// </summary>
    [LibraryImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PlaySound(nint sound, nint module, uint flags);
}
