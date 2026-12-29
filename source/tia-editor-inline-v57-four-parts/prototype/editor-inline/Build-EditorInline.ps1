param(
    [Parameter(Mandatory = $true)][string]$OutputDir
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = [IO.Path]::GetFullPath($OutputDir)
if (Test-Path $out) { throw '输出目录已存在；请提供新目录，避免覆盖或复用已加载的程序集。' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw '未找到 .NET Framework 4.x csc.exe。' }
New-Item -ItemType Directory -Path $out | Out-Null
$dll = Join-Path $out 'TiaStMonitor.EditorPrototype.V57.dll'
& $csc /nologo /target:library /optimize+ /out:$dll /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:"$here\bin\0Harmony.dll" "$here\src\NativeInlinePrototype.cs"
if ($LASTEXITCODE -ne 0) { throw "编译失败：$LASTEXITCODE" }
Copy-Item "$here\bin\0Harmony.dll" $out
Copy-Item "$here\bin\Bootstrap.dll" $out
Copy-Item "$here\bin\Injector.exe" $out
Get-FileHash $dll -Algorithm SHA256
