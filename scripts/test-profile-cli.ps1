# PowerShell 7. The optional browser checks use disposable profiles.
[CmdletBinding()]
param(
    [string]$CliPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\win-x64-self-contained\mv2ctl.exe'),
    [string]$ExtensionPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'test-extension'),
    [switch]$WithBrowser
)

$ErrorActionPreference = 'Stop'
$cli = (Get-Item -LiteralPath $CliPath).FullName
$temp = [IO.Directory]::CreateTempSubdirectory('mv2-profile-check-')
try {
    $root = $temp.CreateSubdirectory('private sample')
    $profile = $root.CreateSubdirectory('Profile 2')
    $other = $root.CreateSubdirectory('Default')
    $prefs = Join-Path $profile.FullName 'Secure Preferences'
    [IO.File]::WriteAllText($prefs, @'
{"extensions":{"settings":{
  "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa":{"manifest":{"name":"Private User <hidden@example.com>","manifest_version":2},"disable_reasons":[8388608,2]},
  "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb":{"manifest":{"manifest_version":2},"disable_reasons":[8388608]},
  "cccccccccccccccccccccccccccccccc":{"manifest":{"manifest_version":3},"disable_reasons":[2]}
}}}
'@)
    [IO.File]::WriteAllText((Join-Path $other.FullName 'Secure Preferences'), '{bad')
    $hash = (Get-FileHash -LiteralPath $prefs).Hash
    $rootArg = '--user-data-dir=' + $root.FullName
    $json = (& $cli diagnose --json -- $rootArg '--profile-directory=Profile 2' 'https://private.example.test/') -join [Environment]::NewLine
    $code = $LASTEXITCODE
    $report = $json | ConvertFrom-Json
    if ($code -ne 0 -or $report.Incomplete -or $report.Profiles -ne 1 -or
        $report.Mv2.MultipleReasons -ne 1 -or $report.Mv2.ManifestOnly -ne 1 -or
        $json -match 'private|profile 2|example|hidden|aaaaaaaa|[A-Z]:\\') { throw 'Unexpected or unredacted report.' }
    $partial = & $cli diagnose --json -- $rootArg
    if ($LASTEXITCODE -ne 2 -or !($partial | ConvertFrom-Json).Incomplete) { throw 'Missing partial report.' }
    $null = & $cli diagnose --json -- $rootArg '--profile-directory=..\escape' 2>&1
    if ($LASTEXITCODE -ne 1) { throw 'Invalid profile was accepted.' }
    if ((Get-FileHash -LiteralPath $prefs).Hash -ne $hash) { throw 'Diagnostics changed profile data.' }
    Write-Host 'PASS: redacted CLI, profile isolation, exit codes 0/2/1, original SHA-256 preserved.'
    if (!$WithBrowser) { return }

    $fixture = (Get-Item -LiteralPath $ExtensionPath).FullName
    $control = Join-Path $temp.FullName 'no-cancellation'
    Copy-Item -LiteralPath $fixture -Destination $control -Recurse
    $script = Join-Path $control 'background.js'
    $original = [IO.File]::ReadAllText($script)
    $changed = $original.Replace('return { cancel: true };', 'return {};')
    if ($original -eq $changed) { throw 'The fixture no longer matches the negative control.' }
    [IO.File]::WriteAllText($script, $changed)
    foreach ($sample in @($fixture, $control)) {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while (Get-Process chrome -ErrorAction SilentlyContinue) {
            if ($timer.Elapsed.TotalSeconds -gt 10) { throw 'Close Chrome before running browser tests.' }
            Start-Sleep -Milliseconds 250
        }
        $negative = $sample -eq $control
        $output = & $cli functional-ui-test --extension $sample --verify-blocking --json
        $code = $LASTEXITCODE
        $result = $output | ConvertFrom-Json
        $expected = if ($negative) { 5 } else { 0 }
        if ($code -ne $expected -or $result.Success -eq $negative -or
            !$result.TemporaryProfileRemoved -or !$result.RestartPersistenceVerified) {
            throw "Unexpected functional result (negative=$negative, exit=$code)."
        }
        foreach ($check in @($result.InitialBlocking, $result.RestartBlocking)) {
            if (!$check.ExtensionSawRequest -or !$check.ControlReachedServer -or
                $check.BlockedReachedServer -ne $negative -or $check.BlockedByClient -eq $negative) {
                throw "Incorrect request evidence (negative=$negative)."
            }
        }
        Write-Host "PASS: initial and restarted browser, cancellation disabled=$negative, exit=$code."
    }
}
finally {
    $base = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\mv2-profile-check-'
    if (!$temp.FullName.StartsWith($base, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected temporary path.' }
    Remove-Item -LiteralPath $temp.FullName -Recurse -Force
}
