# SGCtoys를 다시 빌드하고 로그온 작업으로 다시 켠다.
# 반드시 작업 스케줄러로 켤 것: Claude 터미널 탭에서 Start-Process로 켜면 탭이 닫힐 때(Claude 앱 업데이트 등) 같이 죽는다 (12/23 새벽에 실제로 죽음).
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'SGCtoys.exe'
$old = Join-Path $root 'SGCtoys.old.exe'
# 실행 중인 exe는 이름만 바꿔 두고 빌드 (빌드가 끝날 때까지 기존 것이 계속 동작)
Remove-Item $old -Force -ErrorAction SilentlyContinue
if (Test-Path $exe) { Move-Item $exe $old -Force }
cmd /c (Join-Path $root 'build.cmd')
if ($LASTEXITCODE -ne 0) { Remove-Item $exe -Force -ErrorAction SilentlyContinue; Move-Item $old $exe -Force; "BUILD FAILED"; return }
& (Join-Path $PSScriptRoot 'relaunch.ps1')
# 새 exe를 미리 기계어로 (관리자 작업이 exe 변경을 보고 ngen 실행, UAC 없음)
schtasks /run /tn SGCtoys_GpuOn | Out-Null
"restarted"
