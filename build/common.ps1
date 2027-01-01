# The parts that ci.ps1 and play.ps1 share.

# Files that must stay on this computer go here.
$localData = Join-Path $env:LOCALAPPDATA 'AllInFavorish'

function Test-NetworkPath([string] $Path) {
    if ($Path.StartsWith('\\')) { return $true }
    (New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($Path))).DriveType -eq 'Network'
}

# The emulator doesn't create its settings folder. Without it, as for a new build account, it never starts the phone and
# repeats one error in its log.
function New-EmulatorSettingsFolder {
    $settings = if ($env:ANDROID_EMULATOR_HOME) { $env:ANDROID_EMULATOR_HOME }
    else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.android' }
    New-Item -ItemType Directory -Force $settings | Out-Null
}

function Test-Server([string] $Address) {
    try { (Invoke-WebRequest $Address -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { $false }
}
