using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Security.Cryptography;

namespace Mv2Enabler;

internal static class DesktopShortcutService
{
    private const string ShortcutDescription = "Launch Chrome with the Manifest V2 RAM patch";

    private const string BaseName = "Chrome MV2 Launcher";

    public static string CreateForLauncher(string executablePath, ChromeProfileSelection? selection = null) =>
        CreateIn(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), executablePath, selection);

    internal static string CreateIn(string desktop, string executablePath, ChromeProfileSelection? selection)
    {
        if (string.IsNullOrWhiteSpace(desktop))
        {
            throw new DirectoryNotFoundException("The Desktop folder could not be found.");
        }

        var name = BaseName;
        var arguments = "--auto-launch";
        if (selection is not null && (selection.CustomRoot || selection.DirectoryName is not null))
        {
            var switches = new List<string>();
            if (selection.CustomRoot) switches.Add("--user-data-dir=" + selection.Root);
            if (selection.DirectoryName is { } profile)
            {
                if (!ChromeProfileSelection.IsProfileName(profile)) throw new ArgumentException("Invalid profile folder.");
                switches.Add("--profile-directory=" + profile);
                name += " - " + profile;
            }
            if (selection.CustomRoot)
            {
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(selection.Root.ToUpperInvariant()));
                name += " - " + Convert.ToHexString(hash)[..12];
            }
            arguments += " -- " + string.Join(' ', switches.Select(ChromeDebugLauncher.QuoteArgument));
        }
        var shortcutPath = Path.Combine(desktop, name + ".lnk");
        if (File.Exists(shortcutPath) && (File.GetAttributes(shortcutPath).HasFlag(FileAttributes.ReparsePoint) ||
            !IsOwnedShortcut(shortcutPath)))
        {
            throw new IOException($"A different shortcut already uses the name '{name}'.");
        }

        Create(shortcutPath, executablePath, arguments);
        return shortcutPath;
    }

    internal static void RetargetProfiles(string desktop, string previousExecutable, string updatedExecutable)
    {
        foreach (var path in Directory.EnumerateFiles(desktop, BaseName + " - *.lnk"))
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) continue;
            var link = ReadShortcut(path);
            if (link is not null && link.Value.Target.Equals(previousExecutable, StringComparison.OrdinalIgnoreCase) &&
                link.Value.Arguments.StartsWith("--auto-launch -- ", StringComparison.Ordinal))
                Create(path, updatedExecutable, link.Value.Arguments);
        }
    }

    internal static bool IsOwnedShortcut(string shortcutPath) => ReadShortcut(shortcutPath) is not null;

    internal static (string Target, string Arguments)? ReadShortcut(string shortcutPath)
    {
        var linkObject = Activator.CreateInstance(Type.GetTypeFromCLSID(
            new Guid("00021401-0000-0000-C000-000000000046"))!);
        if (linkObject is null)
        {
            return null;
        }

        try
        {
            ((IPersistFile)linkObject).Load(shortcutPath, 0);
            var description = new StringBuilder(256);
            var link = (IShellLinkW)linkObject;
            link.GetDescription(description, description.Capacity);
            if (!string.Equals(description.ToString(), ShortcutDescription, StringComparison.Ordinal)) return null;
            var target = new StringBuilder(32768);
            var arguments = new StringBuilder(32768);
            link.GetPath(target, target.Capacity, IntPtr.Zero, 4);
            link.GetArguments(arguments, arguments.Capacity);
            return (target.ToString(), arguments.ToString());
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            Marshal.FinalReleaseComObject(linkObject);
        }
    }

    internal static void Create(string shortcutPath, string executablePath, string arguments)
    {
        var target = Path.GetFullPath(executablePath);
        if (!File.Exists(target))
        {
            throw new FileNotFoundException("The launcher executable was not found.", target);
        }

        var shortcut = Path.GetFullPath(shortcutPath);
        Directory.CreateDirectory(Path.GetDirectoryName(shortcut)!);
        var linkObject = Activator.CreateInstance(Type.GetTypeFromCLSID(
            new Guid("00021401-0000-0000-C000-000000000046"))!);
        if (linkObject is null)
        {
            throw new COMException("Windows could not create a shell shortcut.");
        }

        try
        {
            var link = (IShellLinkW)linkObject;
            link.SetPath(target);
            link.SetArguments(arguments);
            link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
            link.SetDescription(ShortcutDescription);
            link.SetIconLocation(target, 0);
            ((IPersistFile)linkObject).Save(shortcut, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(linkObject);
        }
    }

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maximum, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([MarshalAs(UnmanagedType.LPWStr)] StringBuilder description, int maximum);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string description);
        void GetWorkingDirectory(StringBuilder directory, int maximum);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int maximum);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCommand);
        void SetShowCmd(int showCommand);
        void GetIconLocation(StringBuilder path, int maximum, out int iconIndex);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int iconIndex);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
}
