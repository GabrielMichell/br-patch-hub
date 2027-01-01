param([Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference = "Stop"
$assets = Join-Path $Root "novo\www\assets"
Get-ChildItem -Path $assets -Filter "*.b64" | ForEach-Object {
    $target = Join-Path $assets ($_.Name -replace "\.b64$", "")
    [IO.File]::WriteAllBytes($target, [Convert]::FromBase64String((Get-Content -Raw $_.FullName)))
}
$ico = [Convert]::FromBase64String((Get-Content -Raw (Join-Path $Root "novo\br-patch-hub.ico.b64")))
[IO.File]::WriteAllBytes((Join-Path $Root "br-patch-hub.ico"), $ico)
[IO.File]::WriteAllBytes((Join-Path $Root "novo\br-patch-hub.ico"), $ico)
