$ErrorActionPreference = 'Stop'
$keyPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
if (-not (Test-Path $keyPath)) { New-Item -Path $keyPath -Force | Out-Null }
$current = (Get-ItemProperty -Path $keyPath -Name DisabledHotkeys -ErrorAction SilentlyContinue).DisabledHotkeys
$current = [string]$current
if ($current -notmatch 'V') {
    $updated = $current + 'V'
    Remove-ItemProperty -Path $keyPath -Name DisabledHotkeys -ErrorAction SilentlyContinue
    New-ItemProperty -Path $keyPath -Name DisabledHotkeys -PropertyType ExpandString -Value $updated -Force | Out-Null
}
Write-Host 'Win+V has been added to DisabledHotkeys.'
Write-Host 'Sign out of Windows and sign in again for the change to take effect.'
