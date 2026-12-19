# 그래픽카드 조명(Mystic Light SDK, 관리자 필요)용 작업 2개 등록 — 관리자 권한으로 한 번 실행
# SGCtoys(일반 권한)가 schtasks /run /tn SGCtoys_GpuOn|SGCtoys_GpuOff 로 부른다
$exe = 'D:\claude_project\SGCtoys\SGCtoys.exe'
$user = (Get-CimInstance Win32_ComputerSystem).UserName   # 관리자 창에서도 로그인한 사용자
$p = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 2) -MultipleInstances Queue
foreach ($x in @(@('SGCtoys_GpuOn','on'), @('SGCtoys_GpuOff','off'))) {
    $a = New-ScheduledTaskAction -Execute $exe -Argument ('--gpu-light ' + $x[1]) -WorkingDirectory (Split-Path $exe)
    Register-ScheduledTask -TaskName $x[0] -Action $a -Principal $p -Settings $s -Force | Out-Null
}
Get-ScheduledTask -TaskName 'SGCtoys_Gpu*' | ForEach-Object { $_.TaskName + ' ' + $_.State + ' ' + $_.Principal.UserId + ' ' + $_.Principal.RunLevel } | Set-Content 'D:\claude_project\SGCtoys\tools\register-gpu-tasks.out.txt'
