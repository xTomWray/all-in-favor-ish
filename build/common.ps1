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

# Returns the processes that have one of the files open. Windows' Restart Manager knows them, also for other accounts.
function Find-FileHolder([string[]] $Path) {
    if (-not ('AllInFavorish.FileHolders' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

namespace AllInFavorish
{
    public static class FileHolders
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Info
        {
            public int Id;
            public System.Runtime.InteropServices.ComTypes.FILETIME Started;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string App;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Service;
            public int Type;
            public uint Status;
            public uint Session;
            [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmStartSession(out uint session, int flags, System.Text.StringBuilder key);
        [DllImport("rstrtmgr.dll")]
        private static extern int RmEndSession(uint session);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        private static extern int RmRegisterResources(uint session, uint files, string[] names, uint a, IntPtr b, uint c, IntPtr d);
        [DllImport("rstrtmgr.dll")]
        private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] Info[] list, out uint reasons);

        public static int[] Find(string[] paths)
        {
            uint session, needed, reasons, count = 64;
            if (RmStartSession(out session, 0, new System.Text.StringBuilder(33)) != 0) { return new int[0]; }
            try
            {
                var list = new Info[count];
                if (RmRegisterResources(session, (uint)paths.Length, paths, 0, IntPtr.Zero, 0, IntPtr.Zero) != 0) { return new int[0]; }
                if (RmGetList(session, out needed, ref count, list, out reasons) != 0) { return new int[0]; }
                var ids = new int[count];
                for (var i = 0; i < count; i++) { ids[i] = list[i].Id; }
                return ids;
            }
            finally { RmEndSession(session); }
        }
    }
}
'@
    }
    [AllInFavorish.FileHolders]::Find($Path) | ForEach-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue }
}
