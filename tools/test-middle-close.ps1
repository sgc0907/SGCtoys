# 가운데 클릭 닫기 시험: 메모장을 띄우고 작업 표시줄의 메모장 버튼을 가운데 클릭 → 메모장 창이 닫히는지
$before = @(Get-Process Notepad -ErrorAction SilentlyContinue).Count
Start-Process notepad; Start-Sleep 3
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
$tray = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'Shell_TrayWnd')))
$btn = $null
foreach ($e in $tray.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
    if ($e.Current.ClassName -like '*TaskListButton*' -and $e.Current.Name -match '메모장|Notepad') { $btn = $e; break }
}
if (-not $btn) { 'notepad taskbar button not found'; exit }
"button: " + $btn.Current.Name
$r = $btn.Current.BoundingRectangle
[System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
Add-Type -Name M2 -Namespace W -MemberDefinition '[DllImport("user32.dll")] public static extern void mouse_event(int f,int x,int y,int d,int e);'
[W.M2]::mouse_event(0x20, 0, 0, 0, 0); Start-Sleep -Milliseconds 60; [W.M2]::mouse_event(0x40, 0, 0, 0, 0)
Start-Sleep 3
$after = @(Get-Process Notepad -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 }).Count
"notepad windows before: $before, after middle-click: $after"
