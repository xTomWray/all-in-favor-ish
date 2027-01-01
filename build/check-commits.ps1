<#
.SYNOPSIS
Checks that new commit messages follow Conventional Commits, as docs/standards.md describes.
.DESCRIPTION
On a branch, checks the commits that main does not have. On main, checks what the last merge or commit brought in.

Skips merge commits, and every commit made before this rule: a commit is only checked when it contains this script.
Throws when a message does not fit.
.PARAMETER Base
The branch that the work will be merged into.
.EXAMPLE
./build/check-commits.ps1
#>
[CmdletBinding()]
param([string] $Base = 'origin/main')

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$types = 'feat', 'fix', 'docs', 'style', 'refactor', 'perf', 'test', 'build', 'ci', 'chore', 'revert'
# The second form is the message that git revert and GitHub's Revert button write.
$pattern = "^(($($types -join '|'))(\([a-z0-9][a-z0-9-]*\))?!?: \S|Revert `")"

function Invoke-Git {
    $output = git -C $repository @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed with exit code $LASTEXITCODE." }
    $output
}

git -C $repository rev-parse --verify --quiet "$Base^{commit}" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Cannot find $Base to compare with. Run 'git fetch origin' first." }

$range = "$Base..HEAD"
if (-not (Invoke-Git rev-list --max-count=1 $range)) { $range = 'HEAD^1..HEAD' }

$checked = 0
$wrong = @()
foreach ($commit in @(Invoke-Git log --no-merges '--format=%H%x09%s' $range)) {
    $id, $subject = $commit -split "`t", 2
    if (-not (Invoke-Git ls-tree --full-tree --name-only $id build/check-commits.ps1)) { continue }
    $checked++
    if ($subject -cnotmatch $pattern) { $wrong += "  $($id.Substring(0, 8))  $subject" }
}

Write-Host "Checked $checked commit message(s) in $range."
if ($wrong) {
    $wrong | ForEach-Object { Write-Host $_ }
    throw "$($wrong.Count) commit message(s) do not look like 'fix: center the answer buttons'. See docs/standards.md."
}
