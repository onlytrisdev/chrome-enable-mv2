[CmdletBinding()]
param(
    [string]$LauncherPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\win-x64-gui\ChromeMv2Launcher.exe'),
    [string]$UpdateFixturePath = '',
    [switch]$ProfilesOnly,
    [switch]$WithForeignBrowser
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$launcher = (Get-Item -LiteralPath $LauncherPath -ErrorAction Stop).FullName
if (Get-Process -Name chrome, ChromeMv2Launcher -ErrorAction SilentlyContinue)
{
    throw 'Close Chrome and Chrome MV2 Launcher before running the GUI integration test.'
}

$temporaryBase = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath()).TrimEnd('\') + '\'
$testRoot = Join-Path $temporaryBase ('mv2gui-test-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
$guiProcesses = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$foreignBrowser = $null
$chromePath = @(
    (Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'),
    (Join-Path ${env:ProgramFiles(x86)} 'Google\Chrome\Application\chrome.exe'),
    (Join-Path $env:LOCALAPPDATA 'Google\Chrome\Application\chrome.exe')
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $chromePath) { throw 'No default Chrome installation was found.' }
$settingsPath = Join-Path $env:LOCALAPPDATA 'ChromeMv2Launcher\restart-unpatched.txt'
$hadSettings = Test-Path -LiteralPath $settingsPath
$settingsBackup = if ($hadSettings) { [System.IO.File]::ReadAllBytes($settingsPath) } else { $null }
$languagePath = Join-Path $env:LOCALAPPDATA 'ChromeMv2Launcher\language.txt'
$hadLanguage = Test-Path -LiteralPath $languagePath
$languageBackup = if ($hadLanguage) { [System.IO.File]::ReadAllBytes($languagePath) } else { $null }
New-Item -ItemType Directory -Path (Split-Path -Parent $settingsPath) -Force | Out-Null
[System.IO.File]::WriteAllText($settingsPath, 'disabled')

function Start-TestGui([string]$Mode, [string]$Profile, [string]$Url = 'about:blank', [string]$DirectoryName = '')
{
    $arguments = @('--', ('--user-data-dir="' + $Profile + '"'),
        '--remote-debugging-port=0', '--no-first-run', '--no-default-browser-check', $Url)
    if ($DirectoryName) { $arguments += '--profile-directory="' + $DirectoryName + '"' }
    if ($Mode -eq 'auto') { $arguments = @('--auto-launch') + $arguments }
    if ($Mode -eq 'show-ui') { $arguments = @('--show-ui') + $arguments }
    if ($Mode -eq 'direct') { $arguments = $arguments[1..($arguments.Count - 1)] }
    $gui = Start-Process -FilePath $launcher -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $guiProcesses.Add($gui)
    return $gui
}

function Find-Control([int]$ProcessId, [string]$AutomationId)
{
    $processCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $ProcessId)
    $idCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $AutomationId)
    $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Children, $processCondition)
    foreach ($window in $windows)
    {
        $control = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $idCondition)
        if ($null -ne $control) { return $control }
    }
    return $null
}

function Select-TestChoice([System.Diagnostics.Process]$Gui, $combo, [string]$Name)
{
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    $choice = $null
    do {
        $byName = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Name)
        $byPid = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $Gui.Id)
        $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
            [System.Windows.Automation.TreeScope]::Children, $byPid)
        foreach ($window in $windows) {
            $choice = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
            if ($choice) { break }
        }
        if (!$choice) { Start-Sleep -Milliseconds 100 }
    } while (!$choice -and $timer.Elapsed.TotalSeconds -lt 10)
    if (!$choice) { throw "Choice not found: $Name" }
    $choice.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function Assert-ControlText([System.Diagnostics.Process]$Gui, [string]$AutomationId, [string]$Expected)
{
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 12)
    {
        if ($Gui.HasExited) { throw "Launcher exited while verifying $AutomationId." }
        $control = Find-Control $Gui.Id $AutomationId
        if ($control -and $control.Current.Name.Contains($Expected)) { return }
        Start-Sleep -Milliseconds 100
    }
    throw "Expected '$Expected' in $AutomationId; got '$($control.Current.Name)'."
}

