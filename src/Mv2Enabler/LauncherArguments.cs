
namespace Mv2Enabler;

internal sealed record LauncherArguments(
    bool AutoLaunch,
    bool ShowUi,
    string? BrowserExecutablePath,
    IReadOnlyList<string> ChromeArguments)
{
    internal static LauncherArguments Parse(
        IReadOnlyList<string> arguments)
    {
        var autoLaunch = false;
        var showUi = false;
        string? browserExecutablePath = null;

        var chrome = new List<string>();
        var chromeOnly = false;

        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];

            if (!chromeOnly && argument == "--")
            {
                chromeOnly = true;
            }
            else if (!chromeOnly &&
                     argument.Equals(
                         "--auto-launch",
                         StringComparison.OrdinalIgnoreCase))
            {
                autoLaunch = true;
            }
            else if (!chromeOnly &&
                     argument.Equals(
                         "--show-ui",
                         StringComparison.OrdinalIgnoreCase))
            {
                showUi = true;
            }
            else if (!chromeOnly &&
                     argument.Equals(
                         "--browser-executable",
                         StringComparison.OrdinalIgnoreCase))
            {
                if (++index >= arguments.Count ||
                    string.IsNullOrWhiteSpace(arguments[index]))
                {
                    throw new ArgumentException(
                        "--browser-executable requires a valid path.");
                }

                if (browserExecutablePath is not null)
                {
                    throw new ArgumentException(
                        "--browser-executable can only be specified once.");
                }

                browserExecutablePath = Path.GetFullPath(arguments[index]);
            }
            else
            {
                chrome.Add(argument);
            }
        }

        return new LauncherArguments(
            autoLaunch && !showUi,
            showUi,
            browserExecutablePath,
            chrome);
    }
}
