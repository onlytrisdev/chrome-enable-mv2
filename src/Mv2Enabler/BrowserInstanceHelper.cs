using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Mv2Enabler;

internal static class BrowserInstanceHelper
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int DwmwaCloaked = 14;

    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint Th32csSnapModule = 0x00000008;
    private const uint Th32csSnapModule32 = 0x00000010;
    private const uint PageExecuteReadWrite = 0x40;

    public static void KillBackgroundTailsIfNoWindow(ChromeInstallation installation)
    {
        var processName = Path.GetFileNameWithoutExtension(installation.ExecutablePath);
        var running = Process.GetProcessesByName(processName);
        if (running.Length == 0)
        {
            return;
        }

        bool hasRealWindow;
        try
        {
            hasRealWindow = running.Any(HasRealBrowserWindow);
        }
        finally
        {
            foreach (var proc in running)
            {
                proc.Dispose();
            }
        }

        if (!hasRealWindow)
        {
            ForceKillAllBrowserProcesses(installation);
        }
    }

    public static void ForceKillAllBrowserProcesses(ChromeInstallation installation)
    {
        var processName = Path.GetFileNameWithoutExtension(installation.ExecutablePath);
        var running = Process.GetProcessesByName(processName);
        try
        {
            foreach (var proc in running)
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: true);
                        proc.WaitForExit(3000);
                    }
                }
                catch
                {
                    // The process has already completed.
                }
            }
        }
        finally
        {
            foreach (var proc in running)
            {
                proc.Dispose();
            }
        }

        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(3))
        {
            var remaining = Process.GetProcessesByName(processName);
            var anyAlive = remaining.Length > 0;
            foreach (var proc in remaining)
            {
                proc.Dispose();
            }

            if (!anyAlive)
            {
                break;
            }

            Thread.Sleep(50);
        }
    }

    public static void WatchAndPatchAllBrowserProcesses(
        ChromeInstallation installation,
        PatchTarget target,
        string modulePath,
        TimeSpan duration)
    {
        var processName = Path.GetFileNameWithoutExtension(installation.ExecutablePath);
        var moduleName = Path.GetFileName(modulePath);
        var patchedPids = new HashSet<int>();
        var stopwatch = Stopwatch.StartNew();

        while (stopwatch.Elapsed < duration)
        {
            var processes = Process.GetProcessesByName(processName);
            try
            {
                foreach (var proc in processes)
                {
                    if (patchedPids.Contains(proc.Id))
                    {
                        continue;
                    }

                    if (TryPatchProcessModule(proc.Id, moduleName, target))
                    {
                        patchedPids.Add(proc.Id);
                    }
                }
            }
            finally
            {
                foreach (var proc in processes)
                {
                    proc.Dispose();
                }
            }

            Thread.Sleep(40);
        }
    }

    private static bool TryPatchProcessModule(int pid, string moduleName, PatchTarget target)
    {
        var baseAddress = FindModuleBaseAddress(checked((uint)pid), moduleName);
        if (baseAddress == IntPtr.Zero)
        {
            return false;
        }

        var hProcess = OpenProcess(
            ProcessVmOperation | ProcessVmRead | ProcessVmWrite | ProcessQueryInformation,
            false,
            checked((uint)pid));
        if (hProcess == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var baseAddr = checked((ulong)baseAddress.ToInt64());
            if (!ApplySingleBytePatch(
                    hProcess,
                    baseAddr + checked((ulong)target.PatchRva),
                    target.ExpectedByte,
                    target.ReplacementByte))
            {
                return false;
            }

            foreach (var edit in target.AdditionalEdits)
            {
                if (!ApplySingleBytePatch(
                        hProcess,
                        baseAddr + checked((ulong)edit.PatchRva),
                        edit.ExpectedByte,
                        edit.ReplacementByte))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            CloseHandle(hProcess);
        }
    }

    private static bool ApplySingleBytePatch(
        IntPtr hProcess,
        ulong remoteAddress,
        byte expectedByte,
        byte replacementByte)
    {
        var address = new IntPtr(checked((long)remoteAddress));
        var buffer = new byte[1];
        if (!ReadProcessMemory(hProcess, address, buffer, 1, out var bytesRead) || bytesRead != 1)
        {
            return false;
        }

        if (buffer[0] == replacementByte)
        {
            return true;
        }

        if (buffer[0] != expectedByte)
        {
            return false;
        }

        if (!VirtualProtectEx(hProcess, address, 1, PageExecuteReadWrite, out var oldProtect))
        {
            return false;
        }

        try
        {
            var patch = new[] { replacementByte };
            if (!WriteProcessMemory(hProcess, address, patch, 1, out var bytesWritten) || bytesWritten != 1)
            {
                return false;
            }

            _ = FlushInstructionCache(hProcess, address, 1);
            return true;
        }
        finally
        {
            _ = VirtualProtectEx(hProcess, address, 1, oldProtect, out _);
        }
    }

    private static IntPtr FindModuleBaseAddress(uint pid, string moduleName)
    {
        var snapshot = CreateToolhelp32Snapshot(Th32csSnapModule | Th32csSnapModule32, pid);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
        {
            return IntPtr.Zero;
        }

        try
        {
            var entry = new ModuleEntry32W
            {
                dwSize = checked((uint)Marshal.SizeOf<ModuleEntry32W>())
            };

            if (!Module32FirstW(snapshot, ref entry))
            {
                return IntPtr.Zero;
            }

            do
            {
                if (string.Equals(entry.szModule, moduleName, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.modBaseAddr;
                }
            }
            while (Module32NextW(snapshot, ref entry));

            return IntPtr.Zero;
        }
        finally
        {
            CloseHandle(snapshot);
        }
    }

    private static bool HasRealBrowserWindow(Process process)
    {
        try
        {
            if (process.HasExited)
            {
                return false;
            }

            var targetPid = (uint)process.Id;
            var found = false;

            EnumWindows((hwnd, lParam) =>
            {
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
                {
                    return true;
                }

                GetWindowThreadProcessId(hwnd, out var pid);
                if (pid != targetPid)
                {
                    return true;
                }

                var exStyle = GetWindowLongW(hwnd, GwlExStyle);
                if ((exStyle & WsExToolWindow) != 0)
                {
                    return true;
                }

                if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
                {
                    return true;
                }

                var className = new StringBuilder(64);
                if (GetClassNameW(hwnd, className, className.Capacity) <= 0 ||
                    !string.Equals(className.ToString(), "Chrome_WidgetWin_1", StringComparison.Ordinal))
                {
                    return true;
                }

                if (GetWindowTextLengthW(hwnd) <= 0)
                {
                    return true;
                }

                if (!GetWindowRect(hwnd, out var rect))
                {
                    return true;
                }

                if (rect.Left > -10000 &&
                    rect.Top > -10000 &&
                    rect.Right > 50 &&
                    rect.Bottom > 50 &&
                    (rect.Right - rect.Left) > 200 &&
                    (rect.Bottom - rect.Top) > 150)
                {
                    found = true;
                    return false;
                }

                return true;
            }, IntPtr.Zero);

            return found;
        }
        catch
        {
            return false;
        }
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ModuleEntry32W
    {
        public uint dwSize;
        public uint th32ModuleID;
        public uint th32ProcessID;
        public uint GlblcntUsage;
        public uint ProccntUsage;
        public IntPtr modBaseAddr;
        public uint modBaseSize;
        public IntPtr hModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExePath;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Module32FirstW(IntPtr hSnapshot, ref ModuleEntry32W lpme);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Module32NextW(IntPtr hSnapshot, ref ModuleEntry32W lpme);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, [Out] byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualProtectEx(IntPtr hProcess, IntPtr lpAddress, nuint dwSize, uint flNewProtect, out uint lpflOldProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlushInstructionCache(IntPtr hProcess, IntPtr lpBaseAddress, nuint dwSize);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);

    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(IntPtr hWnd, int nIndex);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}