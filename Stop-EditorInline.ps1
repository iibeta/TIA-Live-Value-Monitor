param(
    [int]$TiaPid = 0,
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'TiaStMonitor\EditorInlineV20\state'),
    [ValidateSet('Scl','Stl','Both')]
    [string]$Module = 'Both'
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
$StateDir = [IO.Path]::GetFullPath($StateDir)
New-Item -ItemType Directory -Path $StateDir -Force | Out-Null
$modules = @()
if ($Module -eq 'Both' -or $Module -eq 'Scl') { $modules += 'Scl' }
if ($Module -eq 'Both' -or $Module -eq 'Stl') { $modules += 'Stl' }
$injector = Join-Path $here 'bin\Injector.exe'
$bootstrap = Join-Path $here 'bin\Bootstrap.dll'
foreach ($m in $modules) {
    if ($m -eq 'Scl') {
        $latest = Get-ChildItem (Join-Path $here 'bin') -Filter 'TiaStMonitor.EditorPrototype.V20.Scl*.dll' -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        $payload = if ($latest) { $latest.FullName } else { Join-Path $here 'bin\TiaStMonitor.EditorPrototype.V20.Scl.dll' }
        $entryType = 'TiaStMonitor.V20.SclEntry'
    } else {
        $latest = Get-ChildItem (Join-Path $here 'bin') -Filter 'TiaStMonitor.EditorPrototype.V20.Stl*.dll' -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        $payload = if ($latest) { $latest.FullName } else { Join-Path $here 'bin\TiaStMonitor.EditorPrototype.V20.Stl.dll' }
        $entryType = 'TiaStMonitor.V20.StlEntry'
    }
    if (-not (Test-Path -LiteralPath $payload)) { Write-Warning "Missing payload: $payload"; continue }
    $bridge = Join-Path $StateDir ('Bootstrap.rollback.' + $m.ToLowerInvariant() + '.' + [guid]::NewGuid().ToString('N') + '.dll')
    Copy-Item $bootstrap $bridge
    & $injector $TiaPid $bridge $payload $entryType 'Rollback' $StateDir
    if ($LASTEXITCODE -ne 0) { Write-Warning "$m rollback returned $LASTEXITCODE" }
    Start-Sleep -Milliseconds 700
}
Start-Sleep -Milliseconds 1000
$logs = @()
if ($modules -contains 'Scl') { $logs += (Join-Path $StateDir 'editor-v20.log') }
if ($modules -contains 'Stl') { $logs += (Join-Path $StateDir 'editor-v20-stl.log') }
foreach ($log in $logs) {
    if (Test-Path -LiteralPath $log) {
        Write-Host "--- $([IO.Path]::GetFileName($log)) ---"
        Get-Content -LiteralPath $log -Encoding UTF8 -Tail 10
    }
}
