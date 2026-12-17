& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /unsafe /optimize+ /platform:x64 /main:RenderCheck /out:RenderCheck.exe Connection.cs Home.cs Pair.cs Viewer.cs Blit.cs PatchCodec.cs Motion.cs Presenter.cs Performance.cs CaptureBuffer.cs Duplication.cs Workload.cs PaintBench.cs RenderCheck.cs /reference:System.Security.dll
if($LASTEXITCODE){throw 'Build failed'}
.\RenderCheck.exe @args
if ($LASTEXITCODE) { throw "Renderer tests failed" }
