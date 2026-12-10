
using System.Diagnostics;
using System.Text;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Mv2Enabler;

namespace Mv2Enabler_Gui;

public sealed partial class MainPage : Page
{
    private readonly DispatcherTimer _processTimer = new()
    {
        Interval = TimeSpan.FromSeconds(2)
    };

    private readonly List<BrowserEntry> _browserEntries = [];
    private readonly List<BrowserCard> _browserCards = [];

    private ReleaseUpdate? _availableUpdate;

    private bool _busy;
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
        UpdateStatusText.Text = _availableUpdate is not null
            ? T("UpdateAvailable", _availableUpdate.Version)
            : App.StartupUpdate.Error is { } error
                ? T("UpdateCheckFailed", error)
                : string.Empty;

        if (App.AutoLaunchRequested)
        {
            OpenExtensionsCheckBox.IsChecked = false;
        }

        await AnalyzeAsync();

        if (App.StartupUpdate.Update is { })
        {
            ShowMessage(
                InfoBarSeverity.Informational,
                T("UpdateAvailable", App.StartupUpdate.Update.Version),
                T("ReviewUpdateBeforeLaunch"));
            return;
        }

        if (App.AutoLaunchRequested)
        {
            var selected = FindAutoLaunchEntry();
            if (selected?.Report is { Success: true, Target: not null })
            {
                await LaunchAsync(selected);
            }
            else
            {
                ShowMessage(
                    InfoBarSeverity.Warning,
                    T("AutoLaunchUnavailable"),
                    T("UnsupportedChrome"));
            }
        }
    }

    private void MainPage_Unloaded(object sender, RoutedEventArgs e)
    {
        _processTimer.Stop();
    }

    private async void RefreshButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await AnalyzeAsync();
    }

    private void LanguageComboBox_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (LanguageComboBox.SelectedItem is not ComboBoxItem
            {
                Tag: string language
            })
        {
            return;
        }

        LocalizationService.SetLanguage(language);
        ResultInfoBar.IsOpen = false;

        ApplyLanguage();
        RenderBrowserCards();
        UpdateProcessState();
    }

    private async Task AnalyzeAsync()
    {
        SetBusy(true);

        ResultInfoBar.IsOpen = false;

        AnalysisStatusText.Text = T("AnalyzingSemantic");
        AnalysisStatusDot.Background = Brush(Colors.Gray);

        try
        {
            var results = await Task.Run(() =>
            {
                IReadOnlyList<ChromeInstallation> installations;

                if (!string.IsNullOrWhiteSpace(App.BrowserExecutablePath))
                {
                    installations =
                    [
                        ChromeInstallationFinder.FindByExecutablePath(
                            App.BrowserExecutablePath)
                    ];
                }
                else
                {
                    installations = ChromeInstallationFinder.FindAll();
                }

                var entries = new List<BrowserEntry>();

                foreach (var installation in installations)
                {
                    try
                    {
                        var report = AnalysisService.Analyze(installation);

                        entries.Add(new BrowserEntry(
                            installation,
                            report,
                            null));
                    }
                    catch (Exception error)
                    {
                        // One broken installation must not hide other browsers.
                        entries.Add(new BrowserEntry(
                            installation,
                            null,
                            error));
                    }
                }

                return entries;
            });

            _browserEntries.Clear();
            _browserEntries.AddRange(results);

            RenderBrowserCards();
            UpdateDiscoverySummary();

            DetailsTextBox.Text = string.Join(
                Environment.NewLine + Environment.NewLine,
                _browserEntries.Select(entry =>
                    entry.Report is not null
                        ? FormatReport(entry.Report)
                        : $"{entry.Installation.BrowserName}" +
                          $"{Environment.NewLine}{entry.Error}"));

            var compatibleCount = _browserEntries.Count(entry =>
                entry.Report is { Success: true, Target: not null });

            if (_browserEntries.Count == 0)
            {
                ShowMessage(
                    InfoBarSeverity.Warning,
                    T("NoBrowsersFound"),
                    T("NoBrowsersFoundHint"));
            }
            else if (compatibleCount == 0)
            {
                ShowMessage(
                    InfoBarSeverity.Error,
                    T("CannotOpenChrome"),
                    T("UnsupportedChrome"));
            }
        }
        catch (Exception exception)
        {
            _browserEntries.Clear();

            RenderBrowserCards();

            AnalysisStatusText.Text = T("CannotAnalyze");
            AnalysisStatusDot.Background = Brush(Colors.OrangeRed);

            ChromeVersionText.Text = T("VersionPlaceholder");
            ChromePathText.Text = string.Empty;

            DetailsTextBox.Text = exception.ToString();

            ShowMessage(
                InfoBarSeverity.Error,
                T("AnalysisError"),
                exception.Message);
        }
        finally
        {
            SetBusy(false);
            UpdateProcessState();
        }
    }

    private void UpdateDiscoverySummary()
    {
        var total = _browserEntries.Count;

        var compatible = _browserEntries.Count(entry =>
            entry.Report is { Success: true, Target: not null });

        if (total == 0)
        {
            AnalysisStatusText.Text = T("NoBrowsersFound");
            AnalysisStatusDot.Background = Brush(Colors.OrangeRed);
        }
        else
        {
            AnalysisStatusText.Text = T("BrowserDiscoveryComplete");

            AnalysisStatusDot.Background =
                compatible == total
                    ? Brush(Colors.LimeGreen)
                    : Brush(Colors.Orange);

        }

        ChromeVersionText.Text =
            T("CompatibleBrowserCount", compatible, total);

        ChromePathText.Text = T("BrowserLocationsInCards");
    }

    private void RenderBrowserCards()
    {
        _browserCards.Clear();
        BrowserCardsPanel.Children.Clear();

        NoBrowsersText.Visibility =
            _browserEntries.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        foreach (var entry in _browserEntries)
        {
            var card = CreateBrowserCard(entry);

            _browserCards.Add(card);
            BrowserCardsPanel.Children.Add(card.Container);
        }
    }

    private BrowserCard CreateBrowserCard(BrowserEntry entry)
    {
        var installation = entry.Installation;

        var container = new Border
        {
            Padding = new Thickness(18),
            Background = GetCardBackground(),
            CornerRadius = new CornerRadius(12)
        };

        var content = new StackPanel
        {
            Spacing = 12
        };

        container.Child = content;

        var header = new Grid
        {
            ColumnSpacing = 14
        };

        header.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        header.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });

        header.ColumnDefinitions.Add(
            new ColumnDefinition
            {
                Width = GridLength.Auto
            });

        var icon = new FontIcon
        {
            Glyph = "\uE774",
            FontSize = 28,
            VerticalAlignment = VerticalAlignment.Center
        };

        Grid.SetColumn(icon, 0);
        header.Children.Add(icon);

        var information = new StackPanel
        {
            Spacing = 3
        };

        information.Children.Add(new TextBlock
        {
            Text = installation.BrowserName,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold
        });

        information.Children.Add(new TextBlock
        {
            Text = T("Version", installation.Version),
            Foreground = SecondaryBrush()
        });

        Grid.SetColumn(information, 1);
        header.Children.Add(information);

        var compatible =
            entry.Report is { Success: true, Target: not null };

        var statusDot = new Border
        {
            Width = 11,
            Height = 11,
            CornerRadius = new CornerRadius(6),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brush(
                compatible ? Colors.LimeGreen : Colors.OrangeRed)
        };

        Grid.SetColumn(statusDot, 2);
        header.Children.Add(statusDot);

        content.Children.Add(header);

        var pathText = new TextBlock
        {
            Text = installation.ExecutablePath,
            Foreground = SecondaryBrush(),
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap
        };

        content.Children.Add(pathText);

        var statusText = new TextBlock
        {
            Text = entry.Report is { Success: true, Target: not null }
                ? ReadyStatus(entry.Report)
                : entry.Error is not null
                    ? T("BrowserAnalysisError")
                    : T("BrowserUnsupported"),
            TextWrapping = TextWrapping.Wrap
        };

        content.Children.Add(statusText);

        var processRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 9
        };

        var processDot = new Border
        {
            Width = 9,
            Height = 9,
            CornerRadius = new CornerRadius(5),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brush(Colors.LimeGreen)
        };

        var processText = new TextBlock
        {
            Text = T("BrowserProcessClosed"),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = SecondaryBrush()
        };

        processRow.Children.Add(processDot);
        processRow.Children.Add(processText);

        content.Children.Add(processRow);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        var launchButton = new Button
        {
            Content = T("BrowserLaunchWithMv2"),
            IsEnabled = compatible,
            Style = Application.Current.Resources.TryGetValue(
                "AccentButtonStyle",
                out var accentStyle) && accentStyle is Style style
                    ? style
                    : null
        };

        var shortcutButton = new Button
        {
            Content = T("BrowserCreateShortcut")
        };

        var normalButton = new Button
        {
            Content = T("BrowserOpenNormally")
        };

        buttons.Children.Add(launchButton);
        buttons.Children.Add(shortcutButton);
        buttons.Children.Add(normalButton);

        content.Children.Add(buttons);

        var details = new Expander
        {
            Header = T("TechnicalDetails"),
            IsExpanded = false,
            Content = new TextBox
            {
                Text = entry.Report is not null
                    ? FormatReport(entry.Report)
                    : entry.Error?.ToString() ?? string.Empty,
                AcceptsReturn = true,
                IsReadOnly = true,
                IsTabStop = false,
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily(
                    "Cascadia Mono"),
                FontSize = 11,
                MinHeight = 90,
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0)
            }
        };

        content.Children.Add(details);

        var card = new BrowserCard
        {
            Entry = entry,
            Container = container,
            AnalysisDot = statusDot,
            ProcessDot = processDot,
            ProcessText = processText,
            StatusText = statusText,
            LaunchButton = launchButton,
            ShortcutButton = shortcutButton,
            NormalButton = normalButton
        };

        launchButton.Click += async (_, _) =>
            await LaunchAsync(entry);

        shortcutButton.Click += async (_, _) =>
            await CreateShortcutAsync(entry);

        normalButton.Click += (_, _) =>
            OpenNormally(entry.Installation);

        return card;
    }

    private Brush GetCardBackground()
    {
        if (Application.Current.Resources.TryGetValue(
            "CardBackgroundBrush",
            out var value) &&
            value is Brush brush)
        {
            return brush;
        }

        return new SolidColorBrush(Colors.Transparent);
    }

    private Brush SecondaryBrush()
    {
        if (Resources.TryGetValue(
            "TextFillColorSecondaryBrush",
            out var value) &&
            value is Brush brush)
        {
            return brush;
        }

        return new SolidColorBrush(Colors.Gray);
    }

    private BrowserEntry? FindAutoLaunchEntry()
    {
        if (!string.IsNullOrWhiteSpace(App.BrowserExecutablePath))
        {
            return _browserEntries.FirstOrDefault(entry =>
                string.Equals(
                    Path.GetFullPath(entry.Installation.ExecutablePath),
                    Path.GetFullPath(App.BrowserExecutablePath),
                    StringComparison.OrdinalIgnoreCase));
        }

        // Preserve the behavior of the original generic Chrome shortcut.
        return _browserEntries.FirstOrDefault(entry =>
            entry.Installation.BrowserId == "chrome");
    }

    private async Task LaunchAsync(BrowserEntry entry)
    {
        var selectedInstallation = entry.Installation;
        var currentEntry = _browserEntries.FirstOrDefault(item =>
            string.Equals(
                item.Installation.ExecutablePath,
                selectedInstallation.ExecutablePath,
                StringComparison.OrdinalIgnoreCase));

        if (currentEntry?.Report is not
            {
                Success: true,
                Target: not null
            })
        {
            await AnalyzeAsync();

            currentEntry = _browserEntries.FirstOrDefault(item =>
                string.Equals(
                    item.Installation.ExecutablePath,
                    selectedInstallation.ExecutablePath,
                    StringComparison.OrdinalIgnoreCase));

            if (currentEntry?.Report is not
                {
                    Success: true,
                    Target: not null
                })
            {
                return;
            }
        }

        selectedInstallation = currentEntry!.Installation;
        var verifiedTarget = currentEntry.Report!.Target!;
        IReadOnlyList<string> chromeArguments = OpenExtensionsCheckBox.IsChecked == true
            ? [.. App.ChromeArguments, selectedInstallation.Provider.ExtensionsPageUrl]
            : App.ChromeArguments;
        SetBusy(true);
        ResultInfoBar.IsOpen = false;
        var launched = false;
        try
        {
            await Task.Run(() => BrowserInstanceHelper.KillBackgroundTailsIfNoWindow(selectedInstallation));

            var handlingInspect = true;
            try
            {
                var inspection = await Task.Run(() => RunningChromeSession.Inspect(
                    selectedInstallation, chromeArguments));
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
                        XamlRoot = this.XamlRoot,
                        Title = T("CloseSessionDialogTitle"),
                        Content = T("CloseSessionDialogContent"),
                        PrimaryButtonText = T("CloseSessionConfirm"),
                        CloseButtonText = T("Cancel"),
                        DefaultButton = ContentDialogButton.Close
                    };
                    AutomationProperties.SetAutomationId(
                        initialDialog, "CloseSessionDialog");
                    var initialResult = await initialDialog.ShowAsync();
                    if (initialResult != ContentDialogResult.Primary)
                        return;

                    BusyRing.IsActive = true;
                    var closed = await Task.Run(() => RunningChromeSession.CloseUnpatchedSession(
                        selectedInstallation, chromeArguments, forceClose: false, TimeSpan.FromSeconds(8), inspection));
                    if (!closed)
                    {
                        var stillRunning = await Task.Run(() => RunningChromeSession.Inspect(
                            selectedInstallation, chromeArguments));
                        if (!stillRunning.CanRestart ||
                            stillRunning.ProcessId != inspection.ProcessId ||
                            stillRunning.StartTimeUtcTicks != inspection.StartTimeUtcTicks)
                        {
                            ShowMessage(
                                InfoBarSeverity.Error,
                                T("CannotOpenChrome"),
                                T("CannotRestartRunningChrome"));
                            return;
                        }

                        BusyRing.IsActive = false;
                        var forceDialog = new ContentDialog
                        {
                            Name = "ForceCloseDialog",
                            XamlRoot = this.XamlRoot,
                            Title = T("ForceCloseDialogTitle"),
                            Content = T("ForceCloseDialogContent"),
                            PrimaryButtonText = T("ForceCloseConfirm"),
                            CloseButtonText = T("Cancel"),
                            DefaultButton = ContentDialogButton.Close
                        };
                        AutomationProperties.SetAutomationId(
                            forceDialog, "ForceCloseDialog");
                        var forceResult = await forceDialog.ShowAsync();
                        if (forceResult != ContentDialogResult.Primary)
                            return;

                        BusyRing.IsActive = true;
                        var forceClosed = await Task.Run(() => RunningChromeSession.CloseUnpatchedSession(
                            selectedInstallation, chromeArguments, forceClose: true, TimeSpan.FromSeconds(8), inspection));
                        if (!forceClosed)
                        {
                            ShowMessage(
                                InfoBarSeverity.Error,
                                T("CannotOpenChrome"),
                                T("CannotRestartRunningChrome"));
                            return;
                        }
                    }
                }

                handlingInspect = false;
            }
            catch (InvalidOperationException ex) when (
                handlingInspect &&
                (ex.Message.Contains("detected Unknown", StringComparison.OrdinalIgnoreCase) ||
                 ex.Message.Contains("actual=unreadable", StringComparison.OrdinalIgnoreCase)))
            {
                await Task.Run(() => BrowserInstanceHelper.ForceKillAllBrowserProcesses(selectedInstallation));
            }

            await Task.Run(() =>
        {
            BrowserInstanceHelper.KillBackgroundTailsIfNoWindow(selectedInstallation);
            ChromeDebugLauncher.EnsureChromeIsNotRunning(selectedInstallation);
            ChromeProfileRepair.RepairBeforeLaunch(selectedInstallation, chromeArguments);
            var launchResult = ChromeDebugLauncher.Launch(
                selectedInstallation,
                verifiedTarget,
                chromeArguments,
                TimeSpan.FromSeconds(20));
            BrowserInstanceHelper.WatchAndPatchAllBrowserProcesses(
                selectedInstallation,
                verifiedTarget,
                launchResult.ModulePath,
                TimeSpan.FromSeconds(3.5));
        });
            launched = true;
        }
        catch (Exception exception)
        {
            DetailsTextBox.Text =
                exception + Environment.NewLine +
                Environment.NewLine +
                DetailsTextBox.Text;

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
            Application.Current.Exit();
    }

    private async Task CreateShortcutAsync(BrowserEntry entry)
    {
        try
        {
            var executable = Environment.ProcessPath
                ?? throw new InvalidOperationException(
                    "The launcher path is unavailable.");

            var path = await Task.Run(() =>
                DesktopShortcutService.CreateForBrowserLauncher(
                    executable,
                    entry.Installation));

            ShowMessage(
                InfoBarSeverity.Success,
                T("ShortcutCreated"),
                path);
        }
        catch (Exception exception)
        {
            ShowMessage(
                InfoBarSeverity.Error,
                T("ShortcutError"),
                exception.Message);
        }
    }

    private void OpenNormally(ChromeInstallation installation)
    {
        try
        {
            var startInfo = new ProcessStartInfo(
                installation.ExecutablePath)
            {
                UseShellExecute = true
            };

            foreach (var argument in App.ChromeArguments)
                startInfo.ArgumentList.Add(argument);

            Process.Start(startInfo);

            Application.Current.Exit();
        }
        catch (Exception exception)
        {
            ShowMessage(
                InfoBarSeverity.Error,
                T("CannotOpenChrome"),
                exception.Message);
        }
    }

    private void LoadSettings()
    {
        _initializingSettings = true;

        try
        {
            RestartUnpatchedCheckBox.IsChecked =
                LauncherSettings.RestartUnpatchedEnabled;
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

    private void RestartUnpatchedCheckBox_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (_initializingSettings)
            return;

        var isChecked = RestartUnpatchedCheckBox.IsChecked == true;

        try
        {
            LauncherSettings.RestartUnpatchedEnabled = isChecked;
        }
        catch (Exception error)
        {
            _initializingSettings = true;

            RestartUnpatchedCheckBox.IsChecked =
                LauncherSettings.RestartUnpatchedEnabled;

            _initializingSettings = false;

            ShowMessage(
                InfoBarSeverity.Error,
                T("SettingsSaveFailed"),
                error.Message);
        }

        UpdateProcessState();
    }

    private async void CheckUpdateButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        await CheckUpdateAsync(showCurrentStatus: true);
    }

    private async Task CheckUpdateAsync(bool showCurrentStatus)
    {
        if (_checkingUpdate || _installingUpdate)
            return;

        _checkingUpdate = true;
        CheckUpdateButton.IsEnabled = false;

        UpdateStatusText.Text = T("CheckingUpdates");

        try
        {
            var version = typeof(App).Assembly.GetName().Version
                ?? throw new InvalidOperationException(
                    "The launcher version is unavailable.");

            _availableUpdate =
                await ReleaseUpdateService.CheckAsync(version);

            InstallUpdateButton.Visibility =
                _availableUpdate is null
                    ? Visibility.Collapsed
                    : Visibility.Visible;

            UpdateStatusText.Text =
                _availableUpdate is null
                    ? (showCurrentStatus ? T("UpToDate") : string.Empty)
                    : T("UpdateAvailable", _availableUpdate.Version);
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text =
                showCurrentStatus
                    ? T("UpdateCheckFailed", exception.Message)
                    : string.Empty;
        }
        finally
        {
            _checkingUpdate = false;
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private async void InstallUpdateButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_availableUpdate is null || _installingUpdate)
            return;

        _installingUpdate = true;

        InstallUpdateButton.IsEnabled = false;
        CheckUpdateButton.IsEnabled = false;
        RestartUnpatchedCheckBox.IsEnabled = false;

        UpdateStatusText.Text =
            T("InstallingUpdate", _availableUpdate.Version);

        try
        {
            var executable =
                await ReleaseUpdateService.InstallAsync(_availableUpdate);

            // Recreate shortcuts for every currently detected installation,
            // so they point to the updated launcher executable.
            var installations =
                await Task.Run(() => ChromeInstallationFinder.FindAll());

            await Task.Run(() =>
            {
                foreach (var installation in installations)
                {
                    DesktopShortcutService.CreateForBrowserLauncher(
                        executable,
                        installation);
                }
            });

            Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = true
            });

            Application.Current.Exit();
        }
        catch (Exception exception)
        {
            UpdateStatusText.Text =
                T("UpdateInstallFailed", exception.Message);
        }
        finally
        {
            _installingUpdate = false;
            InstallUpdateButton.IsEnabled = true;
            CheckUpdateButton.IsEnabled = true;

            UpdateProcessState();
        }
    }

    private void UpdateProcessState()
    {
        var totalProcesses = 0;

        foreach (var card in _browserCards)
        {
            var count = 0;
            var unidentified = 0;
            var inspectionFailed = false;

            try
            {
                using var scope = ChromeProcessScope.Capture(
                    card.Entry.Installation.ExecutablePath);

                count = scope.Count;
                unidentified = scope.UnidentifiedCount;
            }
            catch (Exception)
            {
                inspectionFailed = true;
            }

            totalProcesses += count;

            if (inspectionFailed || unidentified > 0)
            {
                card.ProcessDot.Background = Brush(Colors.Orange);
                card.ProcessText.Text = T("BrowserProcessUnknown");
            }
            else if (count > 0)
            {
                card.ProcessDot.Background = Brush(Colors.Gold);
                card.ProcessText.Text = T("BrowserProcessRunning", count);
            }
            else
            {
                card.ProcessDot.Background = Brush(Colors.LimeGreen);
                card.ProcessText.Text = T("BrowserProcessClosed");
            }

            var isSafe = card.Entry.Report is
            {
                Success: true,
                Target: not null
            };

            //var canLaunch = !inspectionFailed && unidentified == 0 && (count == 0 || RestartUnpatchedCheckBox.IsChecked == true);

            card.LaunchButton.IsEnabled =
                !_busy &&
                !_installingUpdate &&
                isSafe;// && canLaunch;

            card.ShortcutButton.IsEnabled =
                !_busy && !_installingUpdate;

            card.NormalButton.IsEnabled =
                !_busy && !_installingUpdate;
        }

        ProcessStatusText.Text =
            totalProcesses == 0
                ? T("NoBrowserProcessesRunning")
                : T("TotalRunningProcesses", totalProcesses);

        ProcessStatusDot.Background =
            totalProcesses == 0
                ? Brush(Colors.LimeGreen)
                : Brush(Colors.Gold);

        RestartUnpatchedCheckBox.IsEnabled =
            !_busy && !_installingUpdate;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        BusyRing.IsActive = busy;
        RefreshButton.IsEnabled = !busy;
        CheckUpdateButton.IsEnabled = !busy && !_checkingUpdate;
        InstallUpdateButton.IsEnabled = !busy && !_installingUpdate;

        RestartUnpatchedCheckBox.IsEnabled =
            !busy && !_installingUpdate;

        UpdateProcessState();
    }

    private void ShowMessage(
        InfoBarSeverity severity,
        string title,
        string message)
    {
        ResultInfoBar.Severity = severity;
        ResultInfoBar.Title = title;
        ResultInfoBar.Message = message;
        ResultInfoBar.IsOpen = true;
    }

    private string FriendlyError(Exception exception)
    {
        if (exception.Message.Contains(
            "already running",
            StringComparison.OrdinalIgnoreCase))
        {
            return T("CloseChrome");
        }

        return exception.Message;
    }

    private void SelectCurrentLanguage()
    {
        foreach (var item in LanguageComboBox.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(
                item.Tag as string,
                LocalizationService.CurrentLanguage,
                StringComparison.OrdinalIgnoreCase))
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

        BrowserCardsHeaderText.Text = T("DetectedBrowsers");
        NoBrowsersText.Text = T("NoBrowsersFoundHint");

        OpenExtensionsCheckBox.Content = T("OpenExtensions");
        RestartUnpatchedCheckBox.Content = T("RestartUnpatched");

        RefreshButtonText.Text = T("Refresh");
        HintText.Text = T("MultiBrowserHint");

        CheckUpdateButtonText.Text = T("CheckUpdates");
        InstallUpdateButtonText.Text = T("InstallUpdate");

        TechnicalDetailsExpander.Header = T("TechnicalDetails");

        if (_browserEntries.Count == 0)
        {
            AnalysisStatusText.Text = T("NoBrowsersFound");
            ChromeVersionText.Text = T("VersionPlaceholder");
            ChromePathText.Text = string.Empty;
        }
        else
        {
            UpdateDiscoverySummary();
        }

        UpdateProcessState();
    }

    private static string T(string key, params object[] arguments)
        => LocalizationService.Text(key, arguments);

    private static SolidColorBrush Brush(Windows.UI.Color color)
        => new(color);

    private static string ReadyStatus(AnalysisReport report)
    {
        if (report.CacheHit)
            return T("ReadyCached", report.AnalysisMilliseconds);

        return report.Target?.RuleId == AutomaticGateLocator.Rule
            ? T("ReadyAutomatic", report.AnalysisMilliseconds)
            : T("Ready");
    }

    private static string FormatReport(AnalysisReport report)
    {
        var builder = new StringBuilder();

        builder.AppendLine(
            report.Success
                ? "ANALYSIS: SAFE TARGET FOUND"
                : "ANALYSIS: NO SAFE TARGET");

        builder.AppendLine($"Browser: {report.ChromePath}");
        builder.AppendLine($"DLL: {report.DllPath}");
        builder.AppendLine($"Version: {report.Version}");
        builder.AppendLine($"SHA-256: {report.Sha256}");

        builder.AppendLine(
            $"Source: {(report.CacheHit ? "verified local cache" : "local analysis")} " +
            $"({report.AnalysisMilliseconds} ms)");

        builder.AppendLine(
            $"Matches: pattern={report.PatternMatchCount}, " +
            $"semantic={report.SemanticMatchCount}");

        if (report.Target is { } target)
        {
            builder.AppendLine($"Rule: {target.RuleId}");

            builder.AppendLine(
                $"Edits: {target.AdditionalEdits.Count + 1} verified RAM bytes");

            foreach (var evidence in target.Evidence)
                builder.AppendLine($" ✓ {evidence}");
        }

        foreach (var diagnostic in report.Diagnostics)
            builder.AppendLine($" - {diagnostic}");

        return builder.ToString().TrimEnd();
    }

    private sealed record BrowserEntry(
        ChromeInstallation Installation,
        AnalysisReport? Report,
        Exception? Error);

    private sealed class BrowserCard
    {
        internal required BrowserEntry Entry { get; init; }

        internal required Border Container { get; init; }

        internal required Border AnalysisDot { get; init; }

        internal required Border ProcessDot { get; init; }

        internal required TextBlock ProcessText { get; init; }

        internal required TextBlock StatusText { get; init; }

        internal required Button LaunchButton { get; init; }

        internal required Button ShortcutButton { get; init; }

        internal required Button NormalButton { get; init; }
    }
}
