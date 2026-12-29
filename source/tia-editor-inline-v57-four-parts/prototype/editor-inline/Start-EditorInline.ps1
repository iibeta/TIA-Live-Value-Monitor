param(
    [Parameter(Mandatory = $true)][int]$TiaPid,
    [string]$StateDir = (Join-Path $env:LOCALAPPDATA 'TiaStMonitor\EditorInlinePrototype\state'),
    [switch]$EnableMonitor
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$proc = Get-Process -Id $TiaPid -ErrorAction Stop
if ($proc.ProcessName -ne 'Siemens.Automation.Portal') {
    throw '目标不是 Siemens.Automation.Portal；本原型只挂载到 TIA Portal 主进程。'
}
if ($proc.MainWindowHandle -eq [IntPtr]::Zero) {
    throw '所选 PID 没有 TIA 主窗口；请选择正在打开项目的进程。'
}
$StateDir = [IO.Path]::GetFullPath($StateDir)
New-Item -ItemType Directory -Path $StateDir -Force | Out-Null
$enabledFlag = Join-Path $StateDir 'enabled.flag'
if ($EnableMonitor) { Set-Content -LiteralPath $enabledFlag -Value 'enabled' -Encoding ASCII }
elseif (Test-Path $enabledFlag) { Remove-Item -LiteralPath $enabledFlag }
$bridge = Join-Path $StateDir ('Bootstrap.editor.' + [guid]::NewGuid().ToString('N') + '.dll')
Copy-Item (Join-Path $here 'bin\Bootstrap.dll') $bridge
& (Join-Path $here 'bin\Injector.exe') $TiaPid $bridge (Join-Path $here 'bin\TiaStMonitor.EditorPrototype.V57.dll') 'TiaStMonitor.EditorPrototype.NativeInlinePrototype' 'Entry' $StateDir
if ($LASTEXITCODE -ne 0) { throw "注入器返回 $LASTEXITCODE，请检查目标进程与日志。" }
Start-Sleep -Milliseconds 1800
$log = Join-Path $StateDir 'editor-proto.log'
if (Test-Path $log) { Get-Content $log -Encoding UTF8 -Tail 12 }
Write-Host "日志目录: $StateDir"
Write-Host "仅恢复原生编辑器补丁: .\Stop-EditorInline.ps1 -TiaPid $TiaPid -StateDir '$StateDir'"
