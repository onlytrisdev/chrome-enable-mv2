using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;
using System.Runtime.InteropServices;
using Mv2Enabler;
// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Mv2Enabler_Gui;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : Application
{
    private Window? _window;
    internal static bool AutoLaunchRequested { get; private set; }
    internal static IReadOnlyList<string> ChromeArguments { get; private set; } = [];
    internal static Mv2Enabler.StartupUpdateResult StartupUpdate { get; private set; } = new(null, null);
    internal static string? BrowserExecutablePath { get; private set; }
    /// <summary>
    /// Initializes the singleton application object.  This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Invoked when the application is launched.
    /// </summary>
    /// <param name="args">Details about the launch request and process.</param>
    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        var options = LauncherArguments.Parse(
    Environment.GetCommandLineArgs().Skip(1).ToArray());

        BrowserExecutablePath = options.BrowserExecutablePath;

        if (options.AutoLaunch)
        {
            try
            {
                var installation = string.IsNullOrWhiteSpace(
                    options.BrowserExecutablePath)
                    ? ChromeInstallationFinder.Find()
                    : ChromeInstallationFinder.Find(options.BrowserExecutablePath);

                LaunchFromShortcut(installation, options.ChromeArguments);
            }
            catch (Exception error)
            {
                ShowLaunchError(error.Message);
            }
            finally
            {
                Exit();
            }

            return;
        }

        _window = new MainWindow();
        _window.Activate();
    }

    private static void LaunchFromShortcut(
        ChromeInstallation installation,
        IReadOnlyList<string> arguments)
    {
        // If the browser window was closed using the X button and only background elements remain, we remove them.
        BrowserInstanceHelper.KillBackgroundTailsIfNoWindow(installation);

        var session = RunningChromeSession.Inspect(
            installation, arguments);
        if (session.State == ChromeSessionState.Unknown &&
            RunningChromeSession.LastInspectionFailure is { } failure &&
            (failure.Contains("actual=unreadable", StringComparison.OrdinalIgnoreCase) ||
             failure.Contains("No browser root process was found", StringComparison.OrdinalIgnoreCase)))
        {
            BrowserInstanceHelper.ForceKillAllBrowserProcesses(installation);
            session = RunningChromeSession.Inspect(installation, arguments);
        }

        switch (session.State)
        {
            case ChromeSessionState.Patched:
                if (RunningChromeSession.TryOpenPatchedWindow(
                    installation, arguments))
                {
                    return;
                }

                throw new InvalidOperationException(
                    "The patched browser is running, but a new window could not be opened. " +
                    RunningChromeSession.LastOpenFailure);

            case ChromeSessionState.Unpatched:
                if (!RunningChromeSession.TryPatchUnpatchedSession(
                    installation, arguments, session))
                {
                    throw new InvalidOperationException(
                        "Could not safely activate MV2 in the existing browser. " +
                        RunningChromeSession.LastPatchFailure);
                }

                if (!RunningChromeSession.TryOpenPatchedWindow(
                    installation, arguments))
                {
                    throw new InvalidOperationException(
                        "The browser was patched, but opening a new window failed. " +
                        RunningChromeSession.LastOpenFailure);
                }

                return;

            case ChromeSessionState.Partial:
                throw new InvalidOperationException(
                    $"The browser has a partially applied patch (PID {session.ProcessId}). " +
                    "A new window will not be opened.");

            case ChromeSessionState.Unknown:
                throw new InvalidOperationException(
                    "Could not verify the browser process. " +
                    RunningChromeSession.LastInspectionFailure);

            case ChromeSessionState.NoChrome:
                break;

            default:
                throw new InvalidOperationException("Unexpected browser session state.");
        }

        // A completely new startup when no existing instance exists.
        var report = AnalysisService.Analyze(installation);
        if (!report.Success || report.Target is not { State: PatchState.Original } target)
        {
            throw new InvalidOperationException(
                "Could not verify a safe MV2 patch for this browser.");
        }

        ChromeProfileRepair.RepairBeforeLaunch(
            installation, arguments);
        var launch = ChromeDebugLauncher.Launch(
            installation, target, arguments, TimeSpan.FromSeconds(20));
        BrowserInstanceHelper.WatchAndPatchAllBrowserProcesses(
            installation,
            target,
            launch.ModulePath,
            TimeSpan.FromSeconds(3.5));
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
    private static extern int ShowLaunchErrorNative(
    IntPtr hWnd,
    string text,
    string caption,
    uint type);

    private static void ShowLaunchError(string message)
    {
        _ = ShowLaunchErrorNative(
            IntPtr.Zero,
            message,
            "MV2 Enabler",
            0x10);
    }
}
