<#
.SYNOPSIS
Runs one named suite of checks, the same way in a terminal and in Jenkins.
.DESCRIPTION
fast     Locked restore, format check, build and portable tests, including encrypted storage.
android  Locked restore and Debug build of the Android app.

Works in Windows PowerShell 5.1 and PowerShell 7. Exits with 0 only when every step passed. Reports and timings go to
the ignored folder artifacts\<suite>, which each run replaces.
.PARAMETER Suite
The suite to run.
.PARAMETER BuildRoot
Where compiled output goes. The default is artifacts\build, or a folder in the local application data when the
repository is on a network share, because Windows can refuse to run programs from there.
.EXAMPLE
./build/ci.ps1 -Suite fast
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('fast', 'android')] [string] $Suite,
    [string] $BuildRoot
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$reports = Join-Path $repository "artifacts\$Suite"
$localData = Join-Path $env:LOCALAPPDATA 'AllInFavorish'
$steps = New-Object System.Collections.Generic.List[object]

function Invoke-Step([string] $Name, [scriptblock] $Action) {
    Write-Host "== $Name"
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $passed = $false
    try {
        $global:LASTEXITCODE = 0
        & $Action
        if ($LASTEXITCODE -ne 0) { throw "'$Name' failed with exit code $LASTEXITCODE." }
        $passed = $true
    }
    finally {
        $steps.Add([pscustomobject]@{
                name = $Name; passed = $passed; seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
            })
    }
}

function Test-NetworkPath([string] $Path) {
    if ($Path.StartsWith('\\')) { return $true }
    (New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($Path))).DriveType -eq 'Network'
}

function Install-SqlCipher {
    # The library depends only on these two files, so one build serves every run until either of them changes.
    $inputs = 'build-sqlcipher.ps1', 'libtomcrypt-sources.txt' | ForEach-Object {
        (Get-FileHash (Join-Path $repository "native\$_") -Algorithm SHA256).Hash.Substring(0, 16)
    }
    $cached = Join-Path $localData "sqlcipher\$($inputs -join '-')\sqlcipher.dll"
    $library = Join-Path $repository 'native\lib\sqlcipher.dll'
    if (-not (Test-Path $cached)) {
        & (Join-Path $repository 'native\build-sqlcipher.ps1')
        New-Item -ItemType Directory -Force (Split-Path $cached) | Out-Null
        Copy-Item $library $cached
    }
    New-Item -ItemType Directory -Force (Split-Path $library) | Out-Null
    Copy-Item $cached $library -Force
}

function Invoke-Tests([string] $Project) {
    $report = "$Project.junit.xml"
    dotnet test --project "tests/$Project/$Project.csproj" --no-build --results-directory $reports `
        --report-xunit-junit --report-xunit-junit-filename $report
    $testExit = $LASTEXITCODE

    # A crashed or empty run must not look like a pass, so the report itself is checked as well as the exit code.
    $path = Join-Path $reports $report
    if (-not (Test-Path $path)) { throw "$Project wrote no test report (exit code $testExit)." }
    $cases = ([xml](Get-Content $path -Raw -Encoding UTF8)).SelectNodes('//testcase')
    $failed = @($cases | Where-Object { $_.SelectSingleNode('failure|error') }).Count
    Write-Host "$Project report: $($cases.Count) tests, $failed failed"
    if ($cases.Count -eq 0) { throw "$Project ran no tests." }
    if ($failed -gt 0) { throw "$Project has $failed failed test(s)." }
    $global:LASTEXITCODE = $testExit
}

function Invoke-FastSuite {
    Invoke-Step 'SQLCipher' { Install-SqlCipher }
    Invoke-Step 'Locked restore' { dotnet restore AllInFavorish.slnx --locked-mode }
    Invoke-Step 'Format check' { dotnet format AllInFavorish.slnx --no-restore --verify-no-changes }
    $projects = 'AllInFavorish.Tests', 'AllInFavorish.Local.Tests'
    foreach ($project in $projects) {
        Invoke-Step "Build $project" { dotnet build "tests/$project/$project.csproj" --no-restore }
    }
    foreach ($project in $projects) {
        Invoke-Step "Test $project" { Invoke-Tests $project }
    }
}

function Invoke-AndroidSuite {
    $project = 'src/AllInFavorish.Mobile/AllInFavorish.Mobile.csproj'
    Invoke-Step 'Locked restore' { dotnet restore $project --locked-mode }

    # Embedding the assemblies makes a package that installs on its own. A normal Debug build leaves them out.
    Invoke-Step 'Build Android Debug' {
        dotnet build $project --no-restore -f net11.0-android -c Debug -p:EmbedAssembliesIntoApk=true
    }
    Invoke-Step 'Collect package' {
        $package = Join-Path $BuildRoot 'bin\AllInFavorish.Mobile\debug_net11.0-android\*-Signed.apk'
        if (-not (Test-Path $package)) { throw 'The build produced no signed package.' }
        Copy-Item $package $reports
    }
}

$total = [Diagnostics.Stopwatch]::StartNew()
$exitCode = 1
Push-Location $repository
try {
    if (Test-Path $reports) { Remove-Item $reports -Recurse -Force }
    New-Item -ItemType Directory -Force $reports | Out-Null
    if (-not $BuildRoot) {
        $BuildRoot = if (Test-NetworkPath $repository) { Join-Path $localData 'build' } else { Join-Path $repository 'artifacts\build' }
    }

    # MSBuild reads this variable as its own setting, so every dotnet command shares one output folder.
    $env:ArtifactsPath = $BuildRoot
    # Without this, build processes stay alive after the script and can hold a Jenkins workspace open.
    $env:MSBUILDDISABLENODEREUSE = '1'
    $env:DOTNET_NOLOGO = '1'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

    if ($Suite -eq 'fast') { Invoke-FastSuite } else { Invoke-AndroidSuite }
    $exitCode = 0
}
catch {
    Write-Host "FAILED: $_"
}
finally {
    Pop-Location
    [pscustomobject]@{
        suite = $Suite; passed = ($exitCode -eq 0); seconds = [math]::Round($total.Elapsed.TotalSeconds, 1); steps = $steps
    } | ConvertTo-Json -Depth 3 | Set-Content (Join-Path $reports 'summary.json') -Encoding UTF8
    $steps | Format-Table name, passed, seconds -AutoSize | Out-String | Write-Host
}

Write-Host "$Suite suite: $(if ($exitCode -eq 0) { 'passed' } else { 'failed' })"
exit $exitCode
