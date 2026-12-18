@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Compiler C# .NET Framework tidak ditemukan.
  echo Pastikan .NET Framework 4.x tersedia.
  pause
  exit /b 1
)
"%CSC%" /nologo /codepage:65001 /optimize+ /target:winexe /out:PenyalinMediaHP.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.FileSystem.dll /r:System.IO.Compression.dll /r:Microsoft.CSharp.dll PenyalinMediaHP.cs
if errorlevel 1 (
  echo Gagal membuat aplikasi. Periksa pesan error di atas.
  if not "%1"=="/q" pause
  exit /b 1
)
echo Berhasil! File: PenyalinMediaHP.exe
if not "%1"=="/q" pause
