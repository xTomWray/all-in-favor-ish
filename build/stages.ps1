<#
.SYNOPSIS
Keeps track of which confirmed behaviors have a test, as docs/stages.md describes.
.DESCRIPTION
check  Fails when a record is broken, a linked test is missing, or a confirmed expectation was rewritten. Lists every
       confirmed stage that has no test yet and how long it has waited. A missing test doesn't fail the check, so the next
       feature never waits for it.
add    Records that a person confirmed a stage. The same confirmation again changes nothing. Another expected result
       becomes the next revision, which needs its own test.
next   Prints the task for the test author of the oldest stage that nobody works on yet.

Works in Windows PowerShell 5.1 and PowerShell 7.
.PARAMETER Action
What to do.
.PARAMETER Stage
The stage as demo, ticket and behavior, for example D01.MOB-03.answer-survives.
.PARAMETER Issue
The number of the GitHub issue.
.PARAMETER Expected
What the person saw and confirmed, in one sentence.
.PARAMETER Source
The address where the person confirmed it, such as the issue or pull request.
.PARAMETER Commit
The commit that the person saw.
.PARAMETER Scenarios
The acceptance scenarios that apply, for example H02.
.PARAMETER Base
The branch that the work will be merged into.
.EXAMPLE
./build/stages.ps1 next
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)] [ValidateSet('check', 'add', 'next')] [string] $Action = 'check',
    [string] $Stage,
    [int] $Issue,
    [string] $Expected,
    [string] $Source,
    [string] $Commit,
    [string[]] $Scenarios = @(),
    [string] $Base = 'origin/main'
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$folder = Join-Path (Join-Path $repository 'tests') 'stages'
$stagePattern = '^D\d\d\.[A-Z0-9]+-\d\d\.[a-z0-9-]+$'

function Invoke-Git {
    $output = git -C $repository @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed with exit code $LASTEXITCODE." }
    $output
}

function Get-Records {
    foreach ($file in Get-ChildItem $folder -Filter '*.json' | Sort-Object Name) {
        try { $record = Get-Content $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json }
        catch { throw "$($file.Name) is not valid JSON. $_" }
        $record | Add-Member key $file.BaseName -PassThru
    }
}

# The values that a confirmation fixes. Links to tests can change later.
function Get-Confirmation($Record) {
    $Record.stage, $Record.revision, $Record.issue, $Record.expected, $Record.source, $Record.commit -join "`n"
}

function Find-Problems($Record) {
    foreach ($name in 'stage', 'revision', 'issue', 'expected', 'source', 'commit', 'confirmed') {
        if (-not $Record.$name) { "has no '$name'" }
    }
    if ($Record.stage -cnotmatch $stagePattern) { "has a stage that doesn't look like D01.MOB-03.answer-survives" }
    if ($Record.key -cne "$($Record.stage).r$($Record.revision)") { "should be named $($Record.stage).r$($Record.revision).json" }
    foreach ($test in @($Record.tests)) {
        if (-not (Test-Exists $test)) { "links to '$test', which doesn't exist" }
    }
    if (@($Record.tests).Count -and -not $Record.provenBy) { "links to tests but doesn't say in 'provenBy' which defect they caught" }
}

# A flow is written as its name, and an xUnit test as Class.Method.
function Test-Exists([string] $Test) {
    $class, $method = $Test -split '\.', 2
    if (-not $method) { return Test-Path (Join-Path $repository "tests/e2e/$Test.yaml") }
    foreach ($file in Get-ChildItem (Join-Path $repository 'tests') -Recurse -Filter "$class.cs") {
        if (Select-String -Path $file.FullName -Pattern "^\s+public .*\b$([regex]::Escape($method))\(" -Quiet) { return $true }
    }
    $false
}

