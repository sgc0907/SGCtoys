# SGCtoys 트레이 아이콘 표시 설정 확인 (실제 HKCU)
Get-ChildItem 'HKCU:\Control Panel\NotifyIconSettings' | ForEach-Object {
    $v = Get-ItemProperty $_.PSPath
    if ($v.ExecutablePath -match 'SGCtoys') { $_.PSChildName + ' promoted=' + $v.IsPromoted + ' tip=' + $v.InitialTooltip + ' ' + $v.ExecutablePath }
}
