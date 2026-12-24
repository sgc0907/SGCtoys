# SGCtoys가 대신하는 Windhawk 모드 9개를 끄거나(-Off) 다시 켠다(-On). 관리자 권한이 필요하다.
param([switch]$Off, [switch]$On, [string]$Log)
if ($Off -eq $On) { 'Use -Off or -On'; return }
$mods = 'taskbar-clock-customization','taskbar-dock-animation','taskbar-icon-size','taskbar-notification-icon-spacing','taskbar-start-button-position','taskbar-tray-system-icon-tweaks','windows-11-taskbar-styler','notifications-placement','slick-window-arrangement'
$value = if ($Off) { 1 } else { 0 }
$r = foreach ($m in $mods) {
    $k = "HKLM:\SOFTWARE\Windhawk\Engine\Mods\$m"
    if (-not (Test-Path $k)) { "$m missing"; continue }
    try { Set-ItemProperty $k Disabled $value -Type DWord -ErrorAction Stop; "$m disabled=$((Get-ItemProperty $k).Disabled)" } catch { "$m FAILED $_" }
}
if ($Log) { $r | Set-Content $Log -Encoding utf8 } else { $r }
