@echo off
setlocal
cd /d "%~dp0"
set "SDKVER=1.0.2365.46"
if not defined WEBVIEW2_MANAGED (
  set "CACHE=%TEMP%\dyfm-sdk-%SDKVER%"
  call :sdk
  if errorlevel 1 exit /b 1
)
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /out:DyFavoriteMusic.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:"%WEBVIEW2_MANAGED%\Microsoft.Web.WebView2.Core.dll" /r:"%WEBVIEW2_MANAGED%\Microsoft.Web.WebView2.WinForms.dll" /res:"%WEBVIEW2_MANAGED%\Microsoft.Web.WebView2.Core.dll",Microsoft.Web.WebView2.Core.dll /res:"%WEBVIEW2_MANAGED%\Microsoft.Web.WebView2.WinForms.dll",Microsoft.Web.WebView2.WinForms.dll /res:"%WEBVIEW2_NATIVE%\WebView2Loader.dll",WebView2Loader.dll /lib:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:WindowsFormsIntegration.dll /r:System.Xaml.dll /r:System.Web.Extensions.dll /win32icon:App.ico /res:App.ico,App.ico /res:DouyinSite.png,DouyinSite.png /res:NeteaseSite.png,NeteaseSite.png /res:Library.xaml,Library.xaml /res:CloudList.js,CloudList.js Launcher.cs /r:System.Net.Http.dll Playback.cs Desktop.cs Sync.cs CloudSongs.cs SavedOrders.cs
exit /b %errorlevel%
:sdk
set "WEBVIEW2_MANAGED=%CACHE%\lib\net462"
set "WEBVIEW2_NATIVE=%CACHE%\runtimes\win-x64\native"
if exist "%WEBVIEW2_MANAGED%\Microsoft.Web.WebView2.WinForms.dll" exit /b 0
powershell -NoProfile -Command "$ErrorActionPreference='Stop';$zip=Join-Path $env:TEMP ('dyfm-'+[guid]::NewGuid()+'.zip');try{Invoke-WebRequest -UseBasicParsing ('https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/'+$env:SDKVER+'/microsoft.web.webview2.'+$env:SDKVER+'.nupkg') -OutFile $zip;Expand-Archive $zip $env:CACHE -Force}finally{if(Test-Path $zip){Remove-Item -LiteralPath $zip}}"
exit /b %errorlevel%



