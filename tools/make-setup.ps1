# 설치 파일 만들기: SGCtoys.exe + 엔진들을 하나로 묶어 dist\SGCtoys-Setup.exe
# 뺀 것: 번역 모델(4GB, 대시보드에서 받음), Mystic Light(이 PC의 MSI 그래픽카드 전용)
$ErrorActionPreference = 'Stop'; $root = Split-Path $PSScriptRoot; if (-not (Test-Path "$root\SGCfind.exe")) { cmd /c "$root\find\build.cmd" }; $dist = Join-Path $root 'dist'; New-Item -ItemType Directory -Force $dist | Out-Null
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$zip = Join-Path $dist 'payload.zip'; if (Test-Path $zip) { Remove-Item $zip }
$ff = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\Gyan.FFmpeg*\ffmpeg-*\bin\ffmpeg.exe" | Sort-Object FullName | Select-Object -Last 1
$list = @(@("$root\SGCtoys.exe", 'SGCtoys.exe'), @("$root\SGCfind.exe", 'SGCfind.exe'), @("$root\models\mpv\libmpv-2.dll", 'models/mpv/libmpv-2.dll'), @($ff.FullName, 'ffmpeg/ffmpeg.exe'), @((Join-Path $ff.Directory.Parent.FullName 'LICENSE'), 'ffmpeg/LICENSE'))
Get-ChildItem "$root\assets", "$root\chrome" -Recurse -File | ForEach-Object { $list += , @($_.FullName, $_.FullName.Substring($root.Length + 1).Replace('\', '/')) }
Get-ChildItem "$root\models\llama" -File | Where-Object { $_.Name -match '^(ggml.*\.dll|libomp\.dll|llama\.dll|llama-common\.dll|llama-server.*|mtmd\.dll|LICENSE.*)$' } | ForEach-Object { $list += , @($_.FullName, ('models/llama/' + $_.Name)) }
# 번역 엔진이 쓰는 Visual C++ 런타임. 안 깔린 PC에서도 켜지게 옆에 같이 둔다
$crt = Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft Visual Studio\*\*\VC\Redist\MSVC\*\x64\*.CRT", "$env:ProgramFiles\Microsoft Visual Studio\*\*\VC\Redist\MSVC\*\x64\*.CRT" -Directory | Sort-Object { [version]$_.Parent.Parent.Name } | Select-Object -Last 1
foreach ($n in 'msvcp140.dll', 'vcruntime140.dll', 'vcruntime140_1.dll') { $list += , @((Join-Path $crt.FullName $n), ('models/llama/' + $n)) }
$z = [IO.Compression.ZipFile]::Open($zip, 'Create'); foreach ($x in $list) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $x[0], $x[1], 'Optimal') }; $z.Dispose()
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /out:"$dist\SGCtoys-Setup.exe" /win32icon:"$root\assets\sgctoys.ico" /resource:"$zip,payload.zip" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll "$root\setup\Setup.cs"
Remove-Item $zip; Get-Item "$dist\SGCtoys-Setup.exe" | ForEach-Object { '{0} {1:n0}MB' -f $_.Name, ($_.Length / 1MB) }
