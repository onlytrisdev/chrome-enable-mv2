
namespace Mv2Enabler;

internal abstract class BrowserProvider
{
    protected BrowserProvider(
        string id,
        string displayName,
        string executableName,
        string moduleName,
        bool supportsProfileRepair)
    {
        Id = id;
        DisplayName = displayName;
        ExecutableName = executableName;
        ModuleName = moduleName;
        SupportsProfileRepair = supportsProfileRepair;
    }

    internal string Id { get; }
    internal string DisplayName { get; }
    internal string ExecutableName { get; }
    internal string ModuleName { get; }
    internal bool SupportsProfileRepair { get; }
    internal virtual string? PreferenceMacsRegistryPath => null;

    internal abstract bool MatchesExecutable(string executablePath);

    internal abstract IEnumerable<string> GetCandidateExecutables();

    internal abstract string GetDefaultUserDataDirectory(
        string? executablePath = null);

    internal virtual string GetDisplayName(string executablePath)
        => DisplayName;

    internal virtual string GetShortcutFileName(string executablePath)
        => $"{GetDisplayName(executablePath)} MV2.lnk";

    internal virtual string GetShortcutDescription(string executablePath)
        => $"Launch {GetDisplayName(executablePath)} with the Manifest V2 RAM patch";

    internal virtual string ExtensionsPageUrl => "chrome://extensions/";
}

internal sealed class GoogleChromeProvider : BrowserProvider
{
    internal override string? PreferenceMacsRegistryPath =>
    @"Software\Google\Chrome";
    private static readonly string[] Channels =
    [
        "Chrome",
        "Chrome Beta",
        "Chrome Dev",
        "Chrome SxS"
    ];

    internal GoogleChromeProvider()
        : base("chrome", "Google Chrome", "chrome.exe", "chrome.dll", true)
    {
    }

    internal override bool MatchesExecutable(string executablePath)
        => Path.GetFileName(executablePath).Equals(
            ExecutableName,
            StringComparison.OrdinalIgnoreCase);

    internal override IEnumerable<string> GetCandidateExecutables()
    {
        var roots = BrowserProviderPaths.GetInstallationRoots();

        return roots
            .SelectMany(root => Channels.Select(channel =>
                Path.Combine(
                    root,
                    "Google",
                    channel,
                    "Application",
                    ExecutableName)))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    internal override string GetDefaultUserDataDirectory(
        string? executablePath = null)
    {
        var channel = "Chrome";

        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            var applicationDirectory = Path.GetDirectoryName(executablePath);
            var channelDirectory = applicationDirectory is null
                ? null
                : Directory.GetParent(applicationDirectory)?.Name;

            if (channelDirectory is not null &&
       Channels.Contains(
           channelDirectory,
           StringComparer.OrdinalIgnoreCase))
            {
                channel = channelDirectory!;
            }
        }

        return Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "Google",
            channel,
            "User Data");
    }

    internal override string GetDisplayName(string executablePath)
    {
        var applicationDirectory = Path.GetDirectoryName(executablePath);
        var channel = applicationDirectory is null
            ? null
            : Directory.GetParent(applicationDirectory)?.Name;

        return channel switch
        {
            "Chrome Beta" => "Google Chrome Beta",
            "Chrome Dev" => "Google Chrome Dev",
            "Chrome SxS" => "Google Chrome Canary",
            _ => DisplayName
        };
    }
}

internal sealed class YandexBrowserProvider : BrowserProvider
{
    internal YandexBrowserProvider()
    : base("yandex", "Yandex Browser", "browser.exe", "browser.dll", false)
    {
    }

    internal override string ExtensionsPageUrl => "browser://extensions/";

    internal override bool MatchesExecutable(string executablePath)
    {
        var fullPath = Path.GetFullPath(executablePath);

        return Path.GetFileName(fullPath).Equals(
                   ExecutableName,
                   StringComparison.OrdinalIgnoreCase)
               && fullPath.Contains(
                   $"{Path.DirectorySeparatorChar}YandexBrowser{Path.DirectorySeparatorChar}",
                   StringComparison.OrdinalIgnoreCase);
    }

    internal override IEnumerable<string> GetCandidateExecutables()
    {
        return BrowserProviderPaths.GetInstallationRoots()
            .Select(root => Path.Combine(
                root,
                "Yandex",
                "YandexBrowser",
                "Application",
                ExecutableName));
    }

    internal override string GetDefaultUserDataDirectory(
        string? executablePath = null)
    {
        return Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "Yandex",
            "YandexBrowser",
            "User Data");
    }
}

internal static class BrowserProviderPaths
{
    internal static IReadOnlyList<string> GetInstallationRoots()
    {
        var roots = new[]
        {
        Environment.GetFolderPath(
            Environment.SpecialFolder.ProgramFiles),

        Environment.GetFolderPath(
            Environment.SpecialFolder.ProgramFilesX86),

        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData)
    };

        return roots
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

internal static class BrowserProviderRegistry
{
    private static readonly object Sync = new();

    private static readonly List<BrowserProvider> Providers =
    [
        new GoogleChromeProvider(),
        new YandexBrowserProvider()
    ];

    internal static IReadOnlyList<BrowserProvider> All
    {
        get
        {
            lock (Sync)
            {
                return Providers.ToArray();
            }
        }
    }

    internal static void Register(BrowserProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        lock (Sync)
        {
            if (Providers.Any(item => string.Equals(
                item.Id,
                provider.Id,
                StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException(
                    $"Browser provider '{provider.Id}' is already registered.");
            }

            Providers.Add(provider);
        }
    }

    internal static BrowserProvider GetById(string id)
    {
        lock (Sync)
        {
            return Providers.FirstOrDefault(item =>
                string.Equals(
                    item.Id,
                    id,
                    StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException(
                    $"Browser provider '{id}' is not registered.");
        }
    }

    internal static BrowserProvider GetForExecutable(string executablePath)
    {
        var fullPath = Path.GetFullPath(executablePath);

        var matches = All
            .Where(provider => provider.MatchesExecutable(fullPath))
            .ToArray();

        return matches.Length switch
        {
            1 => matches[0],
            0 => throw new NotSupportedException(
                $"No browser provider recognizes: {fullPath}"),
            _ => throw new InvalidOperationException(
                $"Multiple browser providers recognize: {fullPath}")
        };
    }

    internal static BrowserProvider? GetForModule(string moduleName)
    {
        var matches = All
            .Where(provider => provider.ModuleName.Equals(
                moduleName,
                StringComparison.OrdinalIgnoreCase))
            .ToArray();

        return matches.Length == 1 ? matches[0] : null;
    }

    internal static IReadOnlyList<string> GetCandidateExecutables()
    {
        return All
            .SelectMany(provider => provider.GetCandidateExecutables())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
