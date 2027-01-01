<#
.SYNOPSIS
Opens the app on a virtual phone that you can click around in. build\play.cmd starts this script.
.DESCRIPTION
Builds the Debug app, starts the phone aif-play in a window, installs the app over the old version and opens it. Your
answers stay. The phone is created when it is missing. The tests use another phone, so they never touch this one.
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

Push-Location $repository
try {
    New-Item -ItemType Directory -Force $logs | Out-Null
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
        --disable-build-servers -p:RestoreLockedMode=true -p:EmbedAssembliesIntoApk=true
    if ($LASTEXITCODE -ne 0) { throw 'The app did not build. The first error above says why.' }

    Show-Step 'Step 2 of 3: Starting the phone.'
    Start-Phone $phoneSdk

    Show-Step 'Step 3 of 3: Installing and opening the app.'
    & $adb -s $serial install -r (Join-Path $BuildRoot "bin\AllInFavorish.Mobile\debug_net11.0-android\$appId-Signed.apk")
    if ($LASTEXITCODE -ne 0) { throw 'The phone did not accept the app. The lines above say why.' }
    $screen = & $adb -s $serial shell cmd package resolve-activity --brief -c android.intent.category.LAUNCHER $appId |
        Select-Object -Last 1
    & $adb -s $serial shell am start -W -n $screen | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "The app did not open. Tap its icon in the phone's list of apps." }

    Write-Host "`nThe app is open in the phone's window." -ForegroundColor Green
    exit 0
}
catch {
    Write-Host "`nThat didn't work: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host 'Then double-click play.cmd again. Nothing on the phone was deleted.'
    exit 1
}
finally { Pop-Location }
