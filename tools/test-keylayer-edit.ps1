# KeyLayer 편집 창 저장 시험: 대시보드 → KeyLayer → 첫 줄 더블클릭 → "저장" → settings.json이 다시 저장되고 내용이 유지되는지
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [System.Windows.Automation.AutomationElement]; $TS = [System.Windows.Automation.TreeScope]
function Find-ByName($root, $name) { $root.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name))) }
$set = "$env:APPDATA\SGCtoys\settings.json"
$existed = Test-Path $set; $before = if ($existed) { Get-Content $set -Raw } else { "" }; $t0 = if ($existed) { (Get-Item $set).LastWriteTime } else { [datetime]::MinValue }
Start-Process 'D:\claude_project\SGCtoys\SGCtoys.exe'; Start-Sleep 3
$dash = $A::RootElement.FindFirst($TS::Children, (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, 'SGCtoys')))
if (-not $dash) { 'dashboard not found'; exit }
$nav = Find-ByName $dash 'KeyLayer'
Add-Type -Name M3 -Namespace W -MemberDefinition '[DllImport("user32.dll")] public static extern void mouse_event(int f,int x,int y,int d,int e); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);'
function Click-El($e, [switch]$double) { $r = $e.Current.BoundingRectangle; [W.M3]::SetCursorPos([int]($r.X + 20), [int]($r.Y + $r.Height / 2)); [W.M3]::mouse_event(2,0,0,0,0); [W.M3]::mouse_event(4,0,0,0,0); if ($double) { Start-Sleep -Milliseconds 80; [W.M3]::mouse_event(2,0,0,0,0); [W.M3]::mouse_event(4,0,0,0,0) } }
Click-El $nav; Start-Sleep 1
$item = $dash.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)))
if (-not $item) { 'no list item'; exit }
"editing: " + $item.Current.Name
Click-El $item -double; Start-Sleep 1
$dlg = $A::RootElement.FindFirst($TS::Children, (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, '저장')))
$save = Find-ByName $A::RootElement '저장'
if (-not $save) { 'save button not found'; exit }
$save.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 1
$after = Get-Content $set -Raw; $t1 = (Get-Item $set).LastWriteTime
$j = $after | ConvertFrom-Json
"saved: " + ($t1 -gt $t0) + ", existed before: " + $existed + ", CapsLayer count: " + $j.CapsLayer.Count + ", AppHotkeys count: " + $j.AppHotkeys.Count
