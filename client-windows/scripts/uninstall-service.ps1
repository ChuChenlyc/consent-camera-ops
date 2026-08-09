param(
    [string]$ServiceName = "ConsentCameraOpsClient"
)

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    Stop-Service -Name $ServiceName -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Host
    Write-Host "Removed service: $ServiceName"
} else {
    Write-Host "Service not found: $ServiceName"
}
