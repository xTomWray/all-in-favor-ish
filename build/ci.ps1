<#
.SYNOPSIS
Runs one named suite of checks, the same way in a terminal and in Jenkins.
.DESCRIPTION
fast     Commit messages, confirmed stages, locked restore, format check, build and portable tests, including encrypted
         storage and the local server. Also checks that a Release server has no test identities.
android  Locked restore, a check that a Release build has no demo data, and the Debug build of the Android app.
e2e      Runs the Maestro flows in tests\e2e on a virtual Android phone, with a local server. Only one run at a time uses the phone.

Works in Windows PowerShell 5.1 and PowerShell 7. Exits with 0 only when every step passed. Reports and timings go to
the ignored folder artifacts\<suite>, which each run replaces.
.PARAMETER Suite
The suite to run.
.PARAMETER BuildRoot
Where compiled output goes. The default is artifacts\build, or a folder in the local application data when the
repository is on a network share, because Windows can refuse to run programs from there.
.PARAMETER Package
The Android package that the e2e suite tests, for example the one from the android suite. Without it, the suite builds
one.
.PARAMETER Avd
The virtual phone that the e2e suite uses.
.PARAMETER LockMinutes
How long the e2e suite waits for another run to finish with the virtual phone. When the time is up, the exit code is 75,
so that Jenkins can tell a busy phone from a failed check. The android suite waits for that run too, but only when you pass
this parameter.
.EXAMPLE
./build/ci.ps1 -Suite fast
.EXAMPLE
./build/ci.ps1 -Suite e2e -Package artifacts/android/com.example.allinfavorish-Signed.apk
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('fast', 'android', 'e2e')] [string] $Suite,
    [string] $BuildRoot,
    [string] $Package,
    [string] $Avd = 'aif-api36',
    [int] $LockMinutes = 30
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$reports = Join-Path $repository "artifacts\$Suite"
$steps = New-Object System.Collections.Generic.List[object]
. (Join-Path $PSScriptRoot 'common.ps1')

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

# Stops a run that the computer has no room for. Otherwise it fails later, in a way that looks like a fault in the code.
# Full disks stay full, but memory often comes back when another build ends, so the run waits a while for that.
function Assert-Room([double] $MemoryGB, [double] $DiskGB, [string[]] $Folders) {
    foreach ($drive in $Folders | ForEach-Object { [IO.Path]::GetPathRoot($_) } | Sort-Object -Unique) {
        # Windows doesn't tell the free space of a network address this way, and compiled output never goes there.
        if ($drive.StartsWith('\\')) { continue }
        $free = [math]::Round((New-Object IO.DriveInfo $drive).AvailableFreeSpace / 1GB, 1)
        Write-Host "Free on ${drive}: $free GB, needed: $DiskGB GB"
        if ($free -lt $DiskGB) { throw "Not enough disk space on $drive, $free GB free but $DiskGB GB needed." }
    }

    $enough = { (Get-FreeMemory) -ge $MemoryGB }
    if (-not (& $enough)) { Write-Host "Waiting up to 5 minutes for $MemoryGB GB of free memory." }
    $ready = Wait-Until 300 $enough
    $free = Get-FreeMemory
    Write-Host "Free memory: $free GB, needed: $MemoryGB GB"
    if (-not $ready) { throw "Not enough memory, $free GB free but $MemoryGB GB needed." }
}

