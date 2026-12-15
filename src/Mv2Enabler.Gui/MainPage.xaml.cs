using System.Diagnostics;
using System.Text;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Mv2Enabler;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Mv2Enabler_Gui;

/// <summary>
/// The main content page displayed inside the application window.
/// Add your UI logic, event handlers, and data binding here.
/// </summary>
public sealed partial class MainPage : Page
{
    private readonly DispatcherTimer _processTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private ChromeInstallation? _installation;
    private AnalysisReport? _analysis;
    private ReleaseUpdate? _availableUpdate;
    private (string Key, object[] Arguments)? _updateStatus;
    private bool _busy;
    private bool _analysisFailed;
    private bool _checkingUpdate;
    private bool _installingUpdate;
    private bool _initializingSettings = true;

    public MainPage()
    {
        InitializeComponent();
        LocalizationService.Initialize();
        SelectCurrentLanguage();
        LoadSettings();
        ApplyLanguage();
        Loaded += MainPage_Loaded;
        Unloaded += MainPage_Unloaded;
        _processTimer.Tick += (_, _) => UpdateProcessState();
    }

    private async void MainPage_Loaded(object sender, RoutedEventArgs e)
    {
        _processTimer.Start();
        _availableUpdate = App.StartupUpdate.Update;
        InstallUpdateButton.Visibility = _availableUpdate is null ? Visibility.Collapsed : Visibility.Visible;
        if (_availableUpdate is not null)
            SetUpdateStatus("UpdateAvailable", _availableUpdate.Version);
        else if (App.StartupUpdate.Error is { } error)
            SetUpdateStatus("UpdateCheckFailed", error);
        if (App.AutoLaunchRequested)
        {
            OpenExtensionsCheckBox.IsChecked = false;
        }

        await AnalyzeAsync();
        if (App.StartupUpdate.Update is { } startupUpdate)
        {
            ShowMessage(InfoBarSeverity.Informational, T("UpdateAvailable", startupUpdate.Version), T("ReviewUpdateBeforeLaunch"));
            return;
        }
        if (App.AutoLaunchRequested)
        {
            if (_analysis?.Success == true)
            {
                await LaunchAsync();
            }
            else
            {
                ShowMessage(InfoBarSeverity.Warning, T("AutoLaunchUnavailable"), T("UnsupportedChrome"));
            }
        }
    }

