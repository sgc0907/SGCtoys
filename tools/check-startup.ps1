# 시작프로그램 등록 상태 확인 (실제 사용자 환경에서 실행)
$t = Get-ScheduledTask -TaskName 'SGCtoys' -ErrorAction SilentlyContinue
if ($t) {
    "task: " + $t.State
    "trigger: " + ($t.Triggers | ForEach-Object { $_.CimClass.CimClassName + ' user=' + $_.UserId + ' delay=' + $_.Delay })
    "action: " + $t.Actions[0].Execute + ' ' + $t.Actions[0].Arguments
} else { "task: MISSING" }
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'SGCtoys.lnk'
"old shortcut exists: " + (Test-Path $lnk)
"run key: " + (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name SGCtoys -ErrorAction SilentlyContinue).SGCtoys
"process: " + ((Get-Process SGCtoys -ErrorAction SilentlyContinue | ForEach-Object { $_.Id.ToString() + ' ' + $_.StartTime }) -join '; ')
