$files = Get-ChildItem -Path src,tests -Include *.cs,*.xaml -Recurse | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
$nonAsciiFound = $false
foreach ($f in $files) {
    $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
    for ($i = 0; $i -lt $bytes.Length; $i++) {
        if ($bytes[$i] -gt 127) {
            Write-Host "Non-ASCII byte in: $($f.FullName) at offset $i"
            $nonAsciiFound = $true
            break
        }
    }
}
if (-not $nonAsciiFound) {
    Write-Host "SUCCESS: All files are 100% pure ASCII."
} else {
    exit 1
}