    private void MainPage_Unloaded(object sender, RoutedEventArgs e) => _processTimer.Stop();

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await AnalyzeAsync();
        if (ProfileExpander.IsExpanded) await ScanProfilesAsync();
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageComboBox.SelectedItem is not ComboBoxItem { Tag: string language })
        {
            return;
        }

        LocalizationService.SetLanguage(language);
        ResultInfoBar.IsOpen = false;
        ApplyLanguage();
    }

    private async Task AnalyzeAsync()
    {
        SetBusy(true);
        _analysisFailed = false;
        ResultInfoBar.IsOpen = false;
        AnalysisStatusText.Text = T("AnalyzingSemantic");
        AnalysisStatusDot.Background = Brush(Colors.Gray);

        try
        {
            var result = await Task.Run(() =>
            {
                var installation = ChromeInstallationFinder.Find();
                return (Installation: installation, Report: AnalysisService.Analyze(installation));
            });

            _installation = result.Installation;
            _analysis = result.Report;
            ChromeVersionText.Text = T("Version", result.Report.Version);
            ChromePathText.Text = result.Report.ChromePath;
            DetailsTextBox.Text = FormatReport(result.Report);

            if (result.Report.Success && result.Report.Target is not null)
            {
                AnalysisStatusText.Text = ReadyStatus(result.Report);
                AnalysisStatusDot.Background = Brush(Colors.LimeGreen);
            }
            else
            {
                AnalysisStatusText.Text = T("NoSafeTarget");
                AnalysisStatusDot.Background = Brush(Colors.OrangeRed);
                ShowMessage(
                    InfoBarSeverity.Error,
                    T("CannotOpenChrome"),
                    T("UnsupportedChrome"));
            }
        }
        catch (Exception exception)
        {
            _installation = null;
            _analysis = null;
            _analysisFailed = true;
            AnalysisStatusText.Text = T("CannotAnalyze");
            AnalysisStatusDot.Background = Brush(Colors.OrangeRed);
            DetailsTextBox.Text = exception.ToString();
            ShowMessage(InfoBarSeverity.Error, T("AnalysisError"), exception.Message);
        }
        finally
        {
            SetBusy(false);
            UpdateProcessState();
        }
    }

    private async void LaunchButton_Click(object sender, RoutedEventArgs e) => await LaunchAsync();

    private async Task LaunchAsync()
    {
        if (_installation is null || _analysis?.Target is null || !_analysis.Success)
        {
            await AnalyzeAsync();
            if (_installation is null || _analysis?.Target is null || !_analysis.Success)
            {
                return;
            }
        }

        var selectedInstallation = _installation;
        IReadOnlyList<string> chromeArguments = OpenExtensionsCheckBox.IsChecked == true
            ? [.. _chromeArguments, "chrome://extensions/"]
            : _chromeArguments;

        SetBusy(true);
        ResultInfoBar.IsOpen = false;
        var launched = false;
        try
        {
            _ = ChromeProfileSelection.Parse(chromeArguments);
            var inspection = await Task.Run(() => RunningChromeSession.Inspect(selectedInstallation, chromeArguments));
            if (inspection.State != ChromeSessionState.NoChrome)
            {
                if (RestartUnpatchedCheckBox.IsChecked != true || !inspection.CanRestart)
                {
                    ShowMessage(
                        InfoBarSeverity.Warning,
                        T("CannotOpenChrome"),
                        RestartUnpatchedCheckBox.IsChecked != true
                            ? T("CloseChrome")
                            : T("CannotRestartRunningChrome"));
                    return;
                }

                BusyRing.IsActive = false;
                var initialDialog = new ContentDialog
                {
                    Name = "CloseSessionDialog",
                    XamlRoot = this.XamlRoot ?? Content.XamlRoot,
                    Title = T("CloseSessionDialogTitle"),
                    Content = T("CloseSessionDialogContent"),
                    PrimaryButtonText = T("CloseSessionConfirm"),
                    CloseButtonText = T("Cancel"),
                    DefaultButton = ContentDialogButton.Close
                };

                AutomationProperties.SetAutomationId(initialDialog, "CloseSessionDialog");
                var initialResult = await initialDialog.ShowAsync();
                if (initialResult != ContentDialogResult.Primary)
                {
                    return;
                }

                BusyRing.IsActive = true;
                var closed = await Task.Run(() => RunningChromeSession.CloseUnpatchedSession(selectedInstallation, chromeArguments, forceClose: false, TimeSpan.FromSeconds(8), inspection));
                if (!closed)
                {
                    var stillRunning = await Task.Run(() => RunningChromeSession.Inspect(selectedInstallation, chromeArguments));
                    if (!stillRunning.CanRestart || stillRunning.ProcessId != inspection.ProcessId ||
                        stillRunning.StartTimeUtcTicks != inspection.StartTimeUtcTicks)
                    {
                        ShowMessage(InfoBarSeverity.Error, T("CannotOpenChrome"), T("CannotRestartRunningChrome"));
                        return;
                    }
                    BusyRing.IsActive = false;
                    var forceDialog = new ContentDialog
                    {
                        Name = "ForceCloseDialog",
                        XamlRoot = this.XamlRoot ?? Content.XamlRoot,
                        Title = T("ForceCloseDialogTitle"),
                        Content = T("ForceCloseDialogContent"),
                        PrimaryButtonText = T("ForceCloseConfirm"),
                        CloseButtonText = T("Cancel"),
                        DefaultButton = ContentDialogButton.Close
                    };

                    AutomationProperties.SetAutomationId(forceDialog, "ForceCloseDialog");
                    var forceResult = await forceDialog.ShowAsync();
                    if (forceResult != ContentDialogResult.Primary)
                    {
                        return;
                    }

                    BusyRing.IsActive = true;
                    var forceClosed = await Task.Run(() => RunningChromeSession.CloseUnpatchedSession(selectedInstallation, chromeArguments, forceClose: true, TimeSpan.FromSeconds(8), inspection));
                    if (!forceClosed)
                    {
                        ShowMessage(InfoBarSeverity.Error, T("CannotOpenChrome"), T("CannotRestartRunningChrome"));
                        return;
                    }
                }
            }

            await Task.Run(() =>
            {
                ChromeDebugLauncher.EnsureChromeIsNotRunning(selectedInstallation);
                // Chrome may update while a confirmation dialog is open. Do not launch with
                // a stale installation/RVA snapshot after the existing session has closed.
                var currentInstallation = ChromeInstallationFinder.Find(selectedInstallation.ExecutablePath);
                var currentReport = AnalysisService.Analyze(currentInstallation);
                if (!currentReport.Success || currentReport.Target is null)
                    throw new InvalidOperationException(T("UnsupportedChrome"));
                ChromeProfileRepair.RepairBeforeLaunch(currentInstallation, chromeArguments);
                ChromeDebugLauncher.Launch(
                    currentInstallation,
                    currentReport.Target,
                    chromeArguments,
                    TimeSpan.FromSeconds(20));
            });
            launched = true;
        }
        catch (Exception exception)
        {
            DetailsTextBox.Text = exception + Environment.NewLine + Environment.NewLine + DetailsTextBox.Text;
            ShowMessage(
                InfoBarSeverity.Error,
                T("CannotOpenChrome"),
                FriendlyError(exception));
        }
        finally
        {
            SetBusy(false);
            UpdateProcessState();
        }

        if (launched)
        {
            Application.Current.Exit();
        }
    }

    private void LoadSettings()
    {
        _initializingSettings = true;
        try
        {
            RestartUnpatchedCheckBox.IsChecked = LauncherSettings.RestartUnpatchedEnabled;
        }
        catch (Exception)
        {
            RestartUnpatchedCheckBox.IsChecked = false;
        }
        finally
        {
            _initializingSettings = false;
        }
    }

    private void RestartUnpatchedCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializingSettings)
        {
            return;
        }

        var isChecked = RestartUnpatchedCheckBox.IsChecked == true;
        try
        {
            LauncherSettings.RestartUnpatchedEnabled = isChecked;
        }
        catch (Exception error)
        {
            _initializingSettings = true;
            RestartUnpatchedCheckBox.IsChecked = LauncherSettings.RestartUnpatchedEnabled;
            _initializingSettings = false;
            ShowMessage(InfoBarSeverity.Error, T("SettingsSaveFailed"), error.Message);
        }

        UpdateProcessState();
    }

    private async void CreateShortcutButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var executable = Environment.ProcessPath
                ?? throw new InvalidOperationException("The launcher path is unavailable.");
            var selection = ChromeProfileSelection.Parse(_chromeArguments);
            var path = await Task.Run(() => DesktopShortcutService.CreateForLauncher(executable, selection));
            ShowMessage(InfoBarSeverity.Success, T("ShortcutCreated"), path);
        }
        catch (Exception exception)
        {
            ShowMessage(InfoBarSeverity.Error, T("ShortcutError"), exception.Message);
        }
    }

    private void OpenChromeButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var chrome = _installation?.ExecutablePath ?? ChromeInstallationFinder.Find().ExecutablePath;
            var startInfo = new ProcessStartInfo(chrome) { UseShellExecute = true };
            foreach (var argument in _chromeArguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
            Process.Start(startInfo);
            Application.Current.Exit();
        }
        catch (Exception exception)
        {
            ShowMessage(InfoBarSeverity.Error, T("CannotOpenChrome"), exception.Message);
        }
    }

    private void SetUpdateStatus(string key, params object[] arguments)
    {
        _updateStatus = (key, arguments);
        UpdateStatusText.Text = T(key, arguments);
    }

    private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_checkingUpdate || _installingUpdate)
        {
            return;
        }

        _checkingUpdate = true;
        CheckUpdateButton.IsEnabled = false;
        SetUpdateStatus("CheckingUpdates");
        try
        {
            var version = typeof(App).Assembly.GetName().Version
                ?? throw new InvalidOperationException("The launcher version is unavailable.");
            _availableUpdate = await ReleaseUpdateService.CheckAsync(version);
            InstallUpdateButton.Visibility = _availableUpdate is null ? Visibility.Collapsed : Visibility.Visible;
            if (_availableUpdate is null)
                SetUpdateStatus("UpToDate");
            else
                SetUpdateStatus("UpdateAvailable", _availableUpdate.Version);
        }
        catch (Exception exception)
        {
            SetUpdateStatus("UpdateCheckFailed", exception.Message);
        }
        finally
        {
            _checkingUpdate = false;
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private async void InstallUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is null || _installingUpdate)
        {
            return;
        }

        _installingUpdate = true;
        UpdateProfileControls();
        InstallUpdateButton.IsEnabled = false;
        CheckUpdateButton.IsEnabled = false;
        RestartUnpatchedCheckBox.IsEnabled = false;
        LaunchButton.IsEnabled = false;
        SetUpdateStatus("InstallingUpdate", _availableUpdate.Version);
        try
        {
            var executable = await ReleaseUpdateService.InstallAsync(_availableUpdate);
            await Task.Run(() =>
            {
                DesktopShortcutService.CreateForLauncher(executable);
                if (Environment.ProcessPath is { } previous)
                    DesktopShortcutService.RetargetProfiles(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), previous, executable);
            });
            Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true });
            Application.Current.Exit();
        }
        catch (Exception exception)
        {
            SetUpdateStatus("UpdateInstallFailed", exception.Message);
        }
        finally
        {
            _installingUpdate = false;
            UpdateProfileControls();
            InstallUpdateButton.IsEnabled = true;
            CheckUpdateButton.IsEnabled = true;
            UpdateProcessState();
        }
    }

    private void UpdateProcessState()
    {
        using var processes = _installation is null ? null : ChromeProcessScope.Capture(_installation.ExecutablePath);
        var count = processes?.Count ?? 0;
        var running = count > 0;
        ProcessStatusText.Text = running
            ? T("ChromeRunning", count)
            : T("ChromeClosed");
        ProcessStatusDot.Background = Brush(running ? Colors.Gold : Colors.LimeGreen);

        var canLaunchRunning = running && (RestartUnpatchedCheckBox.IsChecked == true);
        var isSafeAnalysis = _analysis?.Success == true && _analysis.Target is not null;
        LaunchButton.IsEnabled = !_busy && !_installingUpdate && (!running || canLaunchRunning) && isSafeAnalysis;
        RestartUnpatchedCheckBox.IsEnabled = !_busy && !_installingUpdate;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        UpdateProfileControls();
        BusyRing.IsActive = busy;
        if (busy)
        {
            LaunchButton.IsEnabled = false;
        }
        RestartUnpatchedCheckBox.IsEnabled = !_busy && !_installingUpdate;
        InstallUpdateButton.IsEnabled = !_busy && !_installingUpdate;
    }

    private void ShowMessage(InfoBarSeverity severity, string title, string message)
    {
        ResultInfoBar.Severity = severity;
        ResultInfoBar.Title = title;
        ResultInfoBar.Message = message;
        ResultInfoBar.IsOpen = true;
    }

    private string FriendlyError(Exception exception)
    {
        if (exception.Message.Contains("Chrome is already running", StringComparison.OrdinalIgnoreCase))
        {
            return T("CloseChrome");
        }

        return exception.Message;
    }

    private void SelectCurrentLanguage()
    {
        foreach (var item in LanguageComboBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, LocalizationService.CurrentLanguage, StringComparison.OrdinalIgnoreCase))
            {
                LanguageComboBox.SelectedItem = item;
                return;
            }
        }
    }

    private void ApplyLanguage()
    {
        LanguageLabelText.Text = T("LanguageLabel");
        HeroTitleText.Text = T("HeroTitle");
        HeroSubtitleText.Text = T("HeroSubtitle");
        BrowserStatusHeaderText.Text = T("BrowserStatus");
        LaunchOptionsHeaderText.Text = T("LaunchOptions");
        OpenExtensionsCheckBox.Content = T("OpenExtensions");
        RestartUnpatchedCheckBox.Content = T("RestartUnpatched");
        LaunchButtonText.Text = T("LaunchButton");
        RefreshButtonText.Text = T("Refresh");
        CreateShortcutButtonText.Text = T("CreateShortcut");
        OpenChromeButtonText.Text = T("OpenChromeNormally");
        CheckUpdateButtonText.Text = T("CheckUpdates");
        InstallUpdateButtonText.Text = T("InstallUpdate");
        if (_updateStatus is { } status)
            UpdateStatusText.Text = T(status.Key, status.Arguments);
        HintText.Text = T("Hint");
        TechnicalDetailsExpander.Header = T("TechnicalDetails");
        ApplyProfileLanguage();

        if (_busy)
        {
            AnalysisStatusText.Text = T("AnalyzingSemantic");
        }
        else if (_analysisFailed)
        {
            AnalysisStatusText.Text = T("CannotAnalyze");
        }
        else if (_analysis is null)
        {
            AnalysisStatusText.Text = T("CheckingChrome");
        }
        else
        {
            AnalysisStatusText.Text = _analysis.Success ? ReadyStatus(_analysis) : T("NoSafeTarget");
        }

        if (_analysis is null)
        {
            ChromeVersionText.Text = T("VersionPlaceholder");
            if (!_analysisFailed)
            {
                ChromePathText.Text = T("FindingChrome");
                DetailsTextBox.Text = T("NoAnalysis");
            }
        }
        else
        {
            ChromeVersionText.Text = T("Version", _analysis.Version);
        }

        UpdateProcessState();
    }

    private static string T(string key, params object[] arguments) => LocalizationService.Text(key, arguments);

    private static SolidColorBrush Brush(Windows.UI.Color color) => new(color);

    private static string ReadyStatus(AnalysisReport report) => report.CacheHit
        ? T("ReadyCached", report.AnalysisMilliseconds)
        : report.Target?.RuleId == AutomaticGateLocator.Rule ? T("ReadyAutomatic", report.AnalysisMilliseconds) : T("Ready");

    private static string FormatReport(AnalysisReport report)
    {
        var builder = new StringBuilder();
        builder.AppendLine(report.Success ? "ANALYSIS: SAFE TARGET FOUND" : "ANALYSIS: NO SAFE TARGET");
        builder.AppendLine($"Chrome:  {report.ChromePath}");
        builder.AppendLine($"DLL:     {report.DllPath}");
        builder.AppendLine($"Version: {report.Version}");
        builder.AppendLine($"SHA-256: {report.Sha256}");
        builder.AppendLine($"Source:  {(report.CacheHit ? "verified local cache" : "local analysis")} ({report.AnalysisMilliseconds} ms)");
        builder.AppendLine($"Matches: pattern={report.PatternMatchCount}, semantic={report.SemanticMatchCount}");
        if (report.Target is { } target)
        {
            builder.AppendLine($"Rule:    {target.RuleId}");
            builder.AppendLine($"Edits:   {target.AdditionalEdits.Count + 1} verified RAM bytes");
            foreach (var evidence in target.Evidence)
            {
                builder.AppendLine($"  ✓ {evidence}");
            }
        }

        foreach (var diagnostic in report.Diagnostics)
        {
            builder.AppendLine($"  - {diagnostic}");
        }

        return builder.ToString().TrimEnd();
    }
}
