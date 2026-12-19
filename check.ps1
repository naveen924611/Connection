& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /unsafe /optimize+ /platform:x64 /main:RenderCheck /out:RenderCheck.exe Connection.cs Home.cs Pair.cs Viewer.cs Meter.cs Blit.cs PatchCodec.cs Motion.cs Presenter.cs Performance.cs CaptureBuffer.cs Duplication.cs Workload.cs PaintBench.cs SessionCheck.cs RenderCheck.cs Devices.cs Remote.cs TwoChecks.cs /reference:System.Security.dll
if($LASTEXITCODE){throw 'Build failed'}
.\RenderCheck.exe @args
if ($LASTEXITCODE) { throw "Renderer tests failed" }
