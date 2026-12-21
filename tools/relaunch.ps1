# 빌드 없이 SGCtoys만 다시 켜기 (NGEN 이미지 유지한 채 시작 시간 측정용)
Get-Process SGCtoys -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Start-Process 'D:\claude_project\SGCtoys\SGCtoys.exe' -ArgumentList '--startup'
Start-Sleep 3
Get-Content (Join-Path $env:APPDATA 'SGCtoys\startup.log') -Tail 3
