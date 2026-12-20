# 키보드 훅이 떼였을 때 0.1초 안에 다시 걸리는지 시험
# F24(아무 프로그램도 안 쓰는 키)를 눌러 "훅을 안 거친 입력"을 만들고, startup.log에 다시 걸기 기록이 생기는지 본다
Add-Type -Name K -Namespace T -MemberDefinition '[DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);'
$log = Join-Path $env:APPDATA 'SGCtoys\startup.log'
& 'D:\claude_project\SGCtoys\SGCtoys.exe' --test-unhook
Start-Sleep -Milliseconds 300
$t0 = Get-Date
[T.K]::keybd_event(0x87, 0, 0, [IntPtr]::Zero); [T.K]::keybd_event(0x87, 0, 2, [IntPtr]::Zero)
Start-Sleep -Milliseconds 500
"F24 pressed at " + $t0.ToString('HH:mm:ss.fff')
Get-Content $log -Tail 3
