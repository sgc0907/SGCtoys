# 앱 가상화 바깥에서 실행할 것. 실제 HKCU Run에 남은 Volume2(삭제된 프로그램)와 OpenVPN-GUI(경고창) 항목을 지운다.
$bk = Join-Path $PSScriptRoot 'backup'
New-Item -ItemType Directory -Force $bk | Out-Null
reg export 'HKCU\Software\Microsoft\Windows\CurrentVersion\Run' (Join-Path $bk 'HKCU_Run_20261219.reg') /y | Out-Null
reg export 'HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' (Join-Path $bk 'HKCU_StartupApproved_Run_20261219.reg') /y | Out-Null
foreach ($n in 'Volume2', 'OpenVPN-GUI', 'VolumeOSD') {
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name $n -ErrorAction SilentlyContinue
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -Name $n -ErrorAction SilentlyContinue
}
& (Join-Path $PSScriptRoot 'check-startup.ps1')