function Invoke-TestButton([System.Diagnostics.Process]$Gui, [string]$AutomationId)
{
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 20)
    {
        if ($Gui.HasExited) { throw "GUI exited before $AutomationId could be invoked." }
        $button = Find-Control $Gui.Id $AutomationId
        if ($null -ne $button -and $button.Current.IsEnabled)
        {
            $pattern = $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
            $pattern.Invoke()
            return
        }
        Start-Sleep -Milliseconds 100
    }
    throw "Timed out waiting for the enabled $AutomationId button."
}

function Set-RestartToggle([System.Diagnostics.Process]$Gui)
{
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 20)
    {
        $toggle = Find-Control $Gui.Id 'RestartUnpatchedCheckBox'
        if ($null -ne $toggle -and $toggle.Current.IsEnabled)
        {
            $pattern = $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
            if ($pattern.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::Off) { throw 'Restart option was not off by default.' }
            $pattern.Toggle()
            return
        }
        Start-Sleep -Milliseconds 100
    }
    throw 'Restart toggle did not become available.'
}

function Wait-TestControl([System.Diagnostics.Process]$Gui, [string]$AutomationId)
{
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 20)
    {
        if ($Gui.HasExited) { throw "GUI exited before displaying $AutomationId." }
        if (Find-Control $Gui.Id $AutomationId) { return }
        Start-Sleep -Milliseconds 100
    }
    throw "Timed out waiting for $AutomationId."
}

function Assert-GuiExited([System.Diagnostics.Process]$Gui)
{
    if (-not $Gui.WaitForExit(20000)) { throw "Launcher PID $($Gui.Id) did not exit after launch." }
    if ($Gui.ExitCode -ne 0) { throw "Launcher exited with code $($Gui.ExitCode)." }
}

function Assert-WindowlessExit([System.Diagnostics.Process]$Gui)
{
    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $Gui.Id)
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while (-not $Gui.HasExited -and $timer.Elapsed.TotalSeconds -lt 20)
    {
        $windows = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
            [System.Windows.Automation.TreeScope]::Children, $condition)
        if ($windows.Count -ne 0) { throw 'The reuse path unexpectedly displayed a patcher window.' }
        Start-Sleep -Milliseconds 50
    }
    Assert-GuiExited $Gui
}

function Assert-PageOpened([string]$Profile, [string]$Url)
{
    $port = [int](Get-Content -LiteralPath (Join-Path $Profile 'DevToolsActivePort') -TotalCount 1)
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 10)
    {
        $pages = Invoke-RestMethod -Uri "http://127.0.0.1:$port/json/list" -TimeoutSec 2
        if ($pages | Where-Object { $_.type -eq 'page' -and $_.url -eq $Url }) { return }
        Start-Sleep -Milliseconds 100
    }
    throw "The requested URL was not opened in the existing session: $Url"
}

function Assert-CloseChromeError([System.Diagnostics.Process]$Gui)
{
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 15)
    {
        if ($Gui.HasExited) { throw 'GUI closed instead of displaying the Chrome-already-running error.' }
        $bar = Find-Control $Gui.Id 'ResultInfoBar'
        if ($null -ne $bar)
        {
            $text = $bar.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
            if (($text -join ' ') -match 'đóng hoàn toàn|Close every Chrome|完全关闭|Закройте все окна Chrome') { return }
        }
        Start-Sleep -Milliseconds 100
    }
    throw 'The expected Chrome-already-running error was not displayed.'
}

