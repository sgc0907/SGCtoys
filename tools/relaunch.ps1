# 빌드 없이 SGCtoys만 다시 켜기 (작업 스케줄러로 켬 - 이유는 restart.ps1 참고)
Get-Process SGCtoys, SGCtoys.old -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500
Remove-Item (Join-Path $env:APPDATA 'SGCtoys\user-exit.flag') -Force -ErrorAction SilentlyContinue
schtasks /run /tn SGCtoys | Out-Null
Start-Sleep 3
Get-Content (Join-Path $env:APPDATA 'SGCtoys\startup.log') -Tail 3 -Encoding UTF8
