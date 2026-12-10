using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.Principal;

namespace Mv2Enabler;

internal enum ChromeSessionState { NoChrome, Patched, Unpatched, Partial, Unknown }

internal sealed record ChromeSessionInspection(ChromeSessionState State, int? ProcessId = null,
    long StartTimeUtcTicks = 0)
{
    internal bool CanRestart => State == ChromeSessionState.Unpatched && ProcessId.HasValue;
}

internal static class RunningChromeSession
{
    internal static string? LastInspectionFailure { get; private set; }
    internal static string? LastPatchFailure { get; private set; }
    internal static string? LastOpenFailure { get; private set; }
    internal static ChromeSessionInspection Inspect(
    ChromeInstallation installation,
    IReadOnlyList<string> arguments)
    {
        LastInspectionFailure = null;

        ChromeSessionInspection Unknown(string reason)
        {
            LastInspectionFailure = reason;
            return new(ChromeSessionState.Unknown);
        }

        using var scope = ChromeProcessScope.Capture(installation.ExecutablePath);
        var processes = scope.Processes;

        try
        {
            if (scope.IsClear)
                return new(ChromeSessionState.NoChrome);

            if (scope.UnidentifiedCount != 0)
            {
                return Unknown(
                    $"Cannot identify {scope.UnidentifiedCount} browser process(es).");
            }

            if (!IsBrowserRoot(arguments))
                return Unknown("Launcher arguments contain a child-process type.");

            var directory = UserDataDirectory(arguments, installation);

            if (directory is null)
                return Unknown("Cannot resolve the selected browser profile directory.");

            var executable = installation.ExecutablePath;
            ChromeSessionInspection? result = null;
            var children = new List<Process>();

            foreach (var process in processes)
            {
                if (process.HasExited)
                    continue;

                var handle = NativeMethods.OpenProcess(
                    NativeMethods.ProcessQueryLimitedInformation,
                    false,
                    (uint)process.Id);

                if (handle == IntPtr.Zero)
                {
                    if (process.HasExited)
                        continue;

                    return Unknown(
                        $"OpenProcess failed for PID {process.Id}. " +
                        $"Win32 error: {Marshal.GetLastWin32Error()}.");
                }

                try
                {
                    var commandLine = ReadCommandLine(handle);

                    if (commandLine is null)
                    {
                        if (process.HasExited)
                            continue;

                        return Unknown(
                            $"Cannot read command line of PID {process.Id}.");
                    }

                    var runningArguments =
                        ParseCommandLine(commandLine).Skip(1).ToArray();

                    if (!IsBrowserRoot(runningArguments))
                    {
                        children.Add(process);
                        continue;
                    }

                    if (result is not null)
                        return Unknown("Multiple browser root processes were detected.");

                    if (!IsCurrentUserSession(process, handle))
                    {
                        return Unknown(
                            $"PID {process.Id} does not belong to the current user session.");
                    }

                    var path = new StringBuilder(32768);
                    var size = (uint)path.Capacity;

                    if (!NativeMethods.QueryFullProcessImageNameW(
                        handle, 0, path, ref size))
                    {
                        return Unknown(
                            $"Cannot read executable path of PID {process.Id}. " +
                            $"Win32 error: {Marshal.GetLastWin32Error()}.");
                    }

                    var actualExecutable = Path.GetFullPath(path.ToString());

                    if (!actualExecutable.Equals(
                        Path.GetFullPath(executable),
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return Unknown(
                            $"PID {process.Id} uses another executable: {actualExecutable}");
                    }

                    var actualDirectory =
                        UserDataDirectory(runningArguments, installation);

                    if (actualDirectory is null ||
                        !directory.Equals(
                            actualDirectory,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return Unknown(
                            $"Profile mismatch for PID {process.Id}. " +
                            $"Expected: {directory}; actual: {actualDirectory ?? "<unknown>"}.");
                    }

                    var module = process.Modules
                        .Cast<ProcessModule>()
                        .FirstOrDefault(item =>
                            item.ModuleName.Equals(
                                installation.ModuleName,
                                StringComparison.OrdinalIgnoreCase));

                    if (module is null)
                    {
                        return Unknown(
                            $"Module {installation.ModuleName} was not found in PID {process.Id}.");
                    }

                    var loadedInstallation =
                        ChromeInstallationFinder.Find(executable, module.FileName);

                    var report = AnalysisService.Analyze(loadedInstallation);

                    if (!report.Success ||
                        report.Target is not { State: PatchState.Original } target)
                    {
                        return Unknown(
                            $"Static analysis of loaded module failed: {module.FileName}");
                    }

                    var readHandle = NativeMethods.OpenProcess(
                        NativeMethods.ProcessVmRead,
                        false,
                        (uint)process.Id);

                    if (readHandle == IntPtr.Zero)
                    {
                        return Unknown(
                            $"Cannot read memory of PID {process.Id}. " +
                            $"Win32 error: {Marshal.GetLastWin32Error()}.");
                    }

                    try
                    {
                        var edits = ChromeDebugLauncher.GetEdits(target);

                        var observed = edits
                            .Select(edit => (
                                Edit: edit,
                                Value: ReadModuleByte(readHandle, module, edit.PatchRva)))
                            .ToArray();

                        var patchState = ClassifyPatchSet(
                            target,
                            rva => observed
                                .FirstOrDefault(item => item.Edit.PatchRva == rva)
                                .Value);

                        if (patchState == ChromeSessionState.Unknown)
                        {
                            var invalidBytes = observed
                                .Where(item =>
                                    item.Value is null ||
                                    (item.Value.Value != item.Edit.ExpectedByte &&
                                     item.Value.Value != item.Edit.ReplacementByte))
                                .Select(item =>
                                    $"RVA 0x{item.Edit.PatchRva:X}: " +
                                    $"actual={(item.Value.HasValue ? item.Value.Value.ToString("X2") : "unreadable")}, " +
                                    $"expected=0x{item.Edit.ExpectedByte:X2}, " +
                                    $"replacement=0x{item.Edit.ReplacementByte:X2}");

                            return Unknown(
                                "RAM patch bytes do not match the expected values: " +
                                string.Join("; ", invalidBytes));
                        }

                        result = new(
                            patchState,
                            process.Id,
                            process.StartTime.ToUniversalTime().Ticks);
                    }
                    finally
                    {
                        _ = NativeMethods.CloseHandle(readHandle);
                    }
                }
                finally
                {
                    _ = NativeMethods.CloseHandle(handle);
                }
            }

            if (result?.ProcessId is not { } rootId)
            {
                using var remaining =
                    ChromeProcessScope.Capture(executable);

                if (remaining.IsClear ||
                    (remaining.UnidentifiedCount == 0 && children.Count > 0))
                {
                    return new(ChromeSessionState.NoChrome);
                }

                return Unknown(
                    "No browser root process was found, but unidentified processes remain.");
            }

            var parents = ChromeProcessScope.ReadProcessParents();

            foreach (var child in children)
            {
                if (child.HasExited)
                    continue;

                if (child.StartTime.ToUniversalTime().Ticks < result.StartTimeUtcTicks)
                {
                    return Unknown(
                        $"Child PID {child.Id} started before the detected browser root.");
                }

                if (!ChromeProcessScope.IsDescendant(child.Id, rootId, parents))
                {
                    return Unknown(
                        $"PID {child.Id} is not a descendant of browser root PID {rootId}.");
                }
            }

            return result;
        }
        catch (Exception error) when (
            ChromeProcessScope.IsInspectionFailure(error))
        {
            return Unknown(
                $"Inspection exception: {error.GetType().Name}: {error.Message}");
        }
    }

    private static bool IsCurrentUserSession(Process process, IntPtr handle)
    {
        using var currentProcess = Process.GetCurrentProcess();
        if (process.SessionId != currentProcess.SessionId || !NativeMethods.OpenProcessToken(handle, 0x0008, out var token)) return false;
        try
        {
            using var currentIdentity = WindowsIdentity.GetCurrent();
            using var identity = new WindowsIdentity(token);
            return identity.User is not null && currentIdentity.User is not null && identity.User == currentIdentity.User;
        }
        finally { _ = NativeMethods.CloseHandle(token); }
    }

    internal static ChromeSessionState ClassifyPatchSet(PatchTarget target, Func<int, byte?> readByte)
    {
        if (target.State != PatchState.Original) return ChromeSessionState.Unknown;
        var original = true;
        var patched = true;
        foreach (var edit in ChromeDebugLauncher.GetEdits(target))
        {
            var value = readByte(edit.PatchRva);
            if (value is null || value != edit.ExpectedByte && value != edit.ReplacementByte)
                return ChromeSessionState.Unknown;
            original &= value == edit.ExpectedByte;
            patched &= value == edit.ReplacementByte;
        }
        return original ? ChromeSessionState.Unpatched : patched ? ChromeSessionState.Patched : ChromeSessionState.Partial;
    }

    private static byte? ReadModuleByte(IntPtr handle, ProcessModule module, int rva)
    {
        if (rva < 0 || rva >= module.ModuleMemorySize) return null;
        var value = new byte[1];
        return NativeMethods.ReadProcessMemory(handle, new IntPtr(checked(module.BaseAddress.ToInt64() + rva)),
            value, 1, out var count) && count == 1 ? value[0] : null;
    }

    internal static bool CloseUnpatchedSession(ChromeInstallation installation, IReadOnlyList<string> arguments, bool forceClose, TimeSpan timeout,
        ChromeSessionInspection expectedSession)
    {
        var session = Inspect(installation, arguments);
        if (!session.CanRestart || !expectedSession.CanRestart ||
            session.ProcessId != expectedSession.ProcessId || session.StartTimeUtcTicks != expectedSession.StartTimeUtcTicks)
            return false;
        // Pin the process object to prevent PID reuse during confirmation-to-close dispatch.
        var anchor = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, (uint)session.ProcessId!.Value);
        if (anchor == IntPtr.Zero) return false;
        try
        {
            var freshReport = AnalysisService.Analyze(ChromeInstallationFinder.Find(installation.ExecutablePath));
            if (!freshReport.Success || freshReport.Target is not { State: PatchState.Original }) return false;
            using var process = Process.GetProcessById(session.ProcessId.Value);
            if (process.HasExited || process.StartTime.ToUniversalTime().Ticks != session.StartTimeUtcTicks) return false;
            var recheck = Inspect(installation, arguments);
            if (!recheck.CanRestart || recheck.ProcessId != session.ProcessId || recheck.StartTimeUtcTicks != session.StartTimeUtcTicks)
                return false;
            if (forceClose) process.Kill(entireProcessTree: true);
            else
            {
                NativeMethods.EnumWindows((window, parameter) =>
                {
                    _ = NativeMethods.GetWindowThreadProcessId(window, out var pid);
                    var className = new StringBuilder(256);
                    if (pid == (uint)process.Id && NativeMethods.GetClassNameW(window, className, className.Capacity) > 0 &&
                        className.ToString() == "Chrome_WidgetWin_1")
                        _ = NativeMethods.PostMessageW(window, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                    return true;
                }, IntPtr.Zero);
            }
            var timer = Stopwatch.StartNew();
            while (timer.Elapsed < timeout)
            {
                using var remaining = ChromeProcessScope.Capture(installation.ExecutablePath);
                if (remaining.IsClear) return true;
                Thread.Sleep(100);
            }
            return false;
        }
        catch (Exception error) when (ChromeProcessScope.IsInspectionFailure(error)) { return false; }
        finally { _ = NativeMethods.CloseHandle(anchor); }
    }

    // Read-only inspection: never repair or patch an arbitrary running Chrome process.
    internal static bool TryOpenPatchedWindow(
        ChromeInstallation installation,
        IReadOnlyList<string> arguments)
    {
        LastOpenFailure = null;
        if (!IsBrowserRoot(arguments))
        {
            LastOpenFailure = "Invalid browser root arguments.";
            return false;
        }

        // Inspect is the single source of truth for the live process state.
        var expected = Inspect(installation, arguments);
        if (expected.State != ChromeSessionState.Patched || expected.ProcessId is not { } expectedPid)
        {
            LastOpenFailure = $"Expected Patched, detected {expected.State}. " +
                              $"{LastInspectionFailure}";
            return false;
        }

        try
        {
            using var root = Process.GetProcessById(expectedPid);
            if (root.HasExited || root.StartTime.ToUniversalTime().Ticks != expected.StartTimeUtcTicks)
            {
                LastOpenFailure = "The verified browser process exited or its identity changed.";
                return false;
            }

            var report = AnalysisService.Analyze(installation);

            var start = new ProcessStartInfo(installation.ExecutablePath)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(
                    installation.ExecutablePath)!
            };
            start.ArgumentList.Add("--new-window");
            foreach (var argument in arguments)
                start.ArgumentList.Add(argument);

            using var activation = Process.Start(start);
            if (activation is null)
            {
                LastOpenFailure = "Could not start the new-window activation process.";
                return false;
            }

            if (!activation.WaitForExit(5000))
            {
                if (!activation.HasExited)
                {
                    activation.Kill(entireProcessTree: true);
                    activation.WaitForExit(5000);
                }

                LastOpenFailure = "The browser did not hand off the new-window request within 5 seconds.";
                return false;
            }

            if (activation.ExitCode != 0)
            {
                LastOpenFailure = $"The new-window activation process exited with code {activation.ExitCode}.";
                return false;
            }

            if (report.Success && report.Target is not null)
            {
                BrowserInstanceHelper.WatchAndPatchAllBrowserProcesses(
                    installation,
                    report.Target,
                    installation.DllPath,
                    TimeSpan.FromMilliseconds(600));
            }

            ChromeSessionInspection after = new(ChromeSessionState.Unknown);
            var deadline = Stopwatch.StartNew();
            while (deadline.Elapsed < TimeSpan.FromSeconds(2))
            {
                after = Inspect(installation, arguments);
                if (after.State == ChromeSessionState.Patched)
                {
                    return true;
                }

                Thread.Sleep(100);
            }

            LastOpenFailure = $"The patched browser process could not be verified after activation. " +
                              $"State: {after.State}. {LastInspectionFailure}";
            return false;
        }
        catch (Exception error) when (
            ChromeProcessScope.IsInspectionFailure(error))
        {
            LastOpenFailure = $"{error.GetType().Name}: {error.Message}";
            return false;
        }
    }

    private static bool TryOpen(
    Process process,
    ChromeInstallation installation,
    string requestedDirectory,
    IReadOnlyList<string> arguments)
    {
        var executable = installation.ExecutablePath;
        var handle = NativeMethods.OpenProcess(
            NativeMethods.ProcessVmRead | NativeMethods.ProcessQueryLimitedInformation, false, (uint)process.Id);
        if (handle == IntPtr.Zero) return false;
        try
        {
            var path = new StringBuilder(32768);
            var size = (uint)path.Capacity;
            if (!IsCurrentUserSession(process, handle) || !NativeMethods.QueryFullProcessImageNameW(handle, 0, path, ref size) ||
                !Path.GetFullPath(path.ToString()).Equals(Path.GetFullPath(executable), StringComparison.OrdinalIgnoreCase))
                return false;
            var commandLine = ReadCommandLine(handle);
            if (commandLine is null) return false;
            var runningArguments = ParseCommandLine(commandLine).Skip(1).ToArray();
            if (!IsBrowserRoot(runningArguments) ||
                !requestedDirectory.Equals(
    UserDataDirectory(runningArguments, installation),
    StringComparison.OrdinalIgnoreCase))
                return false;

            var module = process.Modules.Cast<ProcessModule>().FirstOrDefault(item =>
                item.ModuleName.Equals(
    installation.ModuleName,
    StringComparison.OrdinalIgnoreCase));
            if (module is null) return false;
            // Chrome may have updated on disk. Analyze the DLL actually loaded by this session,
            // not the newest installed version's RVAs. Missing/unsupported old DLLs fail closed.
            var loadedInstallation = ChromeInstallationFinder.Find(
    executable,
    module.FileName);

            var report = AnalysisService.Analyze(loadedInstallation);
            if (!report.Success || report.Target is not { State: PatchState.Original } target) return false;
            byte? ReadByte(int rva)
            {
                if (rva < 0 || rva >= module.ModuleMemorySize) return null;
                var value = new byte[1];
                return NativeMethods.ReadProcessMemory(handle, new IntPtr(checked(module.BaseAddress.ToInt64() + rva)),
                    value, 1, out var count) && count == 1 ? value[0] : null;
            }
            if (!IsPatchSetApplied(target, ReadByte) || process.HasExited) return false;

            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(executable)!
            };
            start.ArgumentList.Add("--new-window");
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var activation = Process.Start(start);
            if (activation is null) return false;
            // The short-lived Chrome client must hand off to the same verified browser. If the
            // browser exits during dispatch, stop only our client instead of leaving a new,
            // unpatched browser behind. Never terminate the pre-existing browser.
            if (!activation.WaitForExit(5000))
            {
                if (!activation.HasExited) { activation.Kill(entireProcessTree: true); activation.WaitForExit(5000); }
                return false;
            }
            return activation.ExitCode == 0 && !process.HasExited && IsPatchSetApplied(target, ReadByte);
        }
        catch (Exception error) when (ChromeProcessScope.IsInspectionFailure(error))
        {
            return false;
        }
        finally
        {
            _ = NativeMethods.CloseHandle(handle);
        }
    }

