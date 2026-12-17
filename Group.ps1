# Run with Windows PowerShell 5.1. Keep this console open while connected.
$ErrorActionPreference='Stop'
$publisher = [Windows.Devices.WiFiDirect.WiFiDirectAdvertisementPublisher,Windows.Devices.WiFiDirect,ContentType=WindowsRuntime]::new()
$ad=$publisher.Advertisement
$ad.IsAutonomousGroupOwnerEnabled=$true
$legacy=$ad.LegacySettings
$legacy.IsEnabled=$true
$legacy.Ssid='Connection-'+[Guid]::NewGuid().ToString('N').Substring(0,6)
$key=[Windows.Security.Credentials.PasswordCredential,Windows.Security.Credentials,ContentType=WindowsRuntime]::new()
$key.Password=[Guid]::NewGuid().ToString('N').Substring(0,16)
$legacy.Passphrase=$key
try {
 $publisher.Start()
 Start-Sleep -Seconds 2
 if ($publisher.Status.ToString() -ne 'Started') {throw "Wi-Fi Direct status $($publisher.Status). Check adapter support and disable Mobile Hotspot before retrying."}
 [Console]::WriteLine($legacy.Ssid+"   /   "+$key.Password)
 [void][Console]::ReadLine()
} finally { $publisher.Stop() }

