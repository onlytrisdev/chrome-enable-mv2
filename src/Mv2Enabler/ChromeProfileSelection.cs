namespace Mv2Enabler;

// Null profile means Chrome decides which profile to open, not necessarily "Default".
internal sealed record ChromeProfileSelection(string Root, string? DirectoryName, bool CustomRoot)
{
    internal static ChromeProfileSelection Parse(IReadOnlyList<string> arguments)
    {
        var directory = ReadSwitch(arguments, "profile-directory");
        if (directory is not null && !IsProfileName(directory))
            throw new ArgumentException("Use a single Chrome profile folder name, such as Default or Profile 1.");

        var root = RunningChromeSession.UserDataDirectory(arguments)
            ?? throw new ArgumentException("Use an absolute path for --user-data-dir.");
        return new(root, directory, ReadSwitch(arguments, "user-data-dir") is not null);
    }

    internal static bool IsProfileName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name == name.Trim() && !name.EndsWith('.') &&
        name.Length <= 255 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        !name.StartsWith('-') &&
        !name.Equals("System Profile", StringComparison.OrdinalIgnoreCase) &&
        !name.Equals("Guest Profile", StringComparison.OrdinalIgnoreCase);

    internal static string? ReadSwitch(IReadOnlyList<string> arguments, string key)
    {
        string? value = null;
        for (var i = 0; i < arguments.Count && arguments[i] != "--"; i++)
        {
            var text = RunningChromeSession.SwitchText(arguments[i]);
            if (text.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                value = text[(key.Length + 1)..];
            else if (text.Equals(key, StringComparison.OrdinalIgnoreCase))
                value = i + 1 < arguments.Count && arguments[i + 1] != "--" ? arguments[++i] : "";
        }
        return value;
    }

    internal static IReadOnlyList<string> Select(IReadOnlyList<string> arguments, string? name)
    {
        if (name is not null && !IsProfileName(name))
            throw new ArgumentException("Invalid profile folder.");
        if (name == ReadSwitch(arguments, "profile-directory")) return arguments;
        var result = new List<string>();
        if (name is not null) result.Add("--profile-directory=" + name);
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] == "--")
            {
                result.AddRange(arguments.Skip(i));
                break;
            }
            var text = RunningChromeSession.SwitchText(arguments[i]);
            if (text.Equals("profile-directory", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < arguments.Count && RunningChromeSession.SwitchText(arguments[i + 1]).Length == 0) i++;
            }
            else if (!text.StartsWith("profile-directory=", StringComparison.OrdinalIgnoreCase))
                result.Add(arguments[i]);
        }
        return result;
    }

    internal IEnumerable<string> ProfileDirectories()
    {
        if (DirectoryName is not null)
        {
            var path = Path.Combine(Root, DirectoryName);
            if (Directory.Exists(path))
            {
                if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("Linked Chrome profiles are not supported.");
                yield return path;
            }
            yield break;
        }

        foreach (var path in Directory.EnumerateDirectories(Root, "*", new EnumerationOptions
                 { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false }))
        {
            if (IsProfileName(Path.GetFileName(path))) yield return path;
        }
    }
}