    internal static bool IsPatchSetApplied(PatchTarget target, Func<int, byte?> readByte) =>
        target.State == PatchState.Original && ChromeDebugLauncher.GetEdits(target)
            .All(edit => readByte(edit.PatchRva) == edit.ReplacementByte);

    internal static bool IsBrowserRoot(IReadOnlyList<string> arguments) =>
        !arguments.TakeWhile(argument => argument != "--").Select(SwitchText)
            .Any(argument => argument.Equals("type", StringComparison.OrdinalIgnoreCase) ||
                argument.StartsWith("type=", StringComparison.OrdinalIgnoreCase));

    private static string SwitchText(string argument) => argument.StartsWith("--", StringComparison.Ordinal)
        ? argument[2..] : argument.StartsWith('-') || argument.StartsWith('/') ? argument[1..] : "";

    internal static string? UserDataDirectory(
    IReadOnlyList<string> arguments)
    => UserDataDirectory(arguments, null);

    internal static string? UserDataDirectory(
        IReadOnlyList<string> arguments,
        ChromeInstallation? installation)
    {
        string? directory = null;

        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];

            if (argument == "--")
                break;

            argument = SwitchText(argument);

            if (argument.StartsWith(
                "user-data-dir=",
                StringComparison.OrdinalIgnoreCase))
            {
                directory = argument["user-data-dir=".Length..];
            }
            else if (argument.Equals(
                "user-data-dir",
                StringComparison.OrdinalIgnoreCase))
            {
                directory = ++index < arguments.Count
                    ? arguments[index]
                    : "";
            }
        }

        var localAppData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData);

        if (directory is null)
        {
            directory = installation is null
                ? BrowserProviderRegistry
                    .GetById("chrome")
                    .GetDefaultUserDataDirectory()
                : installation.Provider.GetDefaultUserDataDirectory(
                    installation.ExecutablePath);
        }

        if (!Path.IsPathFullyQualified(directory))
            return null;

        try
        {
            return Path.TrimEndingDirectorySeparator(
                Path.GetFullPath(directory));
        }
        catch (Exception error) when (
            error is ArgumentException or
            NotSupportedException or
            IOException)
        {
            return null;
        }
    }

    internal static string[] ParseCommandLine(string commandLine)
    {
        var pointer = NativeMethods.CommandLineToArgvW(commandLine, out var count);
        if (pointer == IntPtr.Zero) throw NativeMethods.Error("Could not parse Chrome's command line");
        try
        {
            return Enumerable.Range(0, count).Select(index =>
                Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer, index * IntPtr.Size)) ?? "").ToArray();
        }
        finally { _ = NativeMethods.LocalFree(pointer); }
    }

    private static string? ReadCommandLine(IntPtr process)
    {
        // ProcessCommandLineInformation (60) is optional native Windows functionality. Do not
        // fall back to hardcoded PEB offsets if it is unavailable or its result is unexpected.
        _ = NativeMethods.NtQueryInformationProcess(process, 60, IntPtr.Zero, 0, out var length);
        if (length < 16 || length > 1024 * 1024) return null;
        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (NativeMethods.NtQueryInformationProcess(process, 60, buffer, length, out _) < 0) return null;
            var byteLength = (ushort)Marshal.ReadInt16(buffer);
            var text = Marshal.ReadIntPtr(buffer, IntPtr.Size == 8 ? 8 : 4);
            var offset = text.ToInt64() - buffer.ToInt64();
            if (byteLength == 0 || byteLength % 2 != 0 || byteLength > length ||
                offset < (IntPtr.Size == 8 ? 16 : 8) || offset > length - byteLength) return null;
            return Marshal.PtrToStringUni(text, byteLength / 2);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    internal static bool TryPatchUnpatchedSession(
    ChromeInstallation installation,
    IReadOnlyList<string> arguments,
    ChromeSessionInspection expectedSession)
    {
        LastPatchFailure = null;

        bool Fail(string reason)
        {
            LastPatchFailure = reason;
            return false;
        }

        if (expectedSession.State != ChromeSessionState.Unpatched ||
            expectedSession.ProcessId is not { } expectedPid)
        {
            return Fail("The expected session is not an identified unpatched browser.");
        }

        try
        {
            using var root = Process.GetProcessById(expectedPid);

            if (root.HasExited ||
                root.StartTime.ToUniversalTime().Ticks != expectedSession.StartTimeUtcTicks)
            {
                return Fail("The browser process exited or its identity changed.");
            }

            // We check the session again right before writing.
            var current = Inspect(installation, arguments);

            if (current.State != ChromeSessionState.Unpatched ||
                current.ProcessId != expectedPid ||
                current.StartTimeUtcTicks != expectedSession.StartTimeUtcTicks)
            {
                return Fail(
                    $"Session changed before patching. Current state: {current.State}. " +
                    LastInspectionFailure);
            }

            var module = root.Modules
                .Cast<ProcessModule>()
                .FirstOrDefault(item =>
                    item.ModuleName.Equals(
                        installation.ModuleName,
                        StringComparison.OrdinalIgnoreCase));

            if (module is null)
                return Fail($"Could not find {installation.ModuleName} in PID {expectedPid}.");

            if (ChromeProcessScope.ClassifyExecutable(
                installation.DllPath,
                module.FileName) != ExecutableMatch.Selected)
            {
                return Fail($"The loaded module path does not match the selected installation: {module.FileName}");
            }

            // We are analyzing specifically the DLL loaded by this instance.
            var loadedInstallation = ChromeInstallationFinder.Find(
                installation.ExecutablePath,
                module.FileName);

            var report = AnalysisService.Analyze(loadedInstallation);

            if (!report.Success ||
                report.Target is not { State: PatchState.Original } target)
            {
                return Fail("Static analysis did not approve the loaded browser DLL.");
            }

            // Protect against DLL swapping between analysis and patching.
            using var image = new FileStream(
                module.FileName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);

            ChromeDebugLauncher.VerifyImageIdentity(image, target);

            var patchedIds = ChromeDebugLauncher.PatchExistingChromeProcesses(
                target,
                root,
                module.FileName);

            if (!patchedIds.Contains(expectedPid))
            {
                return Fail(
                    $"The patch could not be verified in the main browser process PID {expectedPid}. " +
                    $"Processes patched: {string.Join(", ", patchedIds)}.");
            }

            // Verify the result by reading the memory again.
            var verification = Inspect(installation, arguments);

            if (verification.State != ChromeSessionState.Patched ||
                verification.ProcessId != expectedPid ||
                verification.StartTimeUtcTicks != expectedSession.StartTimeUtcTicks)
            {
                return Fail(
                    $"Post-patch verification failed. State: {verification.State}. " +
                    LastInspectionFailure);
            }

            return true;
        }
        catch (Exception error) when (
            ChromeProcessScope.IsInspectionFailure(error))
        {
            return Fail($"{error.GetType().Name}: {error.Message}");
        }
    }

}

