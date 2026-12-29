param(
    [int]$PollMilliseconds = 10000,
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'TiaStMonitor\EditorInlineV20\state')
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$startScript = Join-Path $here 'Start-EditorInline.ps1'
$createdNew = $false
$watcherMutex = New-Object System.Threading.Mutex($true, 'Local\TiaStMonitor.EditorInline.Watch', [ref]$createdNew)
if (-not $createdNew) { exit 0 }
$StateDir = [IO.Path]::GetFullPath($StateDir)
New-Item -ItemType Directory -Path $StateDir -Force | Out-Null
$watchLog = Join-Path $StateDir 'watch.log'

function Write-Watch([string]$message) {
    try { Add-Content -LiteralPath $watchLog -Encoding UTF8 -Value ("{0:HH:mm:ss.fff} {1}" -f (Get-Date), $message) } catch { }
}

function Get-InjectedModules([int]$processId) {
    $names = @()
    try {
        $modules = @(Get-Process -Id $processId -Module -ErrorAction Stop)
        if (@($modules | Where-Object { $_.ModuleName -like 'Bootstrap.scl.*' }).Count -gt 0) { $names += 'Scl' }
        if (@($modules | Where-Object { $_.ModuleName -like 'Bootstrap.stl.*' }).Count -gt 0) { $names += 'Stl' }
    } catch { }
    return $names
}

$ready = @{}
$nextTry = @{}
Write-Watch "WATCH_START pid=$PID state=$StateDir"

while ($true) {
    try {
        $anyProcess = $false
        $allReady = $true
        $procs = @(Get-Process -Name 'Siemens.Automation.Portal' -ErrorAction SilentlyContinue |
            Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero })
        foreach ($p in $procs) {
            $anyProcess = $true
            $key = "$($p.Id):$($p.StartTime.Ticks)"
            if ($ready.ContainsKey($key)) { continue }
            $allReady = $false
            if ($nextTry.ContainsKey($key) -and [DateTime]::Now -lt $nextTry[$key]) { continue }

            $loaded = @(Get-InjectedModules $p.Id)
            $missing = @()
            if ($loaded -notcontains 'Scl') { $missing += 'Scl' }
            if ($loaded -notcontains 'Stl') { $missing += 'Stl' }
            if ($missing.Count -eq 0) {
                $ready[$key] = $true
                Write-Watch "WATCH_READY pid=$($p.Id) modules=$($loaded -join '+')"
                continue
            }

            try {
                foreach ($mod in $missing) {
                    $params = @{ TiaPid = $p.Id; StateDir = $StateDir; Module = $mod }
                    $flag = if ($mod -eq 'Scl') { Join-Path $StateDir 'enabled.flag' } else { Join-Path $StateDir 'stl-enabled.flag' }
                    if (Test-Path -LiteralPath $flag) { $params.EnableMonitor = $true }
                    Write-Watch "WATCH_INJECT pid=$($p.Id) module=$mod"
                    & $startScript @params *> $null
                }
                $nextTry[$key] = [DateTime]::Now.AddSeconds(5)
            } catch {
                Write-Watch "WATCH_ERROR pid=$($p.Id) $($_.Exception.Message)"
                $nextTry[$key] = [DateTime]::Now.AddSeconds(15)
            }
        }
        if ($anyProcess -and $allReady) {
            foreach ($p in $procs) {
                $key = "$($p.Id):$($p.StartTime.Ticks)"
                try {
                    if (-not $p.HasExited) {
                        Write-Watch "WATCH_WAIT pid=$($p.Id) exit"
                        $p.WaitForExit()
                        Write-Watch "WATCH_EXIT pid=$($p.Id)"
                    }
                } catch {
                    Write-Watch "WATCH_WAIT_ERROR pid=$($p.Id) $($_.Exception.Message)"
                    Start-Sleep -Milliseconds $PollMilliseconds
                }
                $ready.Remove($key)
            }
            continue
        }
    } catch {
        Write-Watch "WATCH_LOOP_ERROR $($_.Exception.Message)"
    }
    Start-Sleep -Milliseconds $PollMilliseconds
}
