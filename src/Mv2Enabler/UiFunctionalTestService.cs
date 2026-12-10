using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mv2Enabler;

internal sealed record UiFunctionalTestResult(
    bool Success,
    uint ProcessId,
    string ExpectedExtensionId,
    string DialogTitle,
    bool FolderDialogClosed,
    byte LivePatchByte,
    IReadOnlyList<int> PatchedChromeProcessIds,
    string? ExtensionTargetTitle,
    string? ExtensionTargetUrl,
    bool RestartPersistenceVerified,
    string? RestartExtensionTargetUrl,
    string ExtensionManagerState,
    string ExtensionsPageText,
    bool TemporaryProfileRemoved,
    string Message);

internal static class UiFunctionalTestService
{
    private static readonly string[] ExtensionTargetTypes =
    [
        "background_page",
        "page",
        "service_worker",
        "worker"
    ];

    public static UiFunctionalTestResult Run(
        ChromeInstallation installation,
        PatchTarget target,
        string extensionPath,
        TimeSpan timeout)
    {
        extensionPath = Path.GetFullPath(extensionPath);
        var manifestPath = Path.Combine(extensionPath, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            throw new DirectoryNotFoundException($"No manifest.json was found in extension directory: {extensionPath}");
        }

        var expectedId = FunctionalTestService.ReadExtensionId(manifestPath);
        var temporaryRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "mv2ctl-ui-functional"));
        var profilePath = Path.GetFullPath(Path.Combine(temporaryRoot, Guid.NewGuid().ToString("N")));
        if (!profilePath.StartsWith(temporaryRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Refusing to use an unexpected UI-test profile path.");
        }

        Directory.CreateDirectory(profilePath);
        LaunchResult? launch = null;
        Process? browser = null;
        var dialogTitle = string.Empty;
        var folderDialogClosed = false;
        byte livePatchByte = 0;
        IReadOnlyList<int> patchedChromeProcessIds = [];
        DevToolsTarget? extensionTarget = null;
        DevToolsTarget? restartExtensionTarget = null;
        var extensionManagerState = string.Empty;
        var extensionsPageText = string.Empty;
        var removed = false;
        var extensionsPageUrl = installation.Provider.ExtensionsPageUrl;

        try
        {
            launch = ChromeDebugLauncher.Launch(
                installation,
                target,
                [
                    "--no-first-run",
                    "--no-default-browser-check",
                    "--lang=en-US",
                    "--force-renderer-accessibility",
                    "--remote-debugging-port=0",
                    $"--user-data-dir={profilePath}",
                    extensionsPageUrl
                ],
                timeout);
            browser = Process.GetProcessById(checked((int)launch.ProcessId));
            var port = ChromeDevTools.WaitForPort(profilePath, browser, TimeSpan.FromSeconds(10));

            var extensionsPage = WaitForExtensionsPageTarget(port, extensionsPageUrl, TimeSpan.FromSeconds(8));
            if (extensionsPage is null)
            {
                _ = ChromeDevTools.CreateTarget(port, extensionsPageUrl);
                extensionsPage = WaitForExtensionsPageTarget(port, extensionsPageUrl, TimeSpan.FromSeconds(8));
            }

            if (extensionsPage is null)
            {
                var discovered = string.Join(
                    ", ",
                    ChromeDevTools.GetTargets(port).Select(item => $"{item.Type}:{item.Url}"));
                throw new InvalidOperationException(
                    $"The extensions WebUI DevTools target ({extensionsPageUrl}) was not found. Targets: {discovered}");
            }

            livePatchByte = ChromeDebugLauncher.ReadRemoteByte(launch.ProcessId, launch.RemoteAddressValue);
            patchedChromeProcessIds = ChromeDebugLauncher.PatchExistingChromeProcesses(target, browser, launch.ModulePath);

            WindowsExtensionsPageAutomator.TriggerLoadUnpacked(browser, TimeSpan.FromSeconds(10));

            var dialog = WindowsFolderDialog.WaitForDialog(launch.ProcessId, TimeSpan.FromSeconds(8));
            if (dialog == IntPtr.Zero)
            {
                throw new TimeoutException("The Load unpacked folder dialog did not appear.");
            }

            dialogTitle = WindowsFolderDialog.GetTitle(dialog);
            folderDialogClosed = WindowsFolderDialog.SelectFolder(dialog, extensionPath);
            if (!folderDialogClosed)
            {
                throw new InvalidOperationException(
                    $"The folder dialog did not accept the exact test-extension directory: {extensionPath}");
            }

            extensionTarget = WaitForExtensionTarget(port, expectedId, TimeSpan.FromSeconds(15));
            var manifestVersionVerified = VerifyExtensionRuntime(extensionTarget);

            var initialProfileState = ReadProfileExtensionDiagnostics(profilePath, expectedId);
            extensionManagerState = JsonSerializer.Serialize(new
            {
                stage = "initial",
                extensionsPageUrl = extensionsPage.Url,
                targetType = extensionTarget?.Type,
                manifestVersionVerified,
                profile = initialProfileState
            });
            extensionsPageText = WindowsExtensionsPageAutomator.ReadPageText(browser);

            if (extensionTarget is not null && !initialProfileState.HasUnsupportedManifestReason)
            {
                StopBrowserForRestart(browser);
                browser.Dispose();
                browser = null;

                var activePortFile = Path.Combine(profilePath, "DevToolsActivePort");
                if (File.Exists(activePortFile))
                {
                    File.Delete(activePortFile);
                }

                var restartLaunch = ChromeDebugLauncher.Launch(
                    installation,
                    target,
                    [
                        "--no-first-run",
                        "--no-default-browser-check",
                        "--lang=en-US",
                        "--force-renderer-accessibility",
                        "--remote-debugging-port=0",
                        $"--user-data-dir={profilePath}",
                        extensionsPageUrl
                    ],
                    timeout);
                browser = Process.GetProcessById(checked((int)restartLaunch.ProcessId));
                var restartPort = ChromeDevTools.WaitForPort(profilePath, browser, TimeSpan.FromSeconds(10));
                _ = ChromeDebugLauncher.PatchExistingChromeProcesses(target, browser, restartLaunch.ModulePath);

                restartExtensionTarget = WaitForExtensionTarget(restartPort, expectedId, TimeSpan.FromSeconds(15));
                var restartManifestVerified = VerifyExtensionRuntime(restartExtensionTarget);
                var restartProfileState = ReadProfileExtensionDiagnostics(profilePath, expectedId);

                extensionManagerState = JsonSerializer.Serialize(new
                {
                    initial = new
                    {
                        targetType = extensionTarget.Type,
                        manifestVersionVerified,
                        profile = initialProfileState
                    },
                    restart = new
                    {
                        processId = restartLaunch.ProcessId,
                        targetType = restartExtensionTarget?.Type,
                        manifestVersionVerified = restartManifestVerified,
                        profile = restartProfileState
                    }
                });

                if (restartProfileState.HasUnsupportedManifestReason)
                {
                    restartExtensionTarget = null;
                }
            }
        }
        finally
        {
            if (browser is not null)
            {
                StopOwnedTreeAndDispose(browser);
            }

            for (var attempt = 0; attempt < 5 && Directory.Exists(profilePath); attempt++)
            {
                try
                {
                    Directory.Delete(profilePath, recursive: true);
                }
                catch (IOException) when (attempt < 4)
                {
                    Thread.Sleep(250);
                }
                catch (UnauthorizedAccessException) when (attempt < 4)
                {
                    Thread.Sleep(250);
                }
            }

            removed = !Directory.Exists(profilePath);
        }

        var success = extensionTarget is not null && restartExtensionTarget is not null;
        return new UiFunctionalTestResult(
            success,
            launch?.ProcessId ?? 0,
            expectedId,
            dialogTitle,
            folderDialogClosed,
            livePatchByte,
            patchedChromeProcessIds,
            extensionTarget?.Title,
            extensionTarget?.Url,
            restartExtensionTarget is not null,
            restartExtensionTarget?.Url,
            extensionManagerState,
            extensionsPageText,
            removed,
            success
                ? "Browser loaded the exact MV2 test extension via UI Automation, executed its MV2 background page without DISABLE_UNSUPPORTED_MANIFEST_VERSION, and preserved it after a full browser restart."
                : extensionTarget is null
                    ? "The folder dialog completed, but the expected MV2 extension target did not appear."
                    : "The MV2 extension loaded initially, but did not remain active with a running background target after restarting the same profile.");
    }

    private static DevToolsTarget? WaitForExtensionsPageTarget(int port, string expectedUrl, TimeSpan timeout)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < timeout)
        {
            var targets = ChromeDevTools.GetTargets(port);
            var match = targets.FirstOrDefault(item =>
                item.Url is not null &&
                (item.Url.StartsWith(expectedUrl, StringComparison.OrdinalIgnoreCase) ||
                 item.Url.StartsWith("chrome://extensions", StringComparison.OrdinalIgnoreCase) ||
                 item.Url.StartsWith("browser://extensions", StringComparison.OrdinalIgnoreCase)));
            if (match is not null)
            {
                return match;
            }

            Thread.Sleep(150);
        }

        return null;
    }

    internal static DevToolsTarget? SelectExtensionTarget(
        IEnumerable<DevToolsTarget> targets,
        string expectedExtensionId)
    {
        var matching = targets
            .Where(item =>
                item.Url is not null &&
                Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) &&
                string.Equals(uri.Scheme, "chrome-extension", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(uri.Host, expectedExtensionId, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        foreach (var preferredType in ExtensionTargetTypes)
        {
            var typed = matching.FirstOrDefault(item =>
                string.Equals(item.Type, preferredType, StringComparison.OrdinalIgnoreCase));
            if (typed is not null)
            {
                return typed;
            }
        }

        return matching.FirstOrDefault();
    }

    private static DevToolsTarget? WaitForExtensionTarget(int port, string expectedExtensionId, TimeSpan timeout)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < timeout)
        {
            var match = SelectExtensionTarget(ChromeDevTools.GetTargets(port), expectedExtensionId);
            if (match is not null)
            {
                return match;
            }

            Thread.Sleep(200);
        }

        return null;
    }

    private static bool VerifyExtensionRuntime(DevToolsTarget? target)
    {
        if (target?.WebSocketDebuggerUrl is null)
        {
            return false;
        }

        try
        {
            var response = ChromeDevTools.EvaluateOnExtensionTarget(
                target,
                "chrome.runtime?.getManifest?.().manifest_version ?? 0");
            return response.TryGetProperty("result", out var result) &&
                   result.TryGetProperty("result", out var inner) &&
                   inner.TryGetProperty("value", out var value) &&
                   value.ValueKind == JsonValueKind.Number &&
                   value.GetInt32() == 2;
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal sealed record ProfileExtensionDiagnostics(
        bool FoundInPreferences,
        string SourceFile,
        int? State,
        IReadOnlyList<int> DisableReasons,
        bool HasUnsupportedManifestReason);

    internal static ProfileExtensionDiagnostics ReadProfileExtensionDiagnostics(
        string profilePath,
        string extensionId)
    {
        var defaultDir = Path.Combine(profilePath, "Default");
        foreach (var fileName in new[] { "Secure Preferences", "Preferences" })
        {
            var filePath = Path.Combine(defaultDir, fileName);
            if (!File.Exists(filePath))
            {
                continue;
            }

            try
            {
                using var stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                var root = JsonNode.Parse(stream)?.AsObject();
                if (root?["extensions"]?["settings"]?[extensionId] is not JsonObject ext)
                {
                    continue;
                }

                int? state = ext["state"] is JsonValue stateVal && stateVal.TryGetValue<int>(out var s) ? s : null;
                var reasons = new List<int>();
                var disableNode = ext["disable_reasons"];
                if (disableNode is JsonArray arr)
                {
                    foreach (var item in arr)
                    {
                        if (item is JsonValue v && v.TryGetValue<int>(out var r))
                        {
                            reasons.Add(r);
                        }
                    }
                }
                else if (disableNode is JsonValue maskVal && maskVal.TryGetValue<int>(out var mask))
                {
                    if ((mask & ChromeProfileRepair.UnsupportedManifestVersionReason) != 0)
                    {
                        reasons.Add(ChromeProfileRepair.UnsupportedManifestVersionReason);
                    }
                    else if (mask != 0)
                    {
                        reasons.Add(mask);
                    }
                }

                var hasUnsupported = reasons.Contains(ChromeProfileRepair.UnsupportedManifestVersionReason);
                return new ProfileExtensionDiagnostics(true, fileName, state, reasons, hasUnsupported);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                // File may be mid-flush; try next candidate.
            }
        }

        return new ProfileExtensionDiagnostics(false, "none", null, [], false);
    }

    private static void StopBrowserForRestart(Process browser)
    {
        using var owned = ChromeProcessScope.CaptureOwnedTree(browser);
        if (!browser.HasExited)
        {
            _ = browser.CloseMainWindow();
            if (!browser.WaitForExit(8000))
            {
                browser.Kill(entireProcessTree: true);
                browser.WaitForExit(5000);
            }
        }

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var helpers = owned.Processes.Where(p => !p.HasExited).ToArray();
            if (helpers.Length == 0)
            {
                break;
            }

            foreach (var helper in helpers)
            {
                try
                {
                    if (!helper.HasExited)
                    {
                        helper.Kill(entireProcessTree: true);
                        helper.WaitForExit(1000);
                    }
                }
                catch (InvalidOperationException)
                {
                    // Helper exited during cleanup.
                }
            }

            Thread.Sleep(250);
        }
    }

    private static void StopOwnedTreeAndDispose(Process browser)
    {
        try
        {
            using var owned = ChromeProcessScope.CaptureOwnedTree(browser);
            if (!browser.HasExited)
            {
                browser.Kill(entireProcessTree: true);
                browser.WaitForExit(5000);
            }

            foreach (var helper in owned.Processes)
            {
                try
                {
                    if (!helper.HasExited)
                    {
                        helper.Kill(entireProcessTree: true);
                        helper.WaitForExit(1000);
                    }
                }
                catch (InvalidOperationException)
                {
                    // Helper exited during cleanup.
                }
            }
        }
        catch (InvalidOperationException)
        {
            // Root already exited.
        }
        finally
        {
            browser.Dispose();
        }
    }
}