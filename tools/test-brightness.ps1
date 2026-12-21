# 해 아이콘 클릭과 같은 동작(Toggle)을 실행하고 1초 뒤 기록 확인, 창은 다시 닫음
& 'D:\claude_project\SGCtoys\SGCtoys.exe' --test-brightness
Start-Sleep -Milliseconds 1500
Get-Content (Join-Path $env:APPDATA 'SGCtoys\startup.log') -Tail 4
& 'D:\claude_project\SGCtoys\SGCtoys.exe' --test-brightness
Start-Sleep -Milliseconds 500
Get-Content (Join-Path $env:APPDATA 'SGCtoys\startup.log') -Tail 2
