# SGCtoys를 다시 빌드하고 앱 가상화 바깥(일반 터미널)에서 다시 실행한다.
# 인자: 실행할 때 넘길 SGCtoys 인자 (기본 --startup)
param([string]$Arg = '--startup')
$root = Split-Path $PSScriptRoot
Get-Process SGCtoys -ErrorAction SilentlyContinue | Stop-Process
Start-Sleep -Milliseconds 800
cmd /c (Join-Path $root 'build.cmd')
if ($LASTEXITCODE -ne 0) { "BUILD FAILED"; return }
Start-Process (Join-Path $root 'SGCtoys.exe') -ArgumentList $Arg
"restarted"
