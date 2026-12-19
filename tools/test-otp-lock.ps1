# OTP 자물쇠 시험: 시험용 Ente 내보내기 파일 생성 → SGCtoys가 가져와 휴지통으로 보내는지 → 트레이 자물쇠 클릭 시 클립보드에 6자리 코드
$f = "$env:USERPROFILE\Downloads\ente-auth-codes-SGCTEST.txt"
'otpauth://totp/SGCTEST:test?secret=JBSWY3DPEHPK3PXP&issuer=SGCTEST' | Set-Content $f
Start-Sleep 3
"file left: " + (Test-Path $f)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Set-Clipboard -Value 'none'
$root = [System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'OTP 복사: SGCTEST')
$btn = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
if (-not $btn) { 'lock icon NOT found in tray (may be in overflow)'; exit }
$r = $btn.Current.BoundingRectangle
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
Add-Type -Name M -Namespace W -MemberDefinition '[DllImport("user32.dll")] public static extern void mouse_event(int f,int x,int y,int d,int e);'
[W.M]::mouse_event(2, 0, 0, 0, 0); [W.M]::mouse_event(4, 0, 0, 0, 0)
Start-Sleep 1
"clipboard: " + (Get-Clipboard)
