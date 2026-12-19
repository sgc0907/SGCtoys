# 실제(앱 가상화 바깥) 시작 프로그램 상태를 출력한다. 결과는 tools\check-startup.out.txt
$out = Join-Path $PSScriptRoot 'check-startup.out.txt'
& {
    "=== $(Get-Date)"
    "--- HKCU Run"
    (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').PSObject.Properties |
        Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { "  $($_.Name) = $($_.Value)" }
    "--- HKCU StartupApproved\Run (첫 바이트 2=켬, 3=끔)"
    (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run' -ErrorAction SilentlyContinue).PSObject.Properties |
        Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { "  $($_.Name) = $($_.Value[0])" }
    "--- Startup 폴더"
    Get-ChildItem ([Environment]::GetFolderPath('Startup')) | ForEach-Object { "  $($_.Name)" }
    "--- %APPDATA%\SGCtoys"
    if (Test-Path "$env:APPDATA\SGCtoys") { Get-ChildItem "$env:APPDATA\SGCtoys" -Recurse | ForEach-Object { "  $($_.FullName)" } } else { "  (없음)" }
} *>&1 | Out-File $out -Encoding utf8
"saved to $out"
