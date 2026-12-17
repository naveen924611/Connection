# Publish the already reviewed, committed source and matching Windows binary.
# No background service, token storage or automatic uploads while using the app.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    function Invoke-CheckedGit {
        & git @args
        if ($LASTEXITCODE -ne 0) { throw "git $args failed" }
    }
    if ((Invoke-CheckedGit branch --show-current) -ne 'main') { throw 'Publish from main.' }
    if (Invoke-CheckedGit status --porcelain) { throw 'Commit the reviewed release files first.' }
    if ((Invoke-CheckedGit remote get-url --push origin) -ne 'https://github.com/naveen924611/Connection.git') {
        throw 'Unexpected publish destination.'
    }
    $exe = Join-Path $PSScriptRoot 'release\Connection.exe'
    $version = [System.Reflection.AssemblyName]::GetAssemblyName($exe).Version
    $tag = 'v' + $version.ToString(3)
    $head = Invoke-CheckedGit rev-parse HEAD
    if ((Invoke-CheckedGit rev-parse 'HEAD:release/Connection.exe') -ne (Invoke-CheckedGit hash-object $exe)) {
        throw 'Executable differs from the committed version.'
    }
    if (Invoke-CheckedGit tag --list $tag) {
        if ((Invoke-CheckedGit rev-list -1 $tag) -ne $head) { throw "Version $tag already exists. Increment the version." }
    }
    & .\check.ps1
    foreach ($mode in '--pair-test','--discovery-test','--test') {
        $test = Start-Process -FilePath $exe -ArgumentList $mode -PassThru -Wait -WindowStyle Hidden -RedirectStandardOutput "$PSScriptRoot\test-out.log" -RedirectStandardError "$PSScriptRoot\test-error.log"
        Get-Content test-out.log,test-error.log
        if ($test.ExitCode) { throw "Failed $mode" }
    }
    if (Invoke-CheckedGit status --porcelain) { throw 'Working tree changed during testing.' }
    if ((Invoke-CheckedGit rev-parse HEAD) -ne $head) { throw 'Commit changed during testing.' }
    if (!(Invoke-CheckedGit tag --list $tag)) { Invoke-CheckedGit tag $tag $head }
    Invoke-CheckedGit push --atomic -u origin main "refs/tags/$tag"
    $refs = Invoke-CheckedGit ls-remote origin refs/heads/main "refs/tags/$tag"
    if (@($refs | Where-Object { $_.StartsWith($head) }).Count -ne 2) { throw 'Remote verification failed.' }
    $refs
    Get-FileHash -LiteralPath $exe
} finally { Pop-Location }
