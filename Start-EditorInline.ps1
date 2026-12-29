param(
    [int]$TiaPid = 0,
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'TiaStMonitor\EditorInlineV20\state'),
    [ValidateSet('Scl','Stl','Both')]
    [string]$Module = 'Both',
    [string]$SclPayload = '',
    [string]$StlPayload = '',
    [switch]$EnableMonitor
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
if ($TiaPid -eq 0) {
    $candidates = @(Get-Process -Name 'Siemens.Automation.Portal' -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero })
    if ($candidates.Count -ne 1) { throw 'Cannot pick TIA Portal UI process uniquely; pass -TiaPid explicitly.' }
    $TiaPid = $candidates[0].Id
}
$proc = Get-Process -Id $TiaPid -ErrorAction Stop
if ($proc.ProcessName -ne 'Siemens.Automation.Portal') { throw 'Target is not Siemens.Automation.Portal.' }
if ($proc.MainWindowHandle -eq [IntPtr]::Zero) { throw 'Selected PID has no TIA main window.' }
$StateDir = [IO.Path]::GetFullPath($StateDir)
New-Item -ItemType Directory -Path $StateDir -Force | Out-Null

$sclFlag = Join-Path $StateDir 'enabled.flag'
$stlFlag = Join-Path $StateDir 'stl-enabled.flag'
$modules = @()
if ($Module -eq 'Both' -or $Module -eq 'Scl') { $modules += 'Scl' }
if ($Module -eq 'Both' -or $Module -eq 'Stl') { $modules += 'Stl' }

foreach ($m in $modules) {
    $flag = if ($m -eq 'Scl') { $sclFlag } else { $stlFlag }
    if ($EnableMonitor) { Set-Content -LiteralPath $flag -Value 'enabled' -Encoding ASCII }
    elseif (Test-Path $flag) { Remove-Item $flag }
}

$injector = Join-Path $here 'bin\Injector.exe'
$bootstrap = Join-Path $here 'bin\Bootstrap.dll'
foreach ($m in $modules) {
    if ($m -eq 'Scl') {
        $payload = $SclPayload
        if ([string]::IsNullOrWhiteSpace($payload)) {
            $latest = Get-ChildItem (Join-Path $here 'bin') -Filter 'TiaStMonitor.EditorPrototype.V20.Scl*.dll' -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($latest) { $payload = $latest.FullName }
        }
        if ([string]::IsNullOrWhiteSpace($payload)) { $payload = Join-Path $here 'bin\TiaStMonitor.EditorPrototype.V20.Scl.dll' }
        $entryType = 'TiaStMonitor.V20.SclEntry'
    } else {
        $payload = $StlPayload
        if ([string]::IsNullOrWhiteSpace($payload)) {
            $latest = Get-ChildItem (Join-Path $here 'bin') -Filter 'TiaStMonitor.EditorPrototype.V20.Stl*.dll' -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending | Select-Object -First 1
            if ($latest) { $payload = $latest.FullName }
        }
        if ([string]::IsNullOrWhiteSpace($payload)) { $payload = Join-Path $here 'bin\TiaStMonitor.EditorPrototype.V20.Stl.dll' }
        $entryType = 'TiaStMonitor.V20.StlEntry'
    }
    if (-not (Test-Path -LiteralPath $payload)) { throw "Missing payload: $payload" }
    $bridge = Join-Path $StateDir ('Bootstrap.' + $m.ToLowerInvariant() + '.' + [guid]::NewGuid().ToString('N') + '.dll')
    Copy-Item $bootstrap $bridge
    & $injector $TiaPid $bridge $payload $entryType 'Entry' $StateDir
    if ($LASTEXITCODE -ne 0) { throw "$m injector returned $LASTEXITCODE; see editor-v20*.log." }
    Start-Sleep -Milliseconds 700
}
Start-Sleep -Milliseconds 1200
$logs = @()
if ($modules -contains 'Scl') { $logs += (Join-Path $StateDir 'editor-v20.log') }
if ($modules -contains 'Stl') { $logs += (Join-Path $StateDir 'editor-v20-stl.log') }
foreach ($log in $logs) {
    if (Test-Path -LiteralPath $log) {
        Write-Host "--- $([IO.Path]::GetFileName($log)) ---"
        Get-Content -LiteralPath $log -Encoding UTF8 -Tail 12
    }
}
Write-Host "Log state: $StateDir"
Write-Host "Rollback: .\Stop-EditorInline.ps1 -TiaPid $TiaPid -StateDir '$StateDir' -Module $Module"
