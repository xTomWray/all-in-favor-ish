<#
.SYNOPSIS
Builds the SQLCipher library used by the portable tests on 64-bit Windows.
.DESCRIPTION
Phones use Zetetic's own builds instead. Needs git and the Visual Studio C++ x64 tools.
Writes native\lib\sqlcipher.dll. Sources and intermediate files stay in WorkDirectory.
.PARAMETER WorkDirectory
Where to build. Use a short local path, because the C++ tools are unreliable on network paths.
.EXAMPLE
./native/build-sqlcipher.ps1
#>
[CmdletBinding()]
param([string] $WorkDirectory = (Join-Path $env:LOCALAPPDATA 'AllInFavorish\native'))

$ErrorActionPreference = 'Stop'
$sqlcipherCommit = '9c847bda1c2a24f1fdec634399529253163766fc' # v4.22.0
$libtomcryptCommit = '7e7eb695d581782f04b24dc444cbfde86af59853' # v1.18.2

function Invoke-Checked([scriptblock] $Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "Command failed with exit code ${LASTEXITCODE}: $Command" }
}

function Get-Source([string] $Name, [string] $Url, [string] $Commit) {
    # A commit id also verifies the content that arrives.
    $path = Join-Path $WorkDirectory $Name
    Invoke-Checked { git init -q $path }
    Invoke-Checked { git -C $path -c core.autocrlf=false fetch -q --depth 1 $Url $Commit }
    Invoke-Checked { git -C $path -c core.autocrlf=false checkout -q --force FETCH_HEAD }
    $path
}

New-Item -ItemType Directory -Force $WorkDirectory, "$PSScriptRoot\lib" | Out-Null
$sqlcipher = Get-Source 'sqlcipher' 'https://github.com/sqlcipher/sqlcipher' $sqlcipherCommit
$libtomcrypt = Get-Source 'libtomcrypt' 'https://github.com/libtom/libtomcrypt' $libtomcryptCommit

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -prerelease -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'No Visual Studio C++ x64 tools were found.' }

$sources = Get-Content "$PSScriptRoot\libtomcrypt-sources.txt" | Where-Object { $_ } | ForEach-Object { $_ -replace '/', '\' }
$response = Join-Path $WorkDirectory 'cl.rsp'
@(
    '/nologo /LD /O2 /MT /w /MP /I src\headers'
    '/DLTC_SOURCE /DSQLITE_HAS_CODEC /DSQLCIPHER_CRYPTO_LIBTOMCRYPT /DSQLITE_THREADSAFE=1 /DSQLITE_TEMP_STORE=2'
    '/DSQLITE_EXTRA_INIT=sqlcipher_extra_init /DSQLITE_EXTRA_SHUTDOWN=sqlcipher_extra_shutdown'
    '/DSQLITE_API=__declspec(dllexport)'
    """$sqlcipher\sqlite3.c"""
    $sources
    '/Fe:sqlcipher.dll'
) | Set-Content $response -Encoding ascii

$script = Join-Path $WorkDirectory 'build.cmd'
@"
@echo off
call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
rem The makefile runs tools that it has just built. Some shells do not search the current folder for programs.
set "PATH=%PATH%;$sqlcipher"
cd /d "$sqlcipher" || exit /b 1
nmake /nologo /f Makefile.msc sqlite3.c || exit /b 1
cd /d "$libtomcrypt" || exit /b 1
cl @"$response" /link advapi32.lib || exit /b 1
"@ | Set-Content $script -Encoding ascii
Invoke-Checked { cmd /c $script }

Copy-Item "$libtomcrypt\sqlcipher.dll" "$PSScriptRoot\lib\sqlcipher.dll" -Force
Write-Host 'Built native\lib\sqlcipher.dll'
