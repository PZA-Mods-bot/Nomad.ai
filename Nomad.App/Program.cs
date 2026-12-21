using Avalonia;
using Nomad.App.Infrastructure;
using Nomad.Core.Process;
using Nomad.Core.Settings;

namespace Nomad.App;

internal static class Program
{
    /// <summary>Command-line test hooks (all inactive in normal use).</summary>
    public static DevOptions Dev { get; private set; } = new();

    /// <summary>Settings, loaded before Avalonia starts.</summary>
    public static NomadSettings Settings { get; private set; } = new();

    public static string SettingsPath { get; private set; } = SettingsStore.DefaultPath;

    /// <summary>This process as the one Nomad.ai of the user (null for scripted <c>--dev-*</c> runs).</summary>
    public static SingleInstance? Instance { get; private set; }

    /// <summary>The session a clicked notification asks for (it opens once the sessions are loaded).</summary>
    public static string? LaunchSessionId { get; private set; }

    /// <summary>
    /// A debug run started with <c>--dev-*</c> options.
    /// </summary>
    public static bool IsDebugRun { get; private set; }

    /// <summary>
    /// Show the title bar stripes and DEBUG label unless previewing the regular window chrome.
    /// </summary>
    public static bool ShowDebugBanner { get; private set; }

    /// <summary>
    /// Whether Velopack just restarted this process after an update apply attempt (succeeded or failed).
    /// </summary>
    public static bool RestartedByUpdater { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        var entered = DateTime.Now;

        // An agent (Antigravity) started this copy as its chat-tools server: relay to the Nomad that named the pipe, nothing else.
        if (args is [Nomad.Core.Agents.ChatBridge.Argument, var pipe, var chatKey])
        {
            LeaveInstallDirectory();
            return Nomad.Core.Agents.ChatBridge.Relay(pipe, chatKey);
        }

        // Velopack's install/update/uninstall fast-exit hooks run before SingleInstance (Update.exe invokes
        // --veloapp-obsolete while the old instance is still alive) and exit inside Run().
        if (IsVelopackHook(args))
        {
            Velopack.VelopackApp.Build().Run();
            return 0;
        }

        // A notification clicked names its session. Already running: hand off to that window before VelopackApp.Run()
        // so AutoApplyOnStartup cannot kill the running Nomad and its active turns.
        LaunchSessionId = WindowsToast.SessionFromLaunch(args);
        IsDebugRun = args.Any(a => a.StartsWith("--dev-", StringComparison.Ordinal));
        ShowDebugBanner = IsDebugRun && !args.Contains("--dev-no-banner");
        if (!IsDebugRun)
        {
            Instance = SingleInstance.Claim(LaunchSessionId);
            if (Instance is null) return 0;
        }

        // Velopack startup housekeeping and applying a downloaded update left behind by an earlier exit.
        Velopack.VelopackApp.Build()
            .SetAutoApplyOnStartup(!IsDebugRun)
            .OnRestarted(_ => RestartedByUpdater = true)
            .Run();

        if (!IsDebugRun) LeaveInstallDirectory();

        // Folders saved to PATH after Explorer started (a fresh Git install) reach git, gh and the agent CLIs' shells too.
        SavedPath.Refresh();

        Dev = DevOptions.Parse(args);
        PerfProbe.Mark("mainMs", entered);
        SettingsPath = Dev.SettingsPath ?? SettingsStore.DefaultPath;
        Settings = SettingsStore.Load(SettingsPath);
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            // Every claude process this app started dies with it (the job object would also do this).
            ClaudeCliProcess.KillAllOwned();
            Nomad.Core.OpenCode.OpenCodeServer.KillShared();
            Nomad.Core.Codex.CodexServer.KillShared();
            Instance?.Dispose();
        }
    }

    /// <summary>
    /// Whether <paramref name="args"/> invokes one of Velopack's fast-exit lifecycle hooks (<c>--veloapp-*</c> or
    /// <c>--squirrel-*</c>).
    /// </summary>
    private static bool IsVelopackHook(string[] args) =>
        args.Length >= 2
        && (args[0].StartsWith("--veloapp-", StringComparison.OrdinalIgnoreCase)
            || args[0].StartsWith("--squirrel-", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Moves the working directory out of the install folder so child apps launched from Nomad (viewers, browsers,
    /// tools) do not inherit <c>current\</c> as their working directory and block Velopack from replacing it on update.
    /// </summary>
    private static void LeaveInstallDirectory()
    {
        try
        {
            var installDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory));
            var currentDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Environment.CurrentDirectory));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var inside = string.Equals(currentDir, installDir, comparison)
                || currentDir.StartsWith(installDir + Path.DirectorySeparatorChar, comparison);
            if (!inside) return;

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var target = !string.IsNullOrEmpty(home) && Directory.Exists(home) ? home : Path.GetTempPath();
            Environment.CurrentDirectory = target;
        }
        catch (Exception)
        {
            // Best-effort: never fail startup if the working directory cannot be read or changed.
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Popups are drawn inside the window, so menus show up in --dev-screenshot captures.
            .With(new Win32PlatformOptions
            {
                OverlayPopups = true,
                // GPU through ANGLE (Direct3D 11): far faster than Skia's software renderer. Native
                // OpenGL and Vulkan commit 2-3x more memory. Software only when no GPU is usable.
                RenderingMode = [Win32RenderingMode.AngleEgl, Win32RenderingMode.Software],
            })
            .With(new X11PlatformOptions
            {
                OverlayPopups = true,
            })
            .WithInterFont()
            .LogToTrace();
}
