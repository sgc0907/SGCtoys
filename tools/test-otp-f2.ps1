# F2를 눌러 즐겨찾기 OTP가 클립보드에 복사되는지 시험
Set-Clipboard -Value 'none'
Add-Type -Name K -Namespace W -MemberDefinition '[DllImport("user32.dll")] public static extern void keybd_event(byte v,byte s,int f,int e);'
[W.K]::keybd_event(0x71, 0, 0, 0); Start-Sleep -Milliseconds 50; [W.K]::keybd_event(0x71, 0, 2, 0)
Start-Sleep 1
"clipboard after F2: " + (Get-Clipboard)
