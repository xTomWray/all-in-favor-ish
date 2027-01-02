<#
.SYNOPSIS
Opens the app on a virtual phone that you can click around in. build\play.cmd starts this script.
.DESCRIPTION
Builds the Debug app, starts the phone aif-play in a window, installs the app over the old version and opens it. Your
answers stay. The phone is created when it is missing. A local server for groups runs until the phone is closed, and it
keeps them for the next time. The tests use another phone and another server, so they never touch these.

On a network folder, it also puts a shortcut on the desktop, because Windows can refuse a double-click there.
.PARAMETER BuildRoot
Where compiled output goes. The default is artifacts\play, or a folder in the local application data when the repository
is on a network share.
#>
[CmdletBinding()]
param([string] $BuildRoot)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'common.ps1')

$phone = 'aif-play'
# The tests use 5580, and other tools count up from 5554.
$port = 5570
$serial = "emulator-$port"
# The tests use 5080.
$serverPort = 5081
$appId = 'com.example.allinfavorish'
$logs = Join-Path $localData 'play'
$setup = 'docs\setup.md lists what to install.'

function Show-Step([string] $Text) { Write-Host "`n$Text" -ForegroundColor Cyan }

# Visual Studio's folders come first. A folder named Android\sdk on any local drive also works, for a small system drive.
function Find-Sdk([string] $Content) {
    $places = @($env:ANDROID_SDK_ROOT, $env:ANDROID_HOME, "$env:LOCALAPPDATA\Android\Sdk",
        "${env:ProgramFiles(x86)}\Android\android-sdk", "$env:ProgramFiles\Android\android-sdk")
    $places += [IO.DriveInfo]::GetDrives() | Where-Object { $_.DriveType -eq 'Fixed' -and $_.IsReady } |
        ForEach-Object { Join-Path $_.Name 'Android\sdk' }
    $places | Where-Object { $_ -and (Test-Path (Join-Path $_ $Content)) } | Select-Object -First 1
}

function Find-PhoneFolder([string] $Sdk) {
    if ($env:ANDROID_AVD_HOME) { return $env:ANDROID_AVD_HOME }
    $beside = Join-Path (Split-Path $Sdk -Parent) 'avd'
    if (Test-Path $beside) { $beside } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.android\avd' }
}

function New-Phone([string] $Sdk, [string] $Folder) {
    $image = Get-ChildItem (Join-Path $Sdk 'system-images\android-*\google_apis\x86_64') -Directory |
        Sort-Object { [double]($_.Parent.Parent.Name -replace '^android-(\d+(\.\d+)?).*', '$1') } | Select-Object -Last 1
    if (-not $image) { throw "There is no Android system image for a virtual phone. docs\e2e.md names it under 'Set up'." }
    $level = $image.Parent.Parent.Name
    $files = Join-Path $Folder "$phone.avd"
    New-Item -ItemType Directory -Force $files | Out-Null
    # The emulator fills in every setting that is missing here.
    @(
        'PlayStore.enabled=no', 'abi.type=x86_64', 'hw.cpu.arch=x86_64', 'hw.cpu.ncore=4', 'hw.ramSize=3072'
        'hw.gpu.enabled=yes', 'hw.gpu.mode=auto', 'hw.keyboard=yes'
        'hw.lcd.width=1080', 'hw.lcd.height=2400', 'hw.lcd.density=420', 'disk.dataPartition.size=6G'
        'tag.id=google_apis', "image.sysdir.1=system-images\$level\google_apis\x86_64\"
    ) | Set-Content (Join-Path $files 'config.ini')
    # This file makes the phone exist, so it comes last.
    "path=$files", "target=$level" | Set-Content (Join-Path $Folder "$phone.ini")
}

