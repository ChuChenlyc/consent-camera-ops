param(
    [Parameter(Mandatory=$true)][string]$Title,
    [Parameter(Mandatory=$true)][string]$Message
)

# This helper is for interactive testing only. A Windows Service normally runs
# in Session 0, so normal PowerShell UI cannot reliably appear on the logged-in
# user's desktop. The service code uses WTSSendMessage instead.
Add-Type -AssemblyName PresentationFramework
$result = [System.Windows.MessageBox]::Show(
    $Message,
    $Title,
    [System.Windows.MessageBoxButton]::YesNo,
    [System.Windows.MessageBoxImage]::Question)

if ($result -eq [System.Windows.MessageBoxResult]::Yes) {
    exit 0
}

exit 1
