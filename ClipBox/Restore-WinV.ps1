$ErrorActionPreference = 'Stop'
$keyPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
$current = (Get-ItemProperty -Path $keyPath -Name DisabledHotkeys -ErrorAction SilentlyContinue).DisabledHotkeys
if ($null -ne $current) {
    $updated = ([string]$current).Replace('V', '').Replace('v', '')
    Remove-ItemProperty -Path $keyPath -Name DisabledHotkeys -ErrorAction SilentlyContinue
    if ($updated.Length -gt 0) {
        New-ItemProperty -Path $keyPath -Name DisabledHotkeys -PropertyType ExpandString -Value $updated -Force | Out-Null
    }
}
Write-Host 'Win+V has been removed from DisabledHotkeys.'
Write-Host 'Sign out of Windows and sign in again for the change to take effect.'
