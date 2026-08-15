@echo off
rem Build DeepSeekHarness.exe with the .NET Framework compiler (no VS required).
setlocal
set CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe

"%CSC%" /nologo /target:winexe /optimize+ ^
  /win32icon:assets\dsh-app.ico ^
  /resource:assets\dsh-whale.ico,DshTray.whale.ico ^
  /resource:assets\preview.png,DshTray.preview.png ^
  /out:DeepSeekHarness.exe ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll ^
  dsh-tray.cs

if %ERRORLEVEL% NEQ 0 (
  echo Build failed.
  exit /b 1
)
echo Build OK: DeepSeekHarness.exe
endlocal