function Get-FreeMemory {
    # Windows counts in KB here.
    [math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB, 1)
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

# A crashed or empty run must not look like a pass, so the report itself is checked as well as the exit code. Returns the
# names of the tests that ran.
function Assert-Report([string] $Name, [string] $Path, [int] $TestExit) {
    if (-not (Test-Path $Path)) { throw "$Name wrote no test report (exit code $TestExit)." }
    $text = Get-Content $Path -Raw -Encoding UTF8
    if (-not $text) { throw "$Name wrote an empty test report (exit code $TestExit)." }
    $cases = @(([xml]$text).SelectNodes('//testcase'))
    $failed = @($cases | Where-Object { $_.SelectSingleNode('failure|error') } | ForEach-Object { $_.GetAttribute('name') })
    Write-Host "$Name report: $($cases.Count) tests, $($failed.Count) failed"
    if ($cases.Count -eq 0) { throw "$Name ran no tests." }
    if ($failed.Count -gt 0) { throw "$Name has $($failed.Count) failed test(s): $($failed -join ', ')." }
    $cases | ForEach-Object { $_.GetAttribute('name') }
}

function Invoke-Tests([string] $Project) {
    $report = "$Project.junit.xml"
    dotnet test --project "tests/$Project/$Project.csproj" --no-build --results-directory $reports `
        --report-xunit-junit --report-xunit-junit-filename $report
    $testExit = $LASTEXITCODE

    Assert-Report $Project (Join-Path $reports $report) $testExit | Out-Null
    $global:LASTEXITCODE = $testExit
}

# Fails when a compiled assembly contains one of the texts. It must contain $Expected, which proves that it was readable.
function Assert-Absent([string] $Assembly, [string] $Expected, [string[]] $Forbidden) {
    $bytes = [IO.File]::ReadAllBytes($Assembly)
    # Names are stored as UTF-8 and text as UTF-16, which can start at an odd position.
    $content = [Text.Encoding]::UTF8.GetString($bytes) + [Text.Encoding]::Unicode.GetString($bytes) +
    [Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1)
    if (-not $content.Contains($Expected)) { throw 'The check cannot read the Release assembly.' }
    $found = $Forbidden | Where-Object { $content.Contains($_) }
    if ($found) { throw "The Release build contains demo data: $($found -join ', ')." }
}

function Invoke-FastSuite {
    Invoke-Step 'Check memory and disk' { Assert-Room 1 1 $BuildRoot, $env:TEMP }
    Invoke-Step 'Commit messages' {
        Update-Main $repository
        & (Join-Path $PSScriptRoot 'check-commits.ps1')
    }
    Invoke-Step 'Confirmed stages' { & (Join-Path $PSScriptRoot 'stages.ps1') check }
    Invoke-Step 'SQLCipher' { Install-SqlCipher }
    Invoke-Step 'Locked restore' { dotnet restore AllInFavorish.slnx --locked-mode }
    Invoke-Step 'Format check' { dotnet format AllInFavorish.slnx --no-restore --verify-no-changes }
    $projects = 'AllInFavorish.Tests', 'AllInFavorish.Local.Tests', 'AllInFavorish.Api.Tests'
    foreach ($project in $projects) {
        Invoke-Step "Build $project" { dotnet build "tests/$project/$project.csproj" --no-restore }
    }
    foreach ($project in $projects) {
        Invoke-Step "Test $project" { Invoke-Tests $project }
    }
    Invoke-Step 'Check the Release server has no test identities' {
        dotnet build src/AllInFavorish.Api/AllInFavorish.Api.csproj --no-restore -c Release
        if ($LASTEXITCODE -ne 0) { throw 'The Release build failed.' }
        Assert-Absent (Join-Path $BuildRoot 'bin\AllInFavorish.Api\release\AllInFavorish.Api.dll') 'NoSignInHandler' `
            ('Api.Development', 'TestSignIn', 'synthetic-', 'Weekend Crew', 'Taylor North')
    }
}

