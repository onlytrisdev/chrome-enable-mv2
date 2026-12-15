using System.Text.Json;

namespace Mv2Enabler.Tests;

public sealed class ProfileWorkflowTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("mv2 profiles ");
    public void Dispose() => _root.Delete(true);

    private string Write(string profile, string file, string text)
    {
        var path = Path.Combine(_root.CreateSubdirectory(profile).FullName, file);
        File.WriteAllText(path, text);
        return path;
    }

    private ChromeProfileSelection Selection(string? name = null) => new(_root.FullName, name, true);

    [Fact]
    public void SecureEntriesWinAndReadOnlySnapshotDistinguishesEveryReason()
    {
        var secure = Write("Profile 1", "Secure Preferences", """
            {"extensions":{"settings":{
                "a":{"manifest":{"manifest_version":2,"name":"First"},"disable_reasons":[8388608]},
                "b":{"manifest":{"manifest_version":2},"disable_reasons":8388610},
                "c":{"manifest":{"manifest_version":3},"disable_reasons":[8388608]},
                "d":{"manifest":{"manifest_version":2},"state":0},
                "e":{"manifest":{"manifest_version":2},"disable_reasons":["invalid"]},
                "f":{"manifest":{"manifest_version":2},"disable_reasons":[]}
            }}}
            """);
        var preferences = Write("Profile 1", "Preferences", """
            {"extensions":{"settings":{"a":{"manifest":{"manifest_version":2},"state":1},
            "g":{"manifest":{"manifest_version":2},"disable_reasons":2}}}}
            """);
        var original = new[] { secure, preferences }.Select(File.ReadAllText).ToArray();
        var scan = ProfileDiagnostics.Read(Selection());
        var profile = Assert.Single(scan.Profiles);
        Assert.False(scan.Incomplete || profile.Incomplete);
        Assert.Equal(["First", "b", "d", "e", "f", "g"], profile.Entries.Select(e => e.Label));
        Assert.Equal([Mv2Status.ManifestOnly, Mv2Status.MultipleReasons, Mv2Status.OtherDisabled,
            Mv2Status.Unknown, Mv2Status.NoRecordedBlock, Mv2Status.OtherDisabled], profile.Entries.Select(e => e.Status));
        Assert.Equal(original, new[] { secure, preferences }.Select(File.ReadAllText));
        Assert.Equal(2, Directory.GetFiles(_root.FullName, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void MissingManifestDoesNotInventRuntimeOrMv2Support()
    {
        Write("Default", "Preferences", """
            {"extensions":{"settings":{
                "a":{"path":"C:\\ignore-me","state":1},
                "b":{"manifest":{"manifest_version":3}},
                "c":{"disable_reasons":8388608}
            }}}
            """);
        var profile = Assert.Single(ProfileDiagnostics.Read(Selection()).Profiles);
        Assert.Equal(1, profile.Unclassified);
        Assert.Equal(Mv2Status.ManifestOnly, Assert.Single(profile.Entries).Status);
    }

    [Fact]
    public void BadOrLockedProfileDoesNotHideHealthySibling()
    {
        Write("Default", "Preferences", "{}");
        Write("Profile 2", "Secure Preferences", "{bad");
        var locked = Write("Profile 3", "Preferences", "{}");
        Write("System Profile", "Preferences", "{}");
        using var handle = File.Open(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var scan = ProfileDiagnostics.Read(Selection());
        Assert.Equal(3, scan.Profiles.Count);
        Assert.False(Assert.Single(scan.ForProfile("Default").Profiles).Incomplete);
        Assert.True(Assert.Single(scan.ForProfile("Profile 2").Profiles).Incomplete);
        Assert.True(Assert.Single(scan.ForProfile("Profile 3").Profiles).Incomplete);
        Assert.True(scan.ForProfile("Removed").Incomplete);
        Assert.True(ProfileDiagnostics.Read(Selection("Missing")).Incomplete);
    }

    [Fact]
    public void SharedReportContainsOnlyAggregatesEvenWithHostileMetadata()
    {
        const string secret = @"C:\Users\secret\me@private.org\https://private";
        var report = new AnalysisReport(true, secret, secret, secret, secret, 10, secret, secret, null, 4, 2, [secret]);
        var scan = new ProfileScan([new(secret, [new(secret, Mv2Status.ManifestOnly)], true)], false);
        var text = scan.SupportReport(report, new Version(3, 15, 0), ChromeSessionState.Unknown);
        Assert.DoesNotContain("secret", text);
        Assert.DoesNotContain("private", text);
        using var doc = JsonDocument.Parse(text);
        Assert.Equal(1, doc.RootElement.GetProperty("Mv2").GetProperty("ManifestOnly").GetInt32());
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("Chrome").ValueKind);
        Assert.True(doc.RootElement.GetProperty("Incomplete").GetBoolean());
        Assert.Equal("Unknown", doc.RootElement.GetProperty("Session").GetString());
    }

    [Theory]
    [InlineData("--show-ui")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("..\\Default")]
    [InlineData("Default:other")]
    [InlineData("Default/child")]
    [InlineData("C:\\outside")]
    [InlineData(" Guest ")]
    [InlineData("")]
    [InlineData("Default.")]
    public void UnsafeFolderNeverReachesRepair(string value) =>
        Assert.Throws<ArgumentException>(() => ChromeProfileSelection.Parse(["--profile-directory=" + value]));

    [Fact]
    public void SelectingAProfileReplacesOnlySwitchesBeforeChromeSeparator()
    {
        string[] args = ["--profile-directory=Old", "https://example.test", "/profile-directory", "Last",
            "--user-data-dir=" + _root.FullName, "--", "--profile-directory=literal"];
        Assert.Equal("Last", ChromeProfileSelection.Parse(args).DirectoryName);
        Assert.Same(args, ChromeProfileSelection.Select(args, "Last"));
        var selected = ChromeProfileSelection.Select(args, "Hồ sơ 2");
        Assert.Equal(["--profile-directory=Hồ sơ 2", "https://example.test", "--user-data-dir=" + _root.FullName,
            "--", "--profile-directory=literal"], selected);
        Assert.Null(ChromeProfileSelection.Parse(ChromeProfileSelection.Select(selected, null)).DirectoryName);
    }

    [Fact]
    public void ExplicitProfileLimitsRecoveryAndUsesLastRoot()
    {
        Write("Default", "Secure Preferences", "malformed sibling");
        Write("Profile 2", "Secure Preferences", "{}");
        var result = ChromeProfileRepair.RepairBeforeLaunch(new("unused", "unused", "unused"),
            ["--user-data-dir=C:\\not-the-selected-root", "--user-data-dir=" + _root.FullName,
             "--profile-directory=Profile 2"]);
        Assert.Equal(_root.FullName, result.UserDataDirectory);
        Assert.Equal(1, result.ProfilesScanned);
        Assert.Equal(0, result.ProfilesChanged);
    }

    [Fact]
    public void ShellLinkRoundTripsAndUpdatesOnlyTheIntendedLauncher()
    {
        var executable = Environment.ProcessPath!;
        var selection = ChromeProfileSelection.Parse(["--profile-directory=Hồ sơ 1", "--remote-debugging-port=0",
            "--user-data-dir=" + _root.FullName, "https://private.test"]);
        var path = DesktopShortcutService.CreateIn(_root.FullName, executable, selection);
        var other = DesktopShortcutService.CreateIn(_root.FullName, executable, selection with { Root = _root.FullName + "2" });
        Assert.NotEqual(path, other);
        var before = DesktopShortcutService.ReadShortcut(path)!.Value;
        var args = RunningChromeSession.ParseCommandLine("launcher.exe " + before.Arguments).Skip(1).ToArray();
        var options = LauncherArguments.Parse(args);
        Assert.True(options.AutoLaunch);
        Assert.Equal(["--user-data-dir=" + _root.FullName, "--profile-directory=Hồ sơ 1"], options.ChromeArguments);
        Assert.Equal(selection, ChromeProfileSelection.Parse(options.ChromeArguments));
        var next = Path.Combine(_root.FullName, "updated.exe");
        File.Copy(executable, next);
        var foreign = DesktopShortcutService.CreateIn(_root.FullName, next, Selection("Other"));
        var unchanged = File.ReadAllBytes(foreign);
        DesktopShortcutService.RetargetProfiles(_root.FullName, executable, next);
        var after = DesktopShortcutService.ReadShortcut(path)!.Value;
        Assert.Equal(next, after.Target, ignoreCase: true);
        Assert.Equal(before.Arguments, after.Arguments);
        Assert.Equal(unchanged, File.ReadAllBytes(foreign));
    }

    [Fact]
    public void DefaultShortcutIsUnchangedAndForeignLinkIsNotOverwritten()
    {
        var path = DesktopShortcutService.CreateIn(_root.FullName, Environment.ProcessPath!, ChromeProfileSelection.Parse([]));
        Assert.Equal("Chrome MV2 Launcher.lnk", Path.GetFileName(path));
        Assert.Equal("--auto-launch", DesktopShortcutService.ReadShortcut(path)!.Value.Arguments);
        var other = Write(".", "Chrome MV2 Launcher - Profile 1.lnk", "foreign");
        Assert.Throws<IOException>(() => DesktopShortcutService.CreateIn(_root.FullName, Environment.ProcessPath!,
            ChromeProfileSelection.Parse(["--profile-directory=Profile 1"])));
        Assert.Equal("foreign", File.ReadAllText(other));
    }
}
