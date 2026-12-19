# Armoury Crate(ASUS 조명) + MSI Center(Mystic Light) 제거 — 관리자 권한으로 실행
# 남김: ROG FAN XPERT 4, ASUS Framework Service, ASUS Motherboard(드라이버/유틸), Alcor 허브 드라이버
$log = 'D:\claude_project\SGCtoys\tools\remove-rgb-vendors.out.txt'
function L($m) { $l = (Get-Date -Format 'HH:mm:ss ') + $m; $l; Add-Content $log $l }
Set-Content $log ''

# 1) 조명 서비스·프로세스 멈춤
foreach ($s in 'LightingService','Mystic_Light_Service','LightKeeperService','MSI_Center_Service','MSI_Case_Service','ArmouryCrateService','ArmouryCrateControlInterface','AsusUpdateCheck','ROGLiveService','GameSDK','AsusCertService','asus','asusm') {
    $svc = Get-Service $s -ErrorAction SilentlyContinue
    if ($svc) { Stop-Service $s -Force -ErrorAction SilentlyContinue; Set-Service $s -StartupType Disabled -ErrorAction SilentlyContinue; L "service stopped+disabled $s" }
}
foreach ($p in 'LEDKeeper2','LightingService','ArmouryCrate','ArmouryCrate.UserSessionHelper','ArmourySocketServer','ArmourySwAgent','AacAmbientLighting','MSI.CentralServer','MSI Center','MSI_Central_Service','Mystic_Light_Service','LightKeeperService','ROGLiveService','AsusUpdateCheck') {
    Get-Process $p -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}
Start-Sleep 2

# 2) 번들 설치기(조용히 제거) 먼저
$keys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*'
$targets = 'ASUS AURA Extension Card HAL','ENE_External_Device_HAL','ROG Live Service','ASUS AURA Motherboard HAL','ENE_EHD_M2_HAL','AniMe Matrix MB EN','ROGFontInstaller','AURA DRAM Component','Kingston AURA DRAM Component','ENE_MousePad_HAL','ENE Video Capture Box HAL','ASUS Ambient HAL','AURA lighting effect add-on x64','AURA lighting effect add-on','ENE_X_AIC_HAL','ASUS Aura SDK','ENE RGB HAL','ASUS AIOFan HAL','GameSDK Service','AURA Service','ASUS Update Helper'
$apps = Get-ItemProperty $keys -ErrorAction SilentlyContinue | Where-Object { $targets -contains $_.DisplayName }
foreach ($a in ($apps | Where-Object { $_.QuietUninstallString })) {
    L "bundle uninstall: $($a.DisplayName)"
    $q = $a.QuietUninstallString
    if ($q -match '^"([^"]+)"\s*(.*)$') { $p = Start-Process $matches[1] -ArgumentList $matches[2] -Wait -PassThru -WindowStyle Hidden; L "  exit $($p.ExitCode)" }
}
# 3) 남은 MSI 제품
$apps = Get-ItemProperty $keys -ErrorAction SilentlyContinue | Where-Object { $targets -contains $_.DisplayName -and $_.UninstallString -match 'MsiExec' }
foreach ($a in $apps) {
    if ($a.UninstallString -match '(\{[0-9A-F-]+\})') {
        L "msi uninstall: $($a.DisplayName) $($matches[1])"
        $p = Start-Process msiexec.exe -ArgumentList "/x $($matches[1]) /qn /norestart" -Wait -PassThru -WindowStyle Hidden; L "  exit $($p.ExitCode)"
    }
}

# 4) Armoury Crate 앱(스토어 앱, 모든 사용자) + 서비스 제거기
Get-AppxPackage -AllUsers -Name 'B9ECED6F.ArmouryCrate' | ForEach-Object { L "appx remove $($_.PackageFullName)"; Remove-AppxPackage -Package $_.PackageFullName -AllUsers -ErrorAction SilentlyContinue }
Get-AppxProvisionedPackage -Online | Where-Object { $_.DisplayName -eq 'B9ECED6F.ArmouryCrate' } | ForEach-Object { Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName -ErrorAction SilentlyContinue | Out-Null }
$acu = 'C:\Program Files\ASUS\Armoury Crate Service\ArmouryCrate.Uninstaller.exe'
if (Test-Path $acu) { L "Armoury Crate Service uninstaller"; $p = Start-Process $acu -ArgumentList '-silent' -Wait -PassThru; L "  exit $($p.ExitCode)" }

# 5) MSI Center (스토어 앱 + SDK/서비스)
Get-AppxPackage -AllUsers -Name '9426MICRO-STARINTERNATION.MSICenter' | ForEach-Object { L "appx remove $($_.PackageFullName)"; Remove-AppxPackage -Package $_.PackageFullName -AllUsers -ErrorAction SilentlyContinue }
$msiu = 'C:\Program Files (x86)\MSI\MSI Center\unins000.exe'
if (Test-Path $msiu) { L "MSI Center SDK uninstall"; $p = Start-Process $msiu -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru; L "  exit $($p.ExitCode)" }

# 6) 결과
L "== remaining"
Get-ItemProperty $keys -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -match 'AURA|Armoury|ENE|AIOFan|Ambient|ROG Live|GameSDK|MSI Center|Mystic|AniMe|Update Helper' } | ForEach-Object { L "  left: $($_.DisplayName)" }
Get-Service | Where-Object { $_.Name -match 'LightingService|Mystic|LightKeeper|MSI_|ArmouryCrate|ROGLive' } | ForEach-Object { L "  svc: $($_.Name) $($_.Status)" }
L "done"