# A rewritten confirmation would leave its test proving something that nobody confirmed.
function Find-History($Records) {
    git -C $repository rev-parse --verify --quiet "$Base^{commit}" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Cannot find $Base to compare with. Run 'git fetch origin' first." }
    $from = Invoke-Git merge-base $Base HEAD
    if ($from -eq (Invoke-Git rev-parse HEAD)) { $from = Invoke-Git rev-parse 'HEAD^1' }

    $known = @(Invoke-Git ls-tree -r --name-only --full-tree $from tests/stages/ | Where-Object { $_ -like '*.json' })
    foreach ($path in $known) {
        $key = [IO.Path]::GetFileNameWithoutExtension($path)
        $now = @($Records | Where-Object key -CEQ $key)
        if (-not $now) { "$key was removed. A confirmation stays."; continue }
        $before = (Invoke-Git show "${from}:$path") -join "`n" | ConvertFrom-Json
        if ((Get-Confirmation $before) -cne (Get-Confirmation $now[0])) {
            "$key changes what was confirmed. Record a new revision with 'add'."
        }
    }

    # Otherwise a test author could confirm their own work, and each new test could ask for another one.
    $changed = @(Invoke-Git diff --name-only $from HEAD '--' tests)
    $new = @($changed | Where-Object { $_ -like 'tests/stages/*.json' -and $known -notcontains $_ })
    $tests = @($changed | Where-Object { $_ -notlike 'tests/stages/*' })
    if ($new -and $tests) { "This change confirms a stage and also changes tests ($($tests[0])). Do that in two changes." }
}

# Only the newest revision of a stage describes the app, so only that one can wait for a test.
function Get-Waiting($Records) {
    $Records | Group-Object stage | ForEach-Object { $_.Group | Sort-Object { [int]$_.revision } | Select-Object -Last 1 } |
        Where-Object { -not @($_.tests).Count } | Sort-Object { [datetime]$_.confirmed }
}

$records = @(Get-Records)
$waiting = @(Get-Waiting $records)
$taken = @(Invoke-Git branch --all --format '%(refname:short)') -replace '^origin/', ''

switch ($Action) {
    'check' {
        $problems = @(foreach ($record in $records) { Find-Problems $record | ForEach-Object { "$($record.key) $_." } })
        $problems += @(Find-History $records)
        Write-Host "$($records.Count) confirmed stage(s), $($waiting.Count) without a test."
        foreach ($record in $waiting) {
            $days = [int][math]::Floor(((Get-Date).ToUniversalTime() - ([datetime]$record.confirmed).ToUniversalTime()).TotalDays)
            $state = if ($record.blocked) { "blocked: $($record.blocked)" }
            elseif ($taken -contains "claude/stage-$($record.key)") { 'in progress' } else { 'not started' }
            Write-Host "  $($record.key)  waits $days day(s), $state"
        }
        foreach ($record in $records | Where-Object gap) { Write-Host "  $($record.key)  not covered: $($record.gap)" }
        if ($problems) {
            $problems | ForEach-Object { Write-Host "  $_" }
            throw "$($problems.Count) problem(s) with confirmed stages. See docs/stages.md."
        }
    }
    'add' {
        if ($Stage -cnotmatch $stagePattern) { throw 'Write the stage like D01.MOB-03.answer-survives.' }
        if (-not ($Issue -and $Expected -and $Source -and $Commit)) { throw 'Give -Issue, -Expected, -Source and -Commit.' }
        $Commit = Invoke-Git rev-parse --verify "$Commit^{commit}"
        $last = $records | Where-Object stage -CEQ $Stage | Sort-Object { [int]$_.revision } | Select-Object -Last 1
        if ($last -and $last.expected -ceq $Expected) {
            Write-Host "$($last.key) is already recorded. Nothing changed."
            return
        }
        $revision = 1 + $(if ($last) { [int]$last.revision } else { 0 })
        $record = [ordered]@{
            stage = $Stage; revision = $revision; issue = $Issue; expected = $Expected; scenarios = @($Scenarios)
            confirmed = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ'); source = $Source; commit = $Commit
            tests = @(); provenBy = ''; gap = ''; blocked = ''
        }
        $text = ($record | ConvertTo-Json) -replace "`r`n", "`n"
        [IO.File]::WriteAllText((Join-Path $folder "$Stage.r$revision.json"), "$text`n")
        Write-Host "Recorded $Stage.r$revision. Commit it by itself."
    }
    'next' {
        $record = $waiting | Where-Object { -not $_.blocked -and $taken -notcontains "claude/stage-$($_.key)" } |
            Select-Object -First 1
        if (-not $record) { Write-Host 'No confirmed stage is waiting for a test author.'; return }
        $brief = Get-Content (Join-Path $folder 'author-brief.md') -Raw -Encoding UTF8
        foreach ($name in 'key', 'issue', 'expected', 'commit') { $brief = $brief.Replace("{$name}", [string]$record.$name) }
        $brief.Replace('{scenarios}', $(if (@($record.scenarios).Count) { @($record.scenarios) -join ', ' } else { 'none' }))
    }
}
