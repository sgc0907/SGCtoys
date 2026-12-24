@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /unsafe /optimize+ /platform:x64 /out:..\SGCfind.exe /win32icon:..\assets\sgctoys.ico /r:System.Core.dll *.cs ..\src\Elevated.cs
