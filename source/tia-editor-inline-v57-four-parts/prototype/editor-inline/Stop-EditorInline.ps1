param(
    [Parameter(Mandatory = $true)][int]$TiaPid,
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'TiaStMonitor\EditorInlinePrototype\state')
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$proc = Get-Process -Id $TiaPid -ErrorAction Stop
if ($proc.ProcessName -ne 'Siemens.Automation.Portal') {
    throw '目标不是 Siemens.Automation.Portal；未执行恢复调用。'
}
$StateDir = [IO.Path]::GetFullPath($StateDir)
New-Item -ItemType Directory -Path $StateDir -Force | Out-Null
$bridge = Join-Path $StateDir ('Bootstrap.rollback.' + [guid]::NewGuid().ToString('N') + '.dll')
Copy-Item (Join-Path $here 'bin\Bootstrap.dll') $bridge
& (Join-Path $here 'bin\Injector.exe') $TiaPid $bridge (Join-Path $here 'bin\TiaStMonitor.EditorPrototype.V57.dll') 'TiaStMonitor.EditorPrototype.NativeInlinePrototype' 'Rollback' $StateDir
if ($LASTEXITCODE -ne 0) { throw "回滚调用返回 $LASTEXITCODE，请检查日志与 TIA 状态。" }
Start-Sleep -Seconds 2
$log = Join-Path $StateDir 'editor-proto.log'
if (Test-Path $log) { Get-Content $log -Encoding UTF8 -Tail 14 }
