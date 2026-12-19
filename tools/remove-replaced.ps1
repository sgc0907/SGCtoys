# SGCtoys 모듈로 대체된 프로그램 제거 (사용자 요청 12/19: "다 만든 모듈 있으면 바로 기존거 지우라")
# - Snipaste → 화면 캡처(F1), EarTrumpet → AppMixer, Twinkle Tray → Brightness : 스토어 앱이라 Remove-AppxPackage
# - OpenVPN GUI 트레이 → VPN 모듈 : OpenVPN 설치에 같이 들어 있어 따로 지울 수 없으므로 종료만 (시작 등록은 이미 삭제됨)
Get-Process Snipaste, EarTrumpet, 'Twinkle Tray', openvpn-gui -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1
foreach ($n in '45479liulios.17062D84F7C46', '40459File-New-Project.EarTrumpet', '38002AlexanderFrangos.TwinkleTray') {
    $p = Get-AppxPackage -Name $n
    if ($p) { Remove-AppxPackage -Package $p.PackageFullName; "removed $n" } else { "not installed $n" }
}
"--- left:"
Get-AppxPackage | Where-Object { $_.Name -match 'liulios|EarTrumpet|TwinkleTray' } | Select-Object -ExpandProperty Name
Get-Process Snipaste, EarTrumpet, 'Twinkle Tray', openvpn-gui -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name
"done"
