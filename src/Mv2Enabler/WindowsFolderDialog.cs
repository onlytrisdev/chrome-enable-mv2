using System.Runtime.InteropServices;
using System.Text;

namespace Mv2Enabler;

internal static class WindowsFolderDialog
{
    public static IntPtr WaitForDialog(uint processId, TimeSpan timeout)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            var dialog = FindDialog(processId);
            if (dialog != IntPtr.Zero)
            {
                return dialog;
            }

            Thread.Sleep(100);
        }

        return IntPtr.Zero;
    }

    public static string GetTitle(IntPtr dialog)
    {
        var title = new StringBuilder(512);
        _ = NativeMethods.GetWindowTextW(dialog, title, title.Capacity);
        return title.ToString();
    }

    public static bool SelectFolder(IntPtr dialog, string folderPath)
    {
        folderPath = Path.GetFullPath(folderPath);
        if (!Directory.Exists(folderPath))
        {
            return false;
        }

        var edit = FindFolderEditControl(dialog);
        if (edit == IntPtr.Zero)
        {
            return false;
        }

        _ = NativeMethods.SetForegroundWindow(dialog);
        _ = NativeMethods.SetFocus(edit);

        var text = Marshal.StringToHGlobalUni(folderPath);
        try
        {
            if (NativeMethods.SendMessageW(edit, 0x000c, IntPtr.Zero, text) == IntPtr.Zero)
            {
                return false; // WM_SETTEXT
            }
        }
        finally
        {
            Marshal.FreeHGlobal(text);
        }

        var readback = Marshal.AllocHGlobal((folderPath.Length + 2) * 2);
        try
        {
            Marshal.WriteInt16(readback, 0);
            if (NativeMethods.SendMessageW(edit, 0x000d, new IntPtr(folderPath.Length + 2), readback).ToInt64() !=
                folderPath.Length)
            {
                return false; // WM_GETTEXT
            }

            if (!string.Equals(Marshal.PtrToStringUni(readback), folderPath, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(readback);
        }

        var selectButton = NativeMethods.GetDlgItem(dialog, 1);
        if (selectButton == IntPtr.Zero)
        {
            selectButton = FindSelectFolderButton(dialog);
        }

        if (selectButton != IntPtr.Zero)
        {
            _ = NativeMethods.PostMessageW(selectButton, NativeMethods.BmClick, IntPtr.Zero, IntPtr.Zero);
        }
        else
        {
            _ = NativeMethods.PostMessageW(dialog, NativeMethods.WmCommand, new IntPtr(1), IntPtr.Zero);
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var fallbackSent = false;
        while (stopwatch.Elapsed < TimeSpan.FromSeconds(4) && NativeMethods.IsWindow(dialog))
        {
            if (!fallbackSent && stopwatch.Elapsed > TimeSpan.FromSeconds(1))
            {
                _ = NativeMethods.PostMessageW(dialog, NativeMethods.WmCommand, new IntPtr(1), IntPtr.Zero);
                fallbackSent = true;
            }

            Thread.Sleep(100);
        }

        return !NativeMethods.IsWindow(dialog);
    }

    private static IntPtr FindFolderEditControl(IntPtr dialog)
    {
        var edit = NativeMethods.GetDlgItem(dialog, 0x480); // edt1
        if (edit != IntPtr.Zero)
        {
            return edit;
        }

        var combo = NativeMethods.GetDlgItem(dialog, 0x47C); // cmb13 (ComboBoxEx32)
        if (combo != IntPtr.Zero)
        {
            if (IsEditClass(combo))
            {
                return combo;
            }

            var childEdit = FindChildEdit(combo);
            if (childEdit != IntPtr.Zero)
            {
                return childEdit;
            }
        }

        return FindChildEdit(dialog);
    }

    private static IntPtr FindChildEdit(IntPtr parent)
    {
        var found = IntPtr.Zero;
        NativeMethods.EnumChildWindows(parent, (window, _) =>
        {
            if (!IsEditClass(window))
            {
                return true;
            }

            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static bool IsEditClass(IntPtr window)
    {
        var className = new StringBuilder(64);
        return NativeMethods.GetClassNameW(window, className, className.Capacity) > 0 &&
               string.Equals(className.ToString(), "Edit", StringComparison.OrdinalIgnoreCase);
    }

    private static IntPtr FindDialog(uint processId)
    {
        var result = IntPtr.Zero;
        using var browser = System.Diagnostics.Process.GetProcessById(checked((int)processId));
        using var owned = ChromeProcessScope.CaptureOwnedTree(browser);
        var chromeProcessIds = owned.Processes.Select(process => checked((uint)process.Id)).ToHashSet();
        NativeMethods.EnumWindows((window, lParam) =>
        {
            NativeMethods.GetWindowThreadProcessId(window, out var ownerProcessId);
            if (!chromeProcessIds.Contains(ownerProcessId) || !NativeMethods.IsWindowVisible(window))
            {
                return true;
            }

            var className = new StringBuilder(64);
            _ = NativeMethods.GetClassNameW(window, className, className.Capacity);
            if (string.Equals(className.ToString(), "#32770", StringComparison.Ordinal))
            {
                result = window;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static IntPtr FindSelectFolderButton(IntPtr dialog)
    {
        var result = IntPtr.Zero;
        NativeMethods.EnumChildWindows(dialog, (window, _) =>
        {
            var className = new StringBuilder(64);
            _ = NativeMethods.GetClassNameW(window, className, className.Capacity);
            if (!string.Equals(className.ToString(), "Button", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var title = new StringBuilder(256);
            _ = NativeMethods.GetWindowTextW(window, title, title.Capacity);
            var text = title.ToString();
            if (UiAutomationLabels.SelectFolderButtonNames.Any(label =>
                text.Contains(label, StringComparison.OrdinalIgnoreCase)))
            {
                result = window;
                return false;
            }

            return true;
        }, IntPtr.Zero);
        return result;
    }
}