function Invoke-AndroidSuite {
    $project = 'src/AllInFavorish.Mobile/AllInFavorish.Mobile.csproj'
    Invoke-Step 'Check memory and disk' { Assert-Room 2 2 $BuildRoot, $env:TEMP }
    Invoke-Step 'Locked restore' { dotnet restore $project --locked-mode }

    # The format check of the fast suite can leave rough resource numbers in this folder. The Android build takes them for
    # finished while this marker exists, and the app then closes as soon as it opens. Without it, they are written again.
    Remove-Item (Join-Path $BuildRoot 'obj\AllInFavorish.Mobile\*_net11.0-android\R.cs.flag') -ErrorAction SilentlyContinue

    Invoke-Step 'Check Release has no demo data' {
        # Compile alone would leave embedded files out of the assembly, and the check could not see them.
        dotnet build $project --no-restore -f net11.0-android -c Release '-t:PrepareResources;Compile'
        if ($LASTEXITCODE -ne 0) { throw 'The Release compile failed.' }
        Assert-Absent (Join-Path $BuildRoot 'obj\AllInFavorish.Mobile\release_net11.0-android\AllInFavorish.Mobile.dll') `
            'SignedOutSession' ('Mobile.Demo', 'DemoPage', 'LocalServerPort', 'Fixture', 'synthetic-', 'Imaginary Bistro', 'Weekend Crew', 'Taylor North')
    }

    # Embedding the assemblies makes a package that installs on its own. A normal Debug build leaves them out.
    Invoke-Step 'Build Android Debug' {
        dotnet build $project --no-restore -f net11.0-android -c Debug -p:EmbedAssembliesIntoApk=true
    }
    Invoke-Step 'Collect package' {
        $built = Join-Path $BuildRoot 'bin\AllInFavorish.Mobile\debug_net11.0-android\*-Signed.apk'
        if (-not (Test-Path $built)) { throw 'The build produced no signed package.' }
        Copy-Item $built $reports
    }
}

function Invoke-EndToEndSuite {
    # The report must contain exactly these flows, so a flow that is dropped or not run fails the suite.
    $expectedFlows = 'calendar', 'demo-profile', 'friends', 'groups', 'offline-rsvp', 'open-event', 'own-plan', 'shortcuts'
    $maestroVersion = '2.14.0'
    $appId = 'com.example.allinfavorish'
    $port = 5580
    $serial = "emulator-$port"

    $sdk = if ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { $env:ANDROID_HOME }
    $env:MAESTRO_CLI_NO_ANALYTICS = '1'
    $env:MAESTRO_CLI_ANALYSIS_NOTIFICATION_DISABLED = 'true'
    $env:MAESTRO_DISABLE_UPDATE_CHECK = 'true'

    # Maestro keeps its open sessions in the home folder, and for 21 seconds after a crash the next run would try to join
    # the dead one and fail. A new home for each run avoids that. Maestro also leaves a copy of the app in its temp folder
    # each time a flow clears the app, so that folder is in the same place and goes away with it.
    $script:maestroHome = Join-Path $BuildRoot 'maestro-home'
    if (Test-Path $maestroHome) { Remove-Item $maestroHome -Recurse -Force }
    $maestroTemp = Join-Path $maestroHome 'temp'
    New-Item -ItemType Directory -Force $maestroTemp | Out-Null
    $env:MAESTRO_OPTS = "`"-Duser.home=$maestroHome`" `"-Djava.io.tmpdir=$maestroTemp`""

    Invoke-Step 'Check tools' {
        if (-not $sdk) { throw 'Set ANDROID_SDK_ROOT to the Android SDK folder.' }
        if (-not $env:MAESTRO_HOME) { throw 'Set MAESTRO_HOME to the unpacked Maestro folder, which contains bin.' }
        $script:adb = Join-Path $sdk 'platform-tools\adb.exe'
        $script:emulator = Join-Path $sdk 'emulator\emulator.exe'
        $script:maestro = Join-Path $env:MAESTRO_HOME 'bin\maestro.bat'
        foreach ($tool in $adb, $emulator, $maestro) { if (-not (Test-Path $tool)) { throw "Not found: $tool" } }
        $version = "$(& $maestro --version | Select-Object -Last 1)".Trim()
        if ($version -ne $maestroVersion) { throw "Expected Maestro $maestroVersion but found '$version'." }
    }

    if ($Package) {
        Invoke-Step 'Take package' {
            $found = @(Get-Item $Package -ErrorAction SilentlyContinue)
            if ($found.Count -ne 1) { throw "Expected one package at '$Package' but found $($found.Count)." }
            Copy-Item $found[0].FullName $reports
        }
    }
    else { Invoke-AndroidSuite }

    Invoke-Step 'Check memory, disk and acceleration' {
        Assert-Room 3 1 $BuildRoot, $env:TEMP
        # Without acceleration the phone would still start, but far too slowly for the flows.
        & $emulator -accel-check
        if ($LASTEXITCODE -ne 0) { throw 'The virtual phone has no hardware acceleration on this computer.' }
    }

    $script:startedPhone = $null
    $script:phoneLogs = @()
    $script:server = $null
    try {
        Invoke-Step 'Start the local server' { Start-Server }
        Invoke-Step 'Start the virtual phone' { Start-Phone $serial $port }
        Invoke-Step 'Install the app' {
            # A crashed run can leave the phone offline, so every run starts and ends online.
            & $adb -s $serial shell cmd connectivity airplane-mode disable
            Disable-PhoneWifi $serial
            if (& $adb -s $serial shell pm list packages $appId) { & $adb -s $serial uninstall $appId }
            & $adb -s $serial install (Get-Item (Join-Path $reports '*.apk')).FullName
        }
        Invoke-Step 'Run the flows' {
            $report = Join-Path $reports 'e2e.junit.xml'
            & $maestro --device $serial test --no-ansi --format JUNIT --output $report `
                --test-output-dir (Join-Path $reports 'maestro') tests/e2e
            $testExit = $LASTEXITCODE
            $ran = @(Assert-Report 'Maestro' $report $testExit)
            if (Compare-Object $expectedFlows $ran) {
                throw "Expected the flows $($expectedFlows -join ', ') but the report has $($ran -join ', ')."
            }
            $global:LASTEXITCODE = $testExit
        }
    }
    finally {
        # First, because a phone that doesn't stop ends this block. The database is a child process of the server.
        if ($server -and -not $server.HasExited) { taskkill /PID $server.Id /T /F | Out-Null }
        if ("$(& $adb devices)" -match "$serial\s+device") {
            & $adb -s $serial shell cmd connectivity airplane-mode disable
            Write-Host "Airplane mode after the run: $(& $adb -s $serial shell settings get global airplane_mode_on)"
        }
        if ($startedPhone) { Stop-Phone $serial }
    }
}

# The flows use a server of their own, which starts with the demo friends and forgets everything afterwards.
function Start-Server {
    $address = 'http://127.0.0.1:5080/openapi/v1.json'
    if (Test-Server $address) { throw 'Another local server is running on port 5080. Stop it first.' }
    $project = 'src/AllInFavorish.Api/AllInFavorish.Api.csproj'
    dotnet restore $project --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'The locked restore of the server failed.' }
    dotnet build $project --no-restore -c Debug
    if ($LASTEXITCODE -ne 0) { throw 'The server did not build.' }

    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $log = Join-Path $reports 'server.log'
    # An aborted build never reaches the cleanup below, so the server also stops by itself when this process is gone.
    # The log has every request with its time, so that a slow or missing answer in a flow can be explained.
    $options = '--LocalDatabase:InMemory true --Logging:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics Information ' +
        "--Logging:Console:FormatterName simple --Logging:Console:FormatterOptions:TimestampFormat HH:mm:ss.fff_ --StopWithProcess $PID"
    $script:server = Start-Process dotnet "AllInFavorish.Api.dll $options" `
        -PassThru -WindowStyle Hidden `
        -WorkingDirectory (Join-Path $BuildRoot 'bin\AllInFavorish.Api\debug') `
        -RedirectStandardOutput $log -RedirectStandardError (Join-Path $reports 'server-errors.log')
    # The first start also downloads the database.
    $deadline = (Get-Date).AddMinutes(3)
    while (-not (Test-Server $address)) {
        if ($server.HasExited -or (Get-Date) -ge $deadline) {
            Get-Content $log, (Join-Path $reports 'server-errors.log') -Tail 40 | Write-Host
            throw 'The local server did not start.'
        }
        Start-Sleep -Milliseconds 500
    }
}

# Windows closes the file when this process ends for any reason, so a crashed run cannot keep the phone reserved. The
# shared folder makes this work across accounts. Other accounts may only read the file, so it is opened for reading.
function Lock-Phone {
    $path = Join-Path $env:ProgramData 'AllInFavorish\virtual-phone.lock'
    New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null
    $deadline = (Get-Date).AddMinutes($LockMinutes)
    $waiting = $false
    while ($true) {
        try { return [IO.File]::Open($path, 'OpenOrCreate', 'Read', 'None') }
        catch [IO.IOException] {
            if ((Get-Date) -ge $deadline) {
                $script:phoneBusy = $true
                throw "Another run still uses the virtual phone after $LockMinutes minute(s)."
            }
            if (-not $waiting) { Write-Host 'Waiting for another run to finish with the virtual phone.' }
            $waiting = $true
            Start-Sleep -Seconds 2
        }
    }
}

# Sets $startedPhone only when the phone was not running yet, so that a phone someone else started stays on.
function Start-Phone([string] $Serial, [int] $Port) {
    if ("$(& $adb devices)" -match $Serial) {
        $name = "$(& $adb -s $Serial emu avd name | Select-Object -First 1)".Trim()
        if ($name -ne $Avd) { throw "$Serial is '$name', not '$Avd'." }
        Write-Host "$Avd is already running and stays on afterwards."
    }
    else {
        New-EmulatorSettingsFolder

        $options = "-avd $Avd -port $Port -no-window -no-audio -no-boot-anim -no-snapshot -gpu swiftshader_indirect"
        # Each run has its own names, because a helper of the last phone can still have the old logs open.
        $now = Get-Date -Format 'yyyyMMdd-HHmmss'
        $script:phoneLogs = "emulator-$now.log", "emulator-errors-$now.log" | ForEach-Object { Join-Path $reports $_ }
        $script:startedPhone = Start-Process $emulator $options -PassThru -WindowStyle Hidden `
            -RedirectStandardOutput $phoneLogs[0] -RedirectStandardError $phoneLogs[1]
    }

    $deadline = (Get-Date).AddMinutes(6)
    # A new phone is so busy that Android can say "System UI isn't responding" and cover the app, which fails every flow.
    # This setting hides such messages. It is tried until the phone accepts it, so that it applies before the start ends.
    $hideMessages = 'settings put global hide_error_dialogs 1 >/dev/null 2>&1; settings get global hide_error_dialogs 2>/dev/null'
    $hidden = $false
    try {
        while ("$(& $adb devices)" -notmatch "$Serial\s+device" -or
            "$(& $adb -s $Serial shell getprop sys.boot_completed)".Trim() -ne '1') {
            if ($startedPhone -and $startedPhone.HasExited) { throw 'The emulator stopped early.' }
            # A normal start writes less than 1 MB, so this only happens when the emulator repeats an error.
            if ($startedPhone -and (Get-Item $phoneLogs[0]).Length -gt 20MB) { throw 'The emulator keeps repeating an error.' }
            if ((Get-Date) -ge $deadline) { throw "$Avd did not start within 6 minutes." }
            if (-not $hidden -and "$(& $adb devices)" -match "$Serial\s+device") {
                $hidden = "$(& $adb -s $Serial shell $hideMessages)".Trim() -eq '1'
            }
            Start-Sleep -Seconds 2
        }
        if (-not $hidden -and "$(& $adb -s $Serial shell $hideMessages)".Trim() -ne '1') {
            throw "$Avd did not accept the setting that hides system messages."
        }
    }
    catch {
        if ($startedPhone) { Show-PhoneLogs }
        throw
    }
    $global:LASTEXITCODE = 0
}

# All virtual phones share one helper process for Wi-Fi, and it sometimes loses a connection without telling the app. Mobile
# data goes through the phone's own process.
function Disable-PhoneWifi([string] $Serial) {
    & $adb -s $Serial shell svc wifi disable
    $reachServer = 'nc -w 2 10.0.2.2 5080 </dev/null >/dev/null 2>&1 && echo reached'
    $onMobileData = {
        "$(& $adb -s $Serial shell settings get global wifi_on)".Trim() -eq '0' -and
        "$(& $adb -s $Serial shell $reachServer)".Trim() -eq 'reached'
    }
    if (-not (Wait-Until 60 $onMobileData)) { throw "$Avd can't reach the local server without Wi-Fi." }
    $global:LASTEXITCODE = 0
}

# Prints the end of both logs, with a repeated line only once, so that the console alone explains a failed start.
function Show-PhoneLogs {
    foreach ($log in $phoneLogs) {
        Write-Host "--- The last lines of $(Split-Path $log -Leaf)"
        Get-Content $log -Tail 40 | Group-Object | ForEach-Object {
            $line = $_.Name.Substring(0, [Math]::Min(300, $_.Name.Length))
            Write-Host $(if ($_.Count -gt 1) { "$line  (repeated $($_.Count) times)" } else { $line })
        }
    }
}

# Ends with an error only when the phone itself keeps running. Busy logs don't say anything about the app.
function Stop-Phone([string] $Serial) {
    # The emulator runs the phone in a child process, which can outlive it. An open handle keeps the process number from
    # being given to another program.
    $children = Get-CimInstance Win32_Process -Filter "ParentProcessId = $($startedPhone.Id) AND Name LIKE 'qemu-system%'"
    $phone = @($startedPhone) + @($children | ForEach-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue })
    $phone | ForEach-Object { $null = $_.Handle }
    if (-not $startedPhone.HasExited) { & $adb -s $Serial emu kill | Out-Null }

    # A phone that is short of memory can need more than 4 minutes, or never stop. The flows are over by then and a start
    # never uses a snapshot, so it is ended instead of failing a run that passed.
    if (-not (Wait-Until 120 { -not ($phone | Where-Object { -not $_.HasExited }) })) {
        Write-Host "$Avd did not stop by itself, so this run ends it."
        $phone | Where-Object { -not $_.HasExited } | Stop-Process -Force -ErrorAction SilentlyContinue
        if (-not (Wait-Until 240 { -not ($phone | Where-Object { -not $_.HasExited }) })) { throw "$Avd did not stop." }
    }
    Write-Host "Stopped $Avd."

    # The emulator's own helper watches the stop for 20 seconds, and holds the logs until then.
    if (Wait-Until 30 { -not (Find-FileHolder $phoneLogs) }) { return }
    # All of them are looked at before one is ended, because a helper can only be traced back while its parent runs.
    $holders = @(Find-FileHolder $phoneLogs | ForEach-Object {
        [pscustomobject]@{ Process = $_; Ours = Test-StartedBy $_.Id $phone.Id }
    })
    foreach ($holder in $holders) {
        $end = if ($holder.Ours) { ', so this run ends it' }
        Write-Host "$($holder.Process.ProcessName) (process $($holder.Process.Id)) still has the phone's logs open$end."
        if ($holder.Ours) { $holder.Process | Stop-Process -Force -ErrorAction SilentlyContinue }
    }
}

function Wait-Until([int] $Seconds, [scriptblock] $Condition) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while (-not (& $Condition)) {
        if ((Get-Date) -ge $deadline) { return $false }
        Start-Sleep -Milliseconds 500
    }
    $true
}

# Says whether one of the $Parents started the process, directly or through others. Helpers that a second phone may use
# as well don't count.
function Test-StartedBy([int] $Id, [int[]] $Parents) {
    $process = Get-CimInstance Win32_Process -Filter "ProcessId = $Id"
    if ($process.Name -in 'netsimd.exe', 'adb.exe') { return $false }
    while ($process) {
        if ($process.ParentProcessId -in $Parents) { return $true }
        $parent = Get-CimInstance Win32_Process -Filter "ProcessId = $($process.ParentProcessId)"
        # A parent that is younger than its child only has the number of the real one.
        if (-not $parent -or $parent.CreationDate -gt $process.CreationDate) { return $false }
        $process = $parent
    }
    $false
}

$total = [Diagnostics.Stopwatch]::StartNew()
$exitCode = 1
$phoneLock = $null
$phoneBusy = $false
$ownsReports = $false
Push-Location $repository
try {
    # This comes first because two e2e runs in one checkout also share the report folder.
    if ($Suite -eq 'e2e' -or $PSBoundParameters.ContainsKey('LockMinutes')) { Invoke-Step 'Reserve the virtual phone' { $script:phoneLock = Lock-Phone } }
    $ownsReports = $true
    # A phone log that is still open stays until the next run. Everything else has to go, so that no old report counts.
    Remove-Item (Join-Path $reports 'emulator-*.log') -Force -ErrorAction SilentlyContinue
    Get-ChildItem $reports -Exclude 'emulator-*.log' -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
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

    switch ($Suite) {
        'fast' { Invoke-FastSuite }
        'android' { Invoke-AndroidSuite }
        'e2e' { Invoke-EndToEndSuite }
    }
    $exitCode = 0
}
catch {
    Write-Host "$(if ($phoneBusy) { 'NOT STARTED' } else { 'FAILED' }): $_"
}
finally {
    Pop-Location
    if ($ownsReports) {
        [pscustomobject]@{
            suite = $Suite; passed = ($exitCode -eq 0); seconds = [math]::Round($total.Elapsed.TotalSeconds, 1); steps = $steps
        } | ConvertTo-Json -Depth 3 | Set-Content (Join-Path $reports 'summary.json') -Encoding UTF8
    }
    # Before the phone is released, because the next run in this build folder uses the same path.
    if ($maestroHome -and (Test-Path $maestroHome)) {
        try { Remove-Item $maestroHome -Recurse -Force -ErrorAction Stop }
        catch { Write-Host "WARNING: Could not remove ${maestroHome}: $_" }
    }
    if ($phoneLock) { $phoneLock.Dispose() }
    $steps | Format-Table name, passed, seconds -AutoSize | Out-String | Write-Host
}

if ($phoneBusy) { exit 75 }
Write-Host "$Suite suite: $(if ($exitCode -eq 0) { 'passed' } else { 'failed' })"
exit $exitCode