# Some network drives let a person read a file but not start it. The shortcut is on this computer and lets cmd read the
# file, so it works there, also after git has replaced the file.
function Set-DesktopShortcut {
    $target = Join-Path $PSScriptRoot 'play.cmd'
    if (-not $target.StartsWith('\\')) {
        # play.cmd can run from a drive letter that exists only for a moment, so the shortcut needs the full address.
        $share = (Get-CimInstance Win32_LogicalDisk -Filter "DeviceID = '$($target.Substring(0, 2))'").ProviderName
        if (-not $share) { return }
        $target = $share + $target.Substring(2)
    }
    $file = Join-Path ([Environment]::GetFolderPath('Desktop')) 'All in Favor-ish.lnk'
    $isNew = -not (Test-Path $file)
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($file)
    $shortcut.TargetPath = $env:ComSpec
    $shortcut.Arguments = "/c `"`"$target`"`""
    # cmd cannot start in a network folder.
    $shortcut.WorkingDirectory = $env:SystemRoot
    $shortcut.Description = 'Opens the app on a virtual phone'
    $shortcut.Save()
    if ($isNew) { Write-Host "Next time, double-click 'All in Favor-ish' on your desktop." -ForegroundColor Green }
}

function Test-PhoneReady {
    "$(& $adb devices)" -match "$serial\s+device" -and
    "$(& $adb -s $serial shell getprop sys.boot_completed)".Trim() -eq '1'
}

function Start-Phone([string] $Sdk) {
    $process = $null
    if ("$(& $adb devices)" -match $serial) {
        $name = "$(& $adb -s $serial emu avd name | Select-Object -First 1)".Trim()
        if ($name -and $name -ne $phone) { throw "Another virtual phone, $name, is in the way. Close it." }
    }
    else {
        New-EmulatorSettingsFolder
        $folder = Find-PhoneFolder $Sdk
        $env:ANDROID_SDK_ROOT = $Sdk
        $env:ANDROID_AVD_HOME = $folder
        if (-not (Test-Path (Join-Path $folder "$phone.ini"))) {
            Write-Host 'Creating the phone. This happens only once.'
            New-Phone $Sdk $folder
        }
        # Hidden applies to the emulator's console, not to the phone's own window.
        $process = Start-Process (Join-Path $Sdk 'emulator\emulator.exe') "-avd $phone -port $port -no-boot-anim -no-metrics" `
            -PassThru -WindowStyle Hidden -RedirectStandardOutput (Join-Path $logs 'phone.log') `
            -RedirectStandardError (Join-Path $logs 'phone-errors.log')
    }

    $deadline = (Get-Date).AddMinutes(6)
    while (-not (Test-PhoneReady)) {
        if ($process -and $process.HasExited) { throw "The phone closed while it was starting. Its log is in $logs." }
        if ((Get-Date) -ge $deadline) {
            throw "The phone did not start within 6 minutes. Close it and some other programs. Its log is in $logs."
        }
        Start-Sleep -Seconds 2
    }
    # A new phone can be so busy that Android covers the app with "System UI isn't responding".
    & $adb -s $serial shell settings put global hide_error_dialogs 1
}

function Find-Listener([int] $LocalPort) {
    Get-NetTCPConnection -LocalPort $LocalPort -State Listen -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty OwningProcess
}

