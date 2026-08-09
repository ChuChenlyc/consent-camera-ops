param(
    [string]$ServiceName = "ConsentCameraOpsClient",
    [string]$DisplayName = "Consent Camera Ops Client",
    [string]$Description = "Consent-based camera assistance client. Camera opens only after local user approval.",
    [string]$ExePath = "$PSScriptRoot\..\publish\ConsentCameraOps.Client.exe"
)

$resolvedExe = Resolve-Path $ExePath -ErrorAction Stop

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    Write-Host "Service already exists: $ServiceName"
    exit 0
}

New-Service `
    -Name $ServiceName `
    -BinaryPathName "`"$resolvedExe`"" `
    -DisplayName $DisplayName `
    -Description $Description `
    -StartupType Automatic

Write-Host "Installed service: $ServiceName"
Write-Host "Start with: Start-Service $ServiceName"
