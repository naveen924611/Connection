New-Item -ItemType Directory -Path "$PSScriptRoot\release" -Force | Out-Null
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /unsafe /optimize+ /platform:x64 /out:"$PSScriptRoot\Probe.exe" "$PSScriptRoot\Probe.cs"
if ($LASTEXITCODE) {throw 'Build failed'}
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /unsafe /optimize+ /platform:x64 /target:winexe "/resource:$PSScriptRoot\Group.ps1,Group.ps1" /out:"$PSScriptRoot\release\Connection.exe" "$PSScriptRoot\Connection.cs" "$PSScriptRoot\Home.cs" "$PSScriptRoot\Pair.cs" "$PSScriptRoot\Viewer.cs" "$PSScriptRoot\Meter.cs" "$PSScriptRoot\Blit.cs" "$PSScriptRoot\PatchCodec.cs" "$PSScriptRoot\Motion.cs" "$PSScriptRoot\Presenter.cs" "$PSScriptRoot\Performance.cs" "$PSScriptRoot\CaptureBuffer.cs" "$PSScriptRoot\Duplication.cs" "$PSScriptRoot\Devices.cs" "$PSScriptRoot\Remote.cs" "$PSScriptRoot\TwoChecks.cs" /reference:System.Security.dll
if ($LASTEXITCODE) {throw 'App build failed'}
