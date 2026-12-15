using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Mv2Enabler;
using Windows.ApplicationModel.DataTransfer;

namespace Mv2Enabler_Gui;

public sealed partial class MainPage
{
    private IReadOnlyList<string> _chromeArguments = App.ChromeArguments;
    private ProfileScan? _profiles;
    private bool _loadingProfiles;
    private bool _updatingPicker;
    private ChromeSessionState _profileSession = ChromeSessionState.Unknown;

    private string? SelectedProfile => ChromeProfileSelection.ReadSwitch(_chromeArguments, "profile-directory");

    private async void ProfileExpander_Expanding(Expander sender, ExpanderExpandingEventArgs args) =>
        await ScanProfilesAsync();

    private async void ScanProfilesButton_Click(object sender, RoutedEventArgs args) =>
        await ScanProfilesAsync();

    private async Task ScanProfilesAsync()
    {
        if (_loadingProfiles) return;
        _loadingProfiles = true;
        RenderProfiles();
        try
        {
            var arguments = _chromeArguments;
            var selection = ChromeProfileSelection.Parse(arguments);
            var installation = _installation;
            (_profiles, _profileSession) = await Task.Run(() =>
            {
                var scan = ProfileDiagnostics.Read(selection with { DirectoryName = null });
                var session = installation is null ? ChromeSessionState.Unknown :
                    ProfileDiagnostics.InspectSession(installation, arguments);
                return (scan, session);
            });
        }
        catch (ArgumentException)
        {
            _profiles = new([], true);
            _profileSession = ChromeSessionState.Unknown;
        }
        finally
        {
            _loadingProfiles = false;
            ApplyProfileLanguage();
        }
    }

    private void ApplyProfileLanguage()
    {
        ProfileHeader.Text = T("ProfilesHeader");
        ScanProfilesButton.Content = T("ScanProfiles");
        CopyReportButton.Content = T("CopyReport");
        AutomationProperties.SetName(ProfilePicker, T("ProfilesHeader"));
        _updatingPicker = true;
        try
        {
            ProfilePicker.Items.Clear();
            ProfilePicker.Items.Add(new ComboBoxItem { Content = T("ProfileAutomatic") });
            var selected = SelectedProfile;
            var names = _profiles?.Profiles.Select(p => p.DirectoryName).ToList() ?? [];
            if (selected is not null && !names.Contains(selected, StringComparer.OrdinalIgnoreCase))
                names.Add(selected);
            var index = 0;
            foreach (var name in names)
            {
                ProfilePicker.Items.Add(new ComboBoxItem { Content = name, Tag = name });
                if (name.Equals(selected, StringComparison.OrdinalIgnoreCase)) index = ProfilePicker.Items.Count - 1;
            }
            ProfilePicker.SelectedIndex = index;
        }
        finally { _updatingPicker = false; }
        RenderProfiles();
    }

    private void ProfilePicker_SelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingPicker || ProfilePicker.SelectedItem is not ComboBoxItem item) return;
        _chromeArguments = ChromeProfileSelection.Select(_chromeArguments, item.Tag as string);
        ResultInfoBar.IsOpen = false;
        RenderProfiles();
    }

    private void RenderProfiles()
    {
        var selected = SelectedProfile;
        ProfileSelectionText.Text = selected ?? T("ProfileAutomatic");
        ProfileHint.Text = T(selected is null ? "ProfileAutoHint" : "ProfileSelectedHint");
        ReportHint.Text = T("ReportHint");
        SessionSummary.Text = _loadingProfiles || _profiles is null ? "" : T("Session" + _profileSession);
        ProfileRows.Children.Clear();
        UpdateProfileControls();
        if (_loadingProfiles || _profiles is null)
        {
            ProfileSummary.Text = _loadingProfiles ? T("ProfileReading") : "";
            return;
        }

        var scan = _profiles.ForProfile(selected);
        var total = scan.Profiles.Sum(p => p.Entries.Count);
        ProfileSummary.Text = scan.Incomplete || scan.Profiles.Any(p => p.Incomplete)
            ? T("ProfileIncomplete")
            : T("ProfileCount", scan.Profiles.Count, total);
        foreach (var profile in scan.Profiles)
        {
            var header = new TextBlock
            {
                Text = profile.DirectoryName + "  ·  " +
                    (profile.Incomplete ? T("ProfileUnavailable") : T("Mv2Count", profile.Entries.Count)),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            ProfileRows.Children.Add(header);
            if (profile.Unclassified > 0)
                ProfileRows.Children.Add(new TextBlock
                {
                    Text = T("Unclassified", profile.Unclassified),
                    Margin = new Thickness(12, 0, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            foreach (var entry in profile.Entries)
            {
                ProfileRows.Children.Add(new TextBlock
                {
                    Text = $"{entry.Label}  —  {T("Mv2" + entry.Status)}",
                    Margin = new Thickness(12, 0, 0, 0),
                    TextWrapping = TextWrapping.Wrap
                });
            }
        }
    }

    private void UpdateProfileControls()
    {
        var ready = !_busy && !_installingUpdate && !_loadingProfiles;
        ProfilePicker.IsEnabled = ready;
        ScanProfilesButton.IsEnabled = ready;
        CopyReportButton.IsEnabled = ready && _profiles is not null;
        RefreshButton.IsEnabled = !_busy && !_installingUpdate;
        CreateShortcutButton.IsEnabled = !_busy && !_installingUpdate;
        OpenChromeButton.IsEnabled = !_busy && !_installingUpdate;
    }

    private void CopyReportButton_Click(object sender, RoutedEventArgs args)
    {
        if (_profiles is null) return;
        var scan = _profiles.ForProfile(SelectedProfile);
        try
        {
            var package = new DataPackage();
            package.SetText(scan.SupportReport(_analysis, typeof(App).Assembly.GetName().Version!, _profileSession));
            Clipboard.SetContent(package);
            Clipboard.Flush();
            ReportHint.Text = T("ReportCopied");
        }
        catch (Exception)
        {
            ReportHint.Text = T("ReportFailed");
        }
    }
}