function Assert-BrowserAlive([string]$Profile)
{
    $portFile = Join-Path $Profile 'DevToolsActivePort'
    $lastError = 'DevToolsActivePort was not created.'
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 10)
    {
        if (Test-Path -LiteralPath $portFile)
        {
            try
            {
                $port = [int](Get-Content -LiteralPath $portFile -TotalCount 1)
                $version = Invoke-RestMethod -Uri "http://127.0.0.1:$port/json/version" -TimeoutSec 2
                if ($version.Browser)
                {
                    return $version.Browser
                }
                $lastError = 'The version endpoint returned no Browser value.'
            }
            catch { $lastError = $_.Exception.Message }
        }
        Start-Sleep -Milliseconds 100
    }
    $processes = @(Get-CimInstance Win32_Process -Filter "Name='chrome.exe'" | Where-Object {
        $_.CommandLine -and $_.CommandLine.Contains($Profile, [System.StringComparison]::OrdinalIgnoreCase)
    })
    throw "Chrome did not remain available after the launcher exited. Profile: $Profile; matching processes: $($processes.Count); last endpoint error: $lastError"
}

function Get-TestBrowsers
{
    Get-CimInstance Win32_Process -Filter "Name='chrome.exe'" | Where-Object {
        $_.ExecutablePath -and $_.ExecutablePath.Equals($chromePath, [System.StringComparison]::OrdinalIgnoreCase) -and
        $_.CommandLine -and $_.CommandLine.Contains($testRoot, [System.StringComparison]::OrdinalIgnoreCase) -and
        -not $_.CommandLine.Contains('--type=', [System.StringComparison]::OrdinalIgnoreCase)
    }
}

function Stop-TestBrowsers
{
    $testBrowsers = Get-TestBrowsers
    foreach ($browser in $testBrowsers)
    {
        $process = Get-Process -Id $browser.ProcessId -ErrorAction SilentlyContinue
        if ($null -ne $process)
        {
            try { $process.Kill($true); [void]$process.WaitForExit(5000) }
            finally { $process.Dispose() }
        }
    }
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while ((Get-TestBrowsers) -and $timer.Elapsed.TotalSeconds -lt 5)
    {
        Start-Sleep -Milliseconds 100
    }
    if ($null -ne $foreignBrowser -and $foreignBrowser.HasExited)
    { throw 'The unrelated chrome.exe fixture was terminated during the GUI test.' }
}

