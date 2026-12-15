using System.Diagnostics;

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
    BlockingCheck? InitialBlocking,
    BlockingCheck? RestartBlocking,
    string Message);

internal static class UiFunctionalTestService
{
    public static UiFunctionalTestResult Run(
        ChromeInstallation installation,
        PatchTarget target,
        string extensionPath,
        TimeSpan timeout,
        bool verifyBlocking = false)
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
        BlockingCheck? initialBlocking = null;
        BlockingCheck? restartBlocking = null;
        try
        {
            launch = ChromeDebugLauncher.Launch(
                installation,
                target,
                [
                    "--no-first-run",
                    "--no-default-browser-check",
                    "--remote-debugging-port=0",
                    $"--user-data-dir={profilePath}",
                    "chrome://extensions/"
                ],
                timeout);

            browser = Process.GetProcessById(checked((int)launch.ProcessId));
            var port = ChromeDevTools.WaitForPort(profilePath, browser, TimeSpan.FromSeconds(10));
            DevToolsTarget? extensionsPage = null;
            var lastTargets = ChromeDevTools.GetTargets(port);
            var initialPage = lastTargets.FirstOrDefault(item =>
                string.Equals(item.Type, "page", StringComparison.OrdinalIgnoreCase) &&
                item.WebSocketDebuggerUrl is not null);
            if (initialPage?.WebSocketDebuggerUrl is not null &&
                !lastTargets.Any(item => item.Url == "chrome://extensions/"))
            {
                ChromeDevTools.Navigate(initialPage.WebSocketDebuggerUrl, "chrome://extensions/");
            }

            var pageDeadline = Stopwatch.StartNew();
            while (pageDeadline.Elapsed < TimeSpan.FromSeconds(10) && extensionsPage is null)
            {
                lastTargets = ChromeDevTools.GetTargets(port);
                extensionsPage = lastTargets
                    .FirstOrDefault(item => item.Url?.StartsWith("chrome://extensions", StringComparison.OrdinalIgnoreCase) == true);
                if (extensionsPage is null)
                {
                    Thread.Sleep(100);
                }
            }

            if (extensionsPage?.WebSocketDebuggerUrl is null)
            {
                var discovered = string.Join(", ", lastTargets.Select(item => $"{item.Type}:{item.Url}"));
                throw new InvalidOperationException($"The chrome://extensions DevTools target was not found. Targets: {discovered}");
            }

            ChromeDevTools.TriggerLoadUnpacked(extensionsPage.WebSocketDebuggerUrl);
            livePatchByte = ChromeDebugLauncher.ReadRemoteByte(launch.ProcessId, launch.RemoteAddressValue);
            patchedChromeProcessIds = ChromeDebugLauncher.PatchExistingChromeProcesses(target, browser, launch.ModulePath);
            var dialog = WindowsFolderDialog.WaitForDialog(launch.ProcessId, TimeSpan.FromSeconds(8));
            if (dialog == IntPtr.Zero)
            {
                throw new TimeoutException("The Load unpacked folder dialog did not appear.");
            }

            dialogTitle = WindowsFolderDialog.GetTitle(dialog);
            folderDialogClosed = WindowsFolderDialog.SelectFolder(dialog, extensionPath);
            if (!folderDialogClosed)
                throw new InvalidOperationException($"The folder dialog did not accept the exact test-extension directory: {extensionPath}");

            Thread.Sleep(1500);
            var extensionInfoResponse = ChromeDevTools.Evaluate(
                extensionsPage.WebSocketDebuggerUrl,
                "new Promise(resolve => chrome.developerPrivate.getExtensionsInfo({includeDisabled:true,includeTerminated:true}, items => resolve(items.map(item => ({id:item.id,name:item.name,state:item.state,disableReasons:item.disableReasons,runtimeErrorCount:item.runtimeErrors?.length || 0,manifestErrorCount:item.manifestErrors?.length || 0})))));"
            );
            extensionManagerState = extensionInfoResponse.GetRawText();
            var pageTextResponse = ChromeDevTools.Evaluate(
                extensionsPage.WebSocketDebuggerUrl,
                "(() => { const out=[]; const walk=n=>{if(n instanceof ShadowRoot){for(const c of n.children)walk(c);return;} if(n instanceof HTMLElement){const own=[...n.childNodes].filter(x=>x.nodeType===3).map(x=>x.textContent.trim()).filter(Boolean).join(' ');if(own)out.push(own);if(n.shadowRoot)walk(n.shadowRoot);for(const c of n.children)walk(c);}};walk(document.body);return [...new Set(out)].join(' | ');})()"
            );
            extensionsPageText = pageTextResponse.GetRawText();

            extensionTarget = WaitForBackground(port, expectedId, verifyBlocking);
            if (extensionTarget is not null)
            {
                if (verifyBlocking)
                    initialBlocking = BlockingCheck.RunAsync(port, extensionTarget).GetAwaiter().GetResult();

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
                        "--remote-debugging-port=0",
                        $"--user-data-dir={profilePath}",
                        "chrome://extensions/"
                    ],
                    timeout);
                browser = Process.GetProcessById(checked((int)restartLaunch.ProcessId));
                var restartPort = ChromeDevTools.WaitForPort(profilePath, browser, TimeSpan.FromSeconds(10));
                restartExtensionTarget = WaitForBackground(restartPort, expectedId, verifyBlocking);
                if (verifyBlocking && restartExtensionTarget is not null)
                    restartBlocking = BlockingCheck.RunAsync(restartPort, restartExtensionTarget).GetAwaiter().GetResult();
            }
        }
        finally
        {
            if (browser is not null)
            {
                try
                {
                    if (!browser.HasExited)
                    {
                        browser.Kill(entireProcessTree: true);
                        browser.WaitForExit(5000);
                    }
                }
                catch (InvalidOperationException)
                {
                    // The process exited during cleanup.
                }
                finally
                {
                    browser.Dispose();
                }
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

        var success = extensionTarget is not null && restartExtensionTarget is not null &&
            (!verifyBlocking || (initialBlocking?.Passed == true && restartBlocking?.Passed == true));
        return new UiFunctionalTestResult(
            success,
            launch.ProcessId,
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
            initialBlocking,
            restartBlocking,
            success
                ? verifyBlocking ? "The MV2 extension blocked only the test request before and after a full restart."
                    : "Chrome loaded the exact MV2 test extension, then preserved and restarted its background page after a full browser restart."
                : restartExtensionTarget is not null ? "The background page persisted, but request blocking was not verified in both sessions."
                : extensionTarget is null
                    ? "The expected MV2 background page did not become ready after installation."
                    : "The MV2 background page did not become ready after restarting the same profile.");
    }

    internal static DevToolsTarget? SelectBackground(IEnumerable<DevToolsTarget> targets, string expectedId) =>
        targets.FirstOrDefault(item => item.Type == "background_page" &&
            Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) &&
            uri.Scheme == "chrome-extension" && uri.Host.Equals(expectedId, StringComparison.OrdinalIgnoreCase));

    private static DevToolsTarget? WaitForBackground(int port, string expectedId, bool verifyBlocking)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(12))
        {
            var match = SelectBackground(ChromeDevTools.GetTargets(port), expectedId);
            if (match?.WebSocketDebuggerUrl is { } socket)
            {
                // Chrome can publish the target before its initial context is replaced.
                // Re-resolve it only for this read-only readiness probe, never replay a click/request.
                try
                {
                    var expression = "globalThis.chrome?.runtime?.getManifest?.().manifest_version === 2" +
                        (verifyBlocking ? " && globalThis.mv2BlockingReady === true" : "");
                    var response = ChromeDevTools.Evaluate(socket, expression);
                    if (response.GetProperty("result").GetProperty("result").GetProperty("value").GetBoolean())
                        return match;
                }
                catch (DevToolsContextLostException) { }
                catch (System.Net.WebSockets.WebSocketException) { }
            }
            Thread.Sleep(200);
        }
        return null;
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

        // Retain only the tree captured before closing our root. Another browser
        // or a concurrently started user session must never be cleanup targets.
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
                    // The helper exited during cleanup.
                }
            }

            Thread.Sleep(250);
        }
    }
}
