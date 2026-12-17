@echo off
chcp 65001 > nul
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe

cd /d "%~dp0"
set FONTS=
for %%f in (fonts\*.ttf) do call set FONTS=%%FONTS%% /resource:"fonts\%%~nxf",font.%%~nxf
"%CSC%" /nologo /target:winexe /optimize+ /unsafe /platform:anycpu /out:"wezoom.exe" ^
  /win32icon:"assets\wezoom.ico" ^
  /resource:"assets\wezoom.ico",wezoom.ico ^
  /resource:"THIRD-PARTY-NOTICES.txt",notices.txt ^
  %FONTS% ^
  /reference:System.dll ^
  /reference:System.Core.dll ^
  /reference:System.Drawing.dll ^
  /reference:System.Windows.Forms.dll ^
  /reference:Microsoft.VisualBasic.dll ^
  "src\Core.cs" "src\Overlay.cs" "src\Tools.cs" "src\SettingsForm.cs" "src\Program.cs" "src\SelfTest.cs" "src\Install.cs" "src\Json.cs" "src\Api.cs" "src\Mcp.cs" "src\Connect.cs"

if errorlevel 1 (
  echo.
  echo 빌드 실패
  if not "%1"=="nopause" pause
  exit /b 1
)
echo.
echo 빌드 완료: wezoom.exe
if not "%1"=="nopause" pause
