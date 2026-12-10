
namespace Mv2Enabler.Tests;

public sealed class BrowserDiscoveryTests
{
    [Theory]
    [InlineData(
        @"C:\Program Files\Google\Chrome\Application\chrome.exe",
        "chrome",
        "chrome.dll")]
    [InlineData(
        @"C:\Program Files\Yandex\YandexBrowser\Application\browser.exe",
        "yandex",
        "browser.dll")]
    public void BrowserIdentityIsDetected(
        string executable,
        string expectedId,
        string expectedModule)
    {
        Assert.Equal(expectedId,
            ChromeInstallationFinder.GetBrowserId(executable));

        Assert.Equal(expectedModule,
            ChromeInstallationFinder.GetModuleName(executable));
    }

    [Fact]
    public void UnsupportedExecutableIsRejected()
    {
        Assert.Throws<NotSupportedException>(() =>
            ChromeInstallationFinder.GetBrowserId(
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"));
    }

    [Fact]
    public void UserDataDirectoryUsesYandexDefault()
    {
        var applicationDirectory = Path.Combine(
            Path.GetTempPath(),
            "mv2-browser-discovery-tests",
            "YandexBrowser",
            "Application");

        var installation = new ChromeInstallation(
            Path.Combine(applicationDirectory, "browser.exe"),
            Path.Combine(applicationDirectory, "browser.dll"),
            "test-version");

        var expected = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "Yandex", "YandexBrowser", "User Data");

        Assert.Equal(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(expected)),
            RunningChromeSession.UserDataDirectory([], installation));
    }

    [Fact]
    public void ProvidersHaveUniqueIds()
    {
        var ids = BrowserProviderRegistry.All
            .Select(provider => provider.Id)
            .ToArray();

        Assert.Equal(ids.Length, ids.Distinct(
            StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void YandexProviderDoesNotUseChromeProfileRepair()
    {
        var provider = BrowserProviderRegistry.GetById("yandex");

        Assert.False(provider.SupportsProfileRepair);
        Assert.Equal("browser.dll", provider.ModuleName);
    }

    [Fact]
    public void ChromeProviderSupportsProfileRepair()
    {
        var provider = BrowserProviderRegistry.GetById("chrome");

        Assert.True(provider.SupportsProfileRepair);
        Assert.Equal("chrome.dll", provider.ModuleName);
    }

    [Fact]
    public void ChromeChannelsHaveSeparateInstallationEntries()
    {
        var provider = BrowserProviderRegistry.GetById("chrome");

        var candidates = provider.GetCandidateExecutables().ToArray();

        Assert.Contains(candidates,
            path => path.Contains("Chrome Beta", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(candidates,
            path => path.Contains("Chrome Dev", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ProvidersExposeTheirOwnExtensionsPage()
    {
        Assert.Equal(
            "chrome://extensions/",
            BrowserProviderRegistry.GetById("chrome").ExtensionsPageUrl);

        Assert.Equal(
            "browser://extensions/",
            BrowserProviderRegistry.GetById("yandex").ExtensionsPageUrl);
    }
}