# A server from an earlier start holds the files that the build replaces.
function Stop-Server {
    $id = Find-Listener $serverPort
    if (-not $id) { return }
    if ((Get-CimInstance Win32_Process -Filter "ProcessId = $id").CommandLine -notlike "*AllInFavorish.Api.dll*--StopWithProcess*") {
        $name = (Get-Process -Id $id -ErrorAction SilentlyContinue).ProcessName
        throw "Another program, $name (process $id), uses port $serverPort. Close it."
    }
    taskkill /PID $id /T /F | Out-Null
    $deadline = (Get-Date).AddSeconds(30)
    while ((Find-Listener $serverPort) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
}

# Returns whether the server runs. Without it, everything but the groups still works, so a failure doesn't end the start.
function Start-Server {
    $phoneProcess = Find-Listener $port
    if (-not $phoneProcess) { return $false }
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    # It also stops by itself when the phone's window is closed.
    $options = "AllInFavorish.Api.dll --urls http://127.0.0.1:$serverPort --StopWithProcess $phoneProcess"
    $server = Start-Process dotnet $options -PassThru -WindowStyle Hidden `
        -WorkingDirectory (Join-Path $BuildRoot 'bin\AllInFavorish.Api\debug') `
        -RedirectStandardOutput (Join-Path $logs 'server.log') -RedirectStandardError (Join-Path $logs 'server-errors.log')
    # The first start also downloads the database.
    $deadline = (Get-Date).AddMinutes(3)
    while (-not $server.HasExited -and (Get-Date) -lt $deadline) {
        if (Test-Server "http://127.0.0.1:$serverPort/openapi/v1.json") { return $true }
        Start-Sleep -Milliseconds 500
    }
    $false
}

Push-Location $repository
try {
    New-Item -ItemType Directory -Force $logs | Out-Null
    if (Test-NetworkPath $repository) {
        try { Set-DesktopShortcut }
        catch { Write-Host "Could not put a shortcut on the desktop: $($_.Exception.Message)" -ForegroundColor Yellow }
    }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw ".NET is missing. $setup" }
    $buildSdk = Find-Sdk 'build-tools'
    if (-not $buildSdk) { throw "The Android build-tools are missing. $setup" }
    $phoneSdk = Find-Sdk 'emulator\emulator.exe'
    if (-not $phoneSdk) { throw "The Android emulator is missing. docs\e2e.md names it under 'Set up'." }
    $adb = Join-Path $phoneSdk 'platform-tools\adb.exe'
    if (-not (Test-Path $adb)) { throw "The Android platform-tools are missing in $phoneSdk. $setup" }

    if (-not $BuildRoot) {
        $BuildRoot = if (Test-NetworkPath $repository) { Join-Path $logs 'build' }
        else { Join-Path $repository 'artifacts\play' }
    }

    Show-Step 'Step 1 of 3: Building the app. The first time takes a few minutes.'
    # MSBuild reads these two as its own settings.
    $env:ArtifactsPath = $BuildRoot
    $env:AndroidSdkDirectory = $buildSdk
    $env:DOTNET_NOLOGO = '1'
    # Build servers would stay in memory beside the phone, and one started by another program can write to other folders.
    # Embedding the assemblies makes a package that installs on its own.
    dotnet build src/AllInFavorish.Mobile/AllInFavorish.Mobile.csproj -f net11.0-android -c Debug -v quiet `
        --disable-build-servers -p:RestoreLockedMode=true -p:EmbedAssembliesIntoApk=true -p:LocalServerPort=$serverPort
    if ($LASTEXITCODE -ne 0) { throw 'The app did not build. The first error above says why.' }
    Stop-Server
    dotnet build src/AllInFavorish.Api/AllInFavorish.Api.csproj -c Debug -v quiet --disable-build-servers -p:RestoreLockedMode=true
    if ($LASTEXITCODE -ne 0) { throw 'The server did not build. The first error above says why.' }

    Show-Step 'Step 2 of 3: Starting the phone.'
    Start-Phone $phoneSdk
    $hasServer = Start-Server

    Show-Step 'Step 3 of 3: Installing and opening the app.'
    & $adb -s $serial install -r (Join-Path $BuildRoot "bin\AllInFavorish.Mobile\debug_net11.0-android\$appId-Signed.apk")
    if ($LASTEXITCODE -ne 0) { throw 'The phone did not accept the app. The lines above say why.' }
    $screen = & $adb -s $serial shell cmd package resolve-activity --brief -c android.intent.category.LAUNCHER $appId |
        Select-Object -Last 1
    & $adb -s $serial shell am start -W -n $screen | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "The app did not open. Tap its icon in the phone's list of apps." }

    Write-Host "`nThe app is open in the phone's window." -ForegroundColor Green
    if (-not $hasServer) {
        Write-Host "Groups won't work this time, because their server did not start. docs\server.md says what it needs." `
            -ForegroundColor Yellow
        Write-Host "Its log is in $logs."
        # An exit code other than 0 keeps the window open, so that this can be read.
        exit 1
    }
    exit 0
}
catch {
    Write-Host "`nThat didn't work: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host 'Then start it again in the same way. Nothing on the phone was deleted.'
    exit 1
}
finally { Pop-Location }
