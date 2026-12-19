# SGCtoys 트레이 아이콘(S, 해, 스피커, 자물쇠)을 숨김 영역(^)이 아닌 작업 표시줄에 항상 보이게 (Windows 11 NotifyIconSettings)
Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' | ForEach-Object {
    $p = Get-ItemProperty $_.PSPath
    if ($p.ExecutablePath -like '*SGCtoys.exe') { Set-ItemProperty $_.PSPath IsPromoted 1 -Type DWord; "promoted " + $p.InitialTooltip }
}
