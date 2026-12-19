# 자리 비움 자동 시험: 키보드·마우스 입력이 10분 없으면 "모니터 모두 끄기"(+조명 끄기)를 실행하고,
# 15초 뒤 마우스를 살짝 움직여 다시 켠 다음, 조명 끄기/되돌리기 기록을 결과 파일에 남긴다. 한 번만 실행.
$out = 'D:\claude_project\SGCtoys\tools\idle-test.out.txt'
$log = "$env:APPDATA\SGCtoys\lighting.log"
Add-Type -Name I -Namespace W -MemberDefinition @'
[StructLayout(LayoutKind.Sequential)] public struct LII { public uint cbSize; public uint dwTime; }
[DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LII i);
[DllImport("user32.dll")] public static extern void mouse_event(int f, int x, int y, int d, int e);
public static uint IdleMs() { var i = new LII(); i.cbSize = 8; GetLastInputInfo(ref i); return (uint)Environment.TickCount - i.dwTime; }
'@
"waiting for 10 min idle since " + (Get-Date) | Set-Content $out
while ([W.I]::IdleMs() -lt 600000) { Start-Sleep 30 }
$before = if (Test-Path $log) { (Get-Content $log).Count } else { 0 }
"idle reached " + (Get-Date) + " -> monitors off" | Add-Content $out
& 'D:\claude_project\SGCtoys\SGCtoys.exe' --monitors-off
Start-Sleep 15
[W.I]::mouse_event(1, 1, 0, 0, 0); Start-Sleep -Milliseconds 100; [W.I]::mouse_event(1, -1, 0, 0, 0)
Start-Sleep 5
"lighting.log new lines:" | Add-Content $out
if (Test-Path $log) { Get-Content $log | Select-Object -Skip $before | Add-Content $out } else { "(no log)" | Add-Content $out }
"done " + (Get-Date) | Add-Content $out
