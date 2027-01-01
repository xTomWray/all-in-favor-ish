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

# Jenkins fetches only the branch that it builds, but some checks compare it with main. Without a network, an older copy of
# main has to do.
function Update-Main([string] $Repository) {
    # Windows PowerShell can stop at the progress that git writes to its error output.
    $ErrorActionPreference = 'Continue'
    $settings = @{ GIT_TERMINAL_PROMPT = '0'; GCM_INTERACTIVE = 'never' }
    $before = @{}
    foreach ($name in @($settings.Keys)) {
        $before[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name, $settings[$name])
    }
    try { $output = git -C $Repository fetch --no-tags origin '+refs/heads/main:refs/remotes/origin/main' 2>&1 }
    finally { foreach ($name in $before.Keys) { [Environment]::SetEnvironmentVariable($name, $before[$name]) } }
    if ($LASTEXITCODE -eq 0) { return }

    $reason = "$($output | Select-Object -Last 1)"
    git -C $Repository rev-parse --verify --quiet 'origin/main^{commit}' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Cannot fetch main to compare with: $reason" }
    Write-Host "Could not fetch main, so this compares with a copy that may be old: $reason"
    $global:LASTEXITCODE = 0
}