try
{
    if ($WithForeignBrowser)
    {
        $foreignDirectory = Join-Path $testRoot 'foreign browser'
        New-Item -ItemType Directory -Path $foreignDirectory | Out-Null
        $foreignExecutable = Join-Path $foreignDirectory 'chrome.exe'
        Copy-Item -LiteralPath (Join-Path $env:SystemRoot 'System32\ping.exe') -Destination $foreignExecutable
        $foreignBrowser = Start-Process -FilePath $foreignExecutable -ArgumentList @('-n', '600', '127.0.0.1') `
            -WindowStyle Hidden -RedirectStandardOutput (Join-Path $foreignDirectory 'fixture.log') -PassThru
        if ($foreignBrowser.WaitForExit(100)) { throw 'The foreign browser-name fixture exited early.' }
    }
    # Select a real directory via UI Automation. Keep both the source and launched profile in the test root.
    $profileRoot = Join-Path $testRoot 'picker with spaces'
    $picked = Join-Path $profileRoot 'Profile 2'
    New-Item -ItemType Directory -Path $picked, (Join-Path $profileRoot 'Default') | Out-Null
    $otherPrefs = Join-Path $profileRoot 'Default\Preferences'
    [IO.File]::WriteAllText($otherPrefs, '{}')
    [IO.File]::WriteAllText((Join-Path $picked 'Preferences'),
        '{"extensions":{"settings":{"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa":{"manifest":{"manifest_version":2,"name":"Picker fixture"},"disable_reasons":[8388608,2]}}}}')
    [IO.File]::WriteAllText($languagePath, 'en')
    $pickerGui = Start-TestGui 'show-ui' $profileRoot 'data:text/html,mv2-picker'
    Wait-TestControl $pickerGui 'ProfileExpander'
    $panel = Find-Control $pickerGui.Id 'ProfileExpander'
    $panel.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Wait-TestControl $pickerGui 'ProfilePicker'
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $combo = Find-Control $pickerGui.Id 'ProfilePicker'
        if ($combo -and $combo.Current.IsEnabled) { break }
        Start-Sleep -Milliseconds 100
    } while ($timer.Elapsed.TotalSeconds -lt 15)
    if (!$combo -or !$combo.Current.IsEnabled) { throw 'The profile picker did not finish loading.' }
    Select-TestChoice $pickerGui $combo 'Profile 2'
    Assert-ControlText $pickerGui 'ProfileSummary' 'Profiles: 1 · Recorded MV2 entries: 1'
    Select-TestChoice $pickerGui (Find-Control $pickerGui.Id 'LanguageComboBox') 'Русский'
    Assert-ControlText $pickerGui 'ProfileSummary' 'Профилей: 1 · Записей MV2: 1'
    Assert-ControlText $pickerGui 'CopyReportButton' 'Копировать отчёт'
    Assert-ControlText $pickerGui 'ProfileHint' 'только к выбранному профилю'
    Assert-ControlText $pickerGui 'HeroTitleText' 'Поддержка Manifest V2'
    if ([IO.File]::ReadAllText($languagePath).Trim() -ne 'ru') { throw 'Russian was not persisted.' }
    Write-Host 'PASS: live English to Russian switch translates profile diagnostics and saves ru.'
    Invoke-TestButton $pickerGui 'ScanProfilesButton'
    Assert-ControlText $pickerGui 'ProfileSummary' 'Профилей: 1 · Записей MV2: 1'
    $selected = Find-Control $pickerGui.Id 'ProfileSelectionText'
    if (!$selected -or $selected.Current.Name -ne 'Profile 2') { throw 'Profile selection did not survive rescan.' }
    if ([IO.File]::ReadAllText($otherPrefs) -ne '{}') { throw 'A profile scan mutated the other profile.' }
    Invoke-TestButton $pickerGui 'OpenChromeButton'
    Assert-GuiExited $pickerGui
    [void](Assert-BrowserAlive $profileRoot)
    Assert-PageOpened $profileRoot 'data:text/html,mv2-picker'
    $roots = @(Get-TestBrowsers)
    if ($roots.Count -ne 1 -or $roots[0].CommandLine -notmatch 'profile-directory="?Profile 2') {
        throw 'Open normally did not forward the selected profile to the Chrome root.'
    }
    Stop-TestBrowsers
    Write-Host 'PASS: profile selection survives rescan; normal launch preserves profile, custom root and URL.'
    $savedGui = Start-TestGui 'show-ui' $profileRoot
    Assert-ControlText $savedGui 'HeroTitleText' 'Поддержка Manifest V2'
    Assert-ControlText $savedGui 'CheckUpdateButton' 'Проверить обновления'
    $savedGui.Kill(); [void]$savedGui.WaitForExit(5000)
    Write-Host 'PASS: launcher restores Russian on the next startup.'
    $isolated = Join-Path $testRoot 'explicit profile'
    $sibling = Join-Path $isolated 'Profile 9'
    New-Item -ItemType Directory -Path $sibling | Out-Null
    $sentinel = Join-Path $sibling 'Secure Preferences'
    [IO.File]::WriteAllText($sentinel, 'invalid sibling must never be parsed')
    $explicitGui = Start-TestGui 'auto' $isolated 'data:text/html,mv2-explicit' 'Profile 2'
    Assert-GuiExited $explicitGui
    [void](Assert-BrowserAlive $isolated)
    Assert-PageOpened $isolated 'data:text/html,mv2-explicit'
    if (!(Test-Path -LiteralPath (Join-Path $isolated 'Profile 2')) -or
        [IO.File]::ReadAllText($sentinel) -ne 'invalid sibling must never be parsed') {
        throw 'The explicit launch did not isolate profile recovery.'
    }
    $reuseGui = Start-TestGui 'auto' $isolated 'data:text/html,mv2-profile-reuse' 'Profile 2'
    Assert-WindowlessExit $reuseGui
    Assert-PageOpened $isolated 'data:text/html,mv2-profile-reuse'
    Stop-TestBrowsers
    Write-Host 'PASS: profile auto-launch ignores malformed siblings and reuses the session with the requested URL.'
    if ($ProfilesOnly) { return }

    $autoProfile = Join-Path $testRoot 'auto with spaces'
    $autoGui = Start-TestGui 'auto' $autoProfile
    Assert-GuiExited $autoGui
    $browserVersion = Assert-BrowserAlive $autoProfile
    Write-Host "PASS: shortcut launch exits the GUI while $browserVersion remains alive."

    $rootBefore = @(Get-CimInstance Win32_Process -Filter "Name='chrome.exe'" | Where-Object {
        $_.CommandLine -and $_.CommandLine.Contains($autoProfile) -and -not $_.CommandLine.Contains('--type=')
    }).ProcessId
    foreach ($mode in @('auto', 'direct'))
    {
        $url = 'data:text/html,mv2-reuse-' + $mode
        $reuse = Start-TestGui $mode $autoProfile $url
        Assert-WindowlessExit $reuse
        [void](Assert-BrowserAlive $autoProfile)
        Assert-PageOpened $autoProfile $url
        $rootAfter = @(Get-CimInstance Win32_Process -Filter "Name='chrome.exe'" | Where-Object {
            $_.CommandLine -and $_.CommandLine.Contains($autoProfile) -and -not $_.CommandLine.Contains('--type=')
        }).ProcessId
        if (@($rootBefore).Count -ne 1 -or @($rootAfter).Count -ne 1 -or $rootBefore -ne $rootAfter)
        {
            throw 'Session reuse did not preserve the original browser root process.'
        }
        Write-Host "PASS: $mode invocation forwards the URL to the same patched browser without showing GUI."
    }

    $settings = Start-TestGui 'show-ui' $autoProfile
    $timer = [System.Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 15 -and -not (Find-Control $settings.Id 'OpenChromeButton'))
    {
        if ($settings.HasExited) { throw '--show-ui exited instead of showing settings.' }
        Start-Sleep -Milliseconds 100
    }
    if (-not (Find-Control $settings.Id 'OpenChromeButton')) { throw '--show-ui did not display the GUI.' }
    $settings.Kill(); [void]$settings.WaitForExit(5000)
    Write-Host 'PASS: --show-ui keeps settings accessible while patched Chrome is running.'

    foreach ($language in @(@('vi', 'cache đã xác minh'), @('en', 'verified cache'), @('zh-CN', '缓存已验证'), @('ru-RU', 'кэш проверен')))
    {
        [System.IO.File]::WriteAllText($languagePath, $language[0])
        $localized = Start-TestGui 'show-ui' $autoProfile
        $timer = [System.Diagnostics.Stopwatch]::StartNew()
        $matched = $false
        while ($timer.Elapsed.TotalSeconds -lt 20)
        {
            if ($localized.HasExited) { throw 'GUI exited during cache/localization verification.' }
            $status = Find-Control $localized.Id 'AnalysisStatusText'
            if ($null -ne $status -and $status.Current.Name.Contains($language[1], [System.StringComparison]::OrdinalIgnoreCase))
            { $matched = $true; break }
            Start-Sleep -Milliseconds 100
        }
        if (-not $matched) { throw "GUI did not display verified-cache status in $($language[0])." }
        $localized.Kill(); [void]$localized.WaitForExit(5000)
        Write-Host "PASS: verified-cache status is displayed in $($language[0])."
    }

    if ($UpdateFixturePath)
    {
        $releaseLauncher = $launcher
        try
        {
            $launcher = (Get-Item -LiteralPath $UpdateFixturePath).FullName
            $updateGui = Start-TestGui 'auto' $autoProfile 'data:text/html,should-wait-for-update'
            Wait-TestControl $updateGui 'InstallUpdateButton'
            $installButton = Find-Control $updateGui.Id 'InstallUpdateButton'
            if ($installButton.Current.IsOffscreen) { throw 'The detected update button was not displayed.' }
            [void](Assert-BrowserAlive $autoProfile)
            $port = [int](Get-Content -LiteralPath (Join-Path $autoProfile 'DevToolsActivePort') -TotalCount 1)
            $pages = Invoke-RestMethod -Uri "http://127.0.0.1:$port/json/list" -TimeoutSec 2
            if ($pages | Where-Object url -eq 'data:text/html,should-wait-for-update')
            { throw 'The startup update was bypassed by windowless browser reuse.' }
            $updateGui.Kill(); [void]$updateGui.WaitForExit(5000)
            Write-Host 'PASS: a newer release displays Install update before patched-browser reuse.'
        }
        finally { $launcher = $releaseLauncher }
    }

    $errorProfile = Join-Path $testRoot 'error'
    $errorGui = Start-TestGui 'auto' $errorProfile
    Assert-CloseChromeError $errorGui
    if (Test-Path -LiteralPath $errorProfile) { throw 'The failed launch unexpectedly created a browser profile.' }
    Write-Host 'PASS: failed launch keeps the GUI open and displays the close-Chrome error.'
    $errorGui.Kill(); [void]$errorGui.WaitForExit(5000)
    Stop-TestBrowsers

    foreach ($mode in @('manual', 'normal'))
    {
        $profile = Join-Path $testRoot $mode
        $gui = Start-TestGui $mode $profile
        $buttonId = if ($mode -eq 'manual') { 'LaunchButton' } else { 'OpenChromeButton' }
        Invoke-TestButton $gui $buttonId
        Assert-GuiExited $gui
        [void](Assert-BrowserAlive $profile)
        Write-Host "PASS: $mode launch exits the GUI and preserves the browser."
        if ($mode -eq 'normal')
        {
            $unpatched = Start-TestGui 'auto' $profile
            Assert-CloseChromeError $unpatched
            [void](Assert-BrowserAlive $profile)
            Set-RestartToggle $unpatched
            $unpatched.Kill(); [void]$unpatched.WaitForExit(5000)
            Write-Host 'PASS: ordinary unpatched Chrome with the same profile is not silently reused.'

            $rootBeforeRestart = @(Get-CimInstance Win32_Process -Filter "Name='chrome.exe'" | Where-Object {
                $_.CommandLine -and $_.CommandLine.Contains($profile) -and -not $_.CommandLine.Contains('--type=')
            }).ProcessId
            $cancel = Start-TestGui 'auto' $profile
            Assert-ControlText $cancel 'CloseButton' 'Отмена'
            Assert-ControlText $cancel 'PrimaryButton' 'Закрыть и перезапустить'
            Invoke-TestButton $cancel 'CloseButton'
            Start-Sleep -Milliseconds 300
            if ($cancel.HasExited -or -not (Get-Process -Id $rootBeforeRestart -ErrorAction SilentlyContinue))
            { throw 'Cancelling restart did not preserve the original browser and GUI.' }
            [void](Assert-BrowserAlive $profile)
            $cancel.Kill(); [void]$cancel.WaitForExit(5000)
            Write-Host 'PASS: persisted opt-in shows confirmation; Cancel preserves the browser.'

            $restart = Start-TestGui 'auto' $profile
            Invoke-TestButton $restart 'PrimaryButton'
            Assert-GuiExited $restart
            [void](Assert-BrowserAlive $profile)
            if (Get-Process -Id $rootBeforeRestart -ErrorAction SilentlyContinue) { throw 'Restart did not replace the old browser root.' }
            $reuseAfterRestart = Start-TestGui 'direct' $profile 'data:text/html,mv2-restarted-and-patched'
            Assert-WindowlessExit $reuseAfterRestart
            Assert-PageOpened $profile 'data:text/html,mv2-restarted-and-patched'
            Write-Host 'PASS: consent closes unpatched Chrome, launches a new patched session, and preserves windowless reuse.'
        }
        Stop-TestBrowsers
    }

    $forceProfile = Join-Path $testRoot 'force'
    $background = Start-Process -FilePath $chromePath -WindowStyle Hidden -PassThru -ArgumentList @(
        '--headless=new', '--no-first-run', '--no-default-browser-check', '--remote-debugging-port=0',
        ('--user-data-dir="' + $forceProfile + '"'), 'about:blank')
    [void](Assert-BrowserAlive $forceProfile)
    $forceCancel = Start-TestGui 'auto' $forceProfile
    Invoke-TestButton $forceCancel 'PrimaryButton'
    Wait-TestControl $forceCancel 'ForceCloseDialog'
    Assert-ControlText $forceCancel 'PrimaryButton' 'Закрыть принудительно'
    Assert-ControlText $forceCancel 'CloseButton' 'Отмена'
    Invoke-TestButton $forceCancel 'CloseButton'
    Start-Sleep -Milliseconds 300
    if ($background.HasExited -or $forceCancel.HasExited) { throw 'Cancelling force close terminated a process.' }
    $forceCancel.Kill(); [void]$forceCancel.WaitForExit(5000)
    Write-Host 'PASS: background Chrome requires a separate force-close confirmation; Cancel preserves it.'

    $forceRestart = Start-TestGui 'auto' $forceProfile
    Invoke-TestButton $forceRestart 'PrimaryButton'
    Wait-TestControl $forceRestart 'ForceCloseDialog'
    Invoke-TestButton $forceRestart 'PrimaryButton'
    Assert-GuiExited $forceRestart
    [void](Assert-BrowserAlive $forceProfile)
    if (-not $background.HasExited) { throw 'Confirmed force close did not stop the old background browser.' }
    $background.Dispose()
    $forceReuse = Start-TestGui 'direct' $forceProfile 'data:text/html,mv2-force-restarted'
    Assert-WindowlessExit $forceReuse
    Assert-PageOpened $forceProfile 'data:text/html,mv2-force-restarted'
    Write-Host 'PASS: explicit force-close consent restarts background Chrome as a fully verified patched session.'
    Stop-TestBrowsers
    if ($UpdateFixturePath)
    {
        $releaseLauncher = $launcher
        try
        {
            $launcher = (Get-Item -LiteralPath $UpdateFixturePath).FullName
            $updateProfile = Join-Path $testRoot 'update-offered'
            $updateGui = Start-TestGui 'auto' $updateProfile
            Wait-TestControl $updateGui 'InstallUpdateButton'
            if ((Test-Path -LiteralPath $updateProfile) -or (Get-TestBrowsers))
            { throw 'Automatic launch bypassed the detected startup update.' }
            $updateGui.Kill(); [void]$updateGui.WaitForExit(5000)
            Write-Host 'PASS: a newer release keeps the GUI open instead of auto-launching Chrome.'
        }
        finally { $launcher = $releaseLauncher }
    }
    if ($WithForeignBrowser)
    {
        if ($foreignBrowser.HasExited) { throw 'The unrelated chrome.exe did not survive the full GUI flow.' }
        Write-Host 'PASS: unrelated chrome.exe remains alive through launch, reuse, normal/forced restart and test cleanup.'
    }
}
finally
{
    if ($hadSettings) { [System.IO.File]::WriteAllBytes($settingsPath, $settingsBackup) }
    else { Remove-Item -LiteralPath $settingsPath -Force -ErrorAction SilentlyContinue }
    foreach ($gui in $guiProcesses)
    {
        try { if (-not $gui.HasExited) { $gui.Kill(); [void]$gui.WaitForExit(5000) } }
        finally { $gui.Dispose() }
    }
    Stop-TestBrowsers
    if ($null -ne $foreignBrowser)
    {
        try { if (-not $foreignBrowser.HasExited) { $foreignBrowser.Kill($true); [void]$foreignBrowser.WaitForExit(5000) } }
        finally { $foreignBrowser.Dispose() }
    }
    if ($hadLanguage) { [System.IO.File]::WriteAllBytes($languagePath, $languageBackup) }
    else { Remove-Item -LiteralPath $languagePath -Force -ErrorAction SilentlyContinue }
    $resolvedRoot = [System.IO.Path]::GetFullPath($testRoot)
    if (-not $resolvedRoot.StartsWith($temporaryBase + 'mv2gui-test-', [System.StringComparison]::OrdinalIgnoreCase))
    {
        throw 'Refusing to clean an unexpected GUI-test directory.'
    }
    Remove-Item -LiteralPath $resolvedRoot -Recurse -Force
}
