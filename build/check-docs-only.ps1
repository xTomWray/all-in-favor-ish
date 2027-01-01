<#
.SYNOPSIS
Exits with 0 when a branch changes only documentation, and with 1 when it changes anything else or nothing at all.
.DESCRIPTION
Documentation is everything in docs, and the Markdown files next to the solution. Jenkins uses this to skip the Android
work that such a change cannot affect.
.PARAMETER Base
The branch that the work will be merged into.
.EXAMPLE
./build/check-docs-only.ps1
#>
[CmdletBinding()]
param([string] $Base = 'origin/main')

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'common.ps1')
if ($Base -eq 'origin/main') { Update-Main $repository }

# Without rename detection, a source file that moves into docs also shows up as a deleted source file.
$changed = @(git -C $repository diff --name-only --no-renames "$Base...HEAD")
if ($LASTEXITCODE -ne 0) { throw "Cannot compare with $Base." }

$other = @($changed | Where-Object { $_ -cnotmatch '^(docs/.+|[^/]+\.md)$' })
Write-Host "$($changed.Count) changed file(s), $($other.Count) of them not documentation."
if ($changed.Count -gt 0 -and $other.Count -eq 0) { exit 0 }
exit 1
