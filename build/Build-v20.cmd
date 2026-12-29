@echo off
setlocal
set ROOT=%~dp0..
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%ROOT%\bin" mkdir "%ROOT%\bin"
"%CSC%" /nologo /target:library /platform:x64 /optimize+ /codepage:65001 ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:"%ROOT%\lib\0Harmony.dll" ^
  /out:"%ROOT%\bin\TiaStMonitor.EditorPrototype.V20.dll" ^
  "%ROOT%\src\v20\*.cs"
if errorlevel 1 exit /b 1
copy /Y "%ROOT%\lib\0Harmony.dll" "%ROOT%\bin\0Harmony.dll" >nul
copy /Y "%ROOT%\source\tia-editor-inline-v57-four-parts\prototype\editor-inline\bin\Bootstrap.dll" "%ROOT%\bin\Bootstrap.dll" >nul
copy /Y "%ROOT%\source\tia-editor-inline-v57-four-parts\prototype\editor-inline\bin\Injector.exe" "%ROOT%\bin\Injector.exe" >nul
echo BUILT "%ROOT%\bin\TiaStMonitor.EditorPrototype.V20.dll"
exit /b 0
