$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
Write-Host 'UVC2Cymple - Steam Frame (Linux ARM64)'
$addr = Read-Host 'Steam Frame IPv4'
$ip = $null
if (-not [ipaddress]::TryParse($addr,[ref]$ip) -or $ip.AddressFamily -ne 'InterNetwork' -or $ip.ToString() -ne $addr) {
    throw 'Enter the IPv4 shown on Steam Frame'
}
$dest = "steamos@$addr"
Write-Host '1. Install/update and open menu   2. Open installed menu only'
if ((Read-Host 'Choose [1/2]') -eq '1') {
    $want = (Get-Content -LiteralPath .\SHA256SUMS | Select-String '  uvc2cymple$').Line.Split(' ')[0]
    if ((Get-FileHash -LiteralPath .\uvc2cymple).Hash -ne $want) { throw 'Invalid binary checksum' }
    ssh.exe $dest 'test $(uname -m) = aarch64 && mkdir -p UVC2Cymple'
    if ($LASTEXITCODE) {throw 'Check SSH, Developer Mode and CPU architecture.'}
    scp.exe .\uvc2cymple .\menu.sh .\SHA256SUMS "${dest}:UVC2Cymple/"
    if ($LASTEXITCODE) {throw 'Transfer failed. Stop the existing service first if updating.'}
}
ssh.exe -t $dest 'cd UVC2Cymple && sha256sum -c SHA256SUMS && bash menu.sh'
if ($LASTEXITCODE) {throw 'Could not launch menu, or foreground operation stopped.'}
