# 빌드 없이 SGCtoys만 다시 켜기 (작업 스케줄러로 켬 - 이유는 restart.ps1 참고)
# 압축·풀기(--zip)가 돌고 있는 프로세스는 건드리지 않는다
Get-CimInstance Win32_Process -Filter "Name='SGCtoys.exe' or Name='SGCtoys.old.exe'" | Where-Object { $_.CommandLine -notmatch '--(zip|gpu-light)' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Start-Sleep -Milliseconds 500
Remove-Item (Join-Path $env:APPDATA 'SGCtoys\user-exit.flag') -Force -ErrorAction SilentlyContinue
schtasks /run /tn SGCtoys | Out-Null
Start-Sleep 3
Get-Content (Join-Path $env:APPDATA 'SGCtoys\startup.log') -Tail 3 -Encoding UTF8
