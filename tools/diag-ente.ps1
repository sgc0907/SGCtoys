# Ente 가져오기 실패 진단: 휴지통의 ente*.txt를 원래 자리로 되돌리고, 비밀키는 출력하지 않고 형식만 본다
$shell = New-Object -ComObject Shell.Application
$bin = $shell.Namespace(10)
foreach ($it in $bin.Items()) {
    if ($it.Name -like 'ente*') {
        $orig = $bin.GetDetailsOf($it, 1)
        "in recycle bin: " + $it.Name + " (from " + $orig + ")"
        $dest = Join-Path $orig $it.Name
        if ($dest -notlike '*SGCTEST*') {
            Move-Item -LiteralPath $it.Path -Destination "$env:USERPROFILE\ente-restored-$($it.Name)" -Force
            "restored to $env:USERPROFILE\ente-restored-$($it.Name)"
        }
    }
}
foreach ($f in Get-ChildItem "$env:USERPROFILE" -Filter 'ente-restored-*') {
    $bytes = [IO.File]::ReadAllBytes($f.FullName)
    "file " + $f.Name + " bytes=" + $bytes.Length + " head=" + (($bytes[0..3] | ForEach-Object { $_.ToString('X2') }) -join ' ')
    $t = [IO.File]::ReadAllText($f.FullName)
    $lines = $t -split "`r?`n" | Where-Object { $_.Trim() }
    "lines=" + $lines.Count
    foreach ($l in $lines | Select-Object -First 5) {
        # 비밀값은 가리고 구조만
        ($l -replace 'secret=[^&]*', 'secret=***' -replace '(otpauth://[a-z]+/)[^?]*', '$1<label>')
    }
}
"otp.dat bytes: " + (Get-Item "$env:APPDATA\SGCtoys\otp.dat" -ErrorAction SilentlyContinue).Length
