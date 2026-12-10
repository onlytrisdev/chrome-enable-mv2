
using System.Diagnostics;

namespace Mv2Enabler;

internal sealed record ChromeInstallation(
    string ExecutablePath,
    string DllPath,
    string Version)
{
    internal BrowserProvider Provider =>
        BrowserProviderRegistry.GetForExecutable(ExecutablePath);

    internal string BrowserId => Provider.Id;

    internal string BrowserName =>
        Provider.GetDisplayName(ExecutablePath);

    internal string ModuleName => Provider.ModuleName;
}

internal static class ChromeInstallationFinder
{
    public static ChromeInstallation Find(
        string? explicitExecutable = null,
        string? explicitDll = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitDll))
        {
            var suppliedDll = Path.GetFullPath(explicitDll);

            if (!File.Exists(suppliedDll))
            {
                throw new FileNotFoundException(
                    "The browser DLL was not found.",
                    suppliedDll);
            }

            var executable = string.IsNullOrWhiteSpace(explicitExecutable)
                ? InferExecutableFromDll(suppliedDll)
                : Path.GetFullPath(explicitExecutable);

            ValidateExecutable(executable);
            ValidateModuleName(executable, suppliedDll);

            var version =
                FileVersionInfo.GetVersionInfo(executable).FileVersion
                ?? FileVersionInfo.GetVersionInfo(suppliedDll).FileVersion
                ?? "unknown";

            return new ChromeInstallation(
                executable,
                suppliedDll,
                version);
        }

        var browser = string.IsNullOrWhiteSpace(explicitExecutable)
            ? FindChromeExecutable()
            : Path.GetFullPath(explicitExecutable);

        ValidateExecutable(browser);

        var versionInfo = FileVersionInfo.GetVersionInfo(browser);
        var versionString = versionInfo.FileVersion
            ?? throw new InvalidDataException(
                "Unable to read the browser file version.");

        var applicationDirectory = Path.GetDirectoryName(browser)
            ?? throw new InvalidDataException(
                "Browser application directory is invalid.");

        var moduleName = BrowserProviderRegistry
            .GetForExecutable(browser)
            .ModuleName;

        var dll = Path.Combine(
            applicationDirectory,
            versionString,
            moduleName);

        if (!File.Exists(dll))
        {
            dll = Directory
                .EnumerateFiles(
                    applicationDirectory,
                    moduleName,
                    SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
                ?? throw new FileNotFoundException(
                    $"No {moduleName} was found below the browser application directory.");
        }

        return new ChromeInstallation(
            browser,
            Path.GetFullPath(dll),
            versionString);
    }

    internal static IReadOnlyList<ChromeInstallation> FindAll()
    {
        var installations = new List<ChromeInstallation>();

        foreach (var executable in
            BrowserProviderRegistry.GetCandidateExecutables())
        {
            if (!File.Exists(executable))
                continue;

            try
            {
                var installation = Find(executable);

                // Different installation paths must remain separate,
                // even when they belong to the same browser provider.
                var alreadyFound = installations.Any(item =>
                    string.Equals(
                        Path.GetFullPath(item.ExecutablePath),
                        Path.GetFullPath(installation.ExecutablePath),
                        StringComparison.OrdinalIgnoreCase));

                if (!alreadyFound)
                    installations.Add(installation);
            }
            catch (Exception error) when (
                error is IOException or
                UnauthorizedAccessException or
                InvalidDataException or
                ArgumentException or
                NotSupportedException)
            {
                // Incomplete or unsupported installations are not launchable.
            }
        }

        return installations;
    }

    internal static ChromeInstallation FindById(string browserId)
    {
        var provider = BrowserProviderRegistry.GetById(browserId);

        var executable = provider
            .GetCandidateExecutables()
            .FirstOrDefault(File.Exists);

        if (executable is null)
        {
            throw new FileNotFoundException(
                $"The requested browser '{browserId}' was not found.");
        }

        return Find(executable);
    }

    internal static ChromeInstallation FindByExecutablePath(
        string executablePath)
    {
        return Find(executablePath);
    }

    internal static string GetBrowserId(string executable)
    {
        return BrowserProviderRegistry
            .GetForExecutable(executable)
            .Id;
    }

    internal static string GetModuleName(string executable)
    {
        return BrowserProviderRegistry
            .GetForExecutable(executable)
            .ModuleName;
    }

    private static void ValidateExecutable(string executable)
    {
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException(
                "Browser executable was not found.",
                executable);
        }

        _ = BrowserProviderRegistry.GetForExecutable(executable);
    }

    private static void ValidateModuleName(
        string executable,
        string dll)
    {
        var expected = GetModuleName(executable);
        var actual = Path.GetFileName(dll);

        if (!actual.Equals(
            expected,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Expected {expected} for this browser, but received {actual}.");
        }
    }

    private static string InferExecutableFromDll(string dll)
    {
        var moduleName = Path.GetFileName(dll);
        var provider = BrowserProviderRegistry.GetForModule(moduleName)
            ?? throw new NotSupportedException(
                $"No browser provider recognizes module '{moduleName}'.");

        var directory = Path.GetDirectoryName(dll);

        for (var depth = 0; depth < 4 && directory is not null; depth++)
        {
            var candidate = Path.Combine(
                directory,
                provider.ExecutableName);

            if (File.Exists(candidate) &&
                provider.MatchesExecutable(candidate))
            {
                return candidate;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }

        throw new FileNotFoundException(
            "Could not identify the browser executable associated with the supplied DLL.",
            dll);
    }

    private static string FindChromeExecutable()
    {
        return FindById("chrome").ExecutablePath;
    }
}
