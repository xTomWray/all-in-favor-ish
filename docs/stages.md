# A test for every confirmed behavior

When a person confirms that something works, it should keep working. Each confirmed behavior, a *stage*, has a small
file in `tests/stages` that says what was confirmed, on which commit, and which tests prove it.

The next feature never waits for these tests. The fast suite lists the stages that have none, and for how long.

## Record a confirmation

Only record what a person really confirmed, and link to where they did. Run this on a branch from `main`:

```powershell
./build/stages.ps1 add -Stage D01.MOB-03.answer-survives -Issue 14 -Commit origin/main -Scenarios H02 `
    -Expected 'An answer given offline survives a restart, and is not counted until it is confirmed.' `
    -Source https://github.com/xTomWray/all-in-favor-ish/issues/14
```

- The same confirmation again changes nothing, so it can't ask for a second test.
- Another `-Expected` text becomes the next revision, which needs its own test. The old file stays.
- Confirm in one pull request and change tests in another. The check refuses both together, so a new test can't confirm
  something and ask for yet another test.

## Write the test

```powershell
./build/stages.ps1 next
```

This prints the task for the oldest stage that nobody works on: what to prove, which files may change and when to stop.
Give it to a test author, such as a new Claude session. Pushing the branch that the task names reserves it.

The author fills in these fields of the stage's file:

| Field | What it says |
| --- | --- |
| `tests` | A flow's name, such as `offline-rsvp`, or an xUnit test as `Class.Method` |
| `provenBy` | What was broken on purpose, and that the test caught it |
| `gap` | What the tests can't show yet, or empty |
| `blocked` | Why there is no test, when the author had to stop |

An author never approves their own work: the link counts when a person merges the pull request.

## What the check refuses

`./build/stages.ps1 check` runs in the fast suite. It fails when a file is incomplete, a linked test no longer exists, a
confirmation was changed or removed, or one change both confirms a stage and changes tests. A stage without a test is
only listed.

It doesn't start test authors by itself, and it can't tell whether a test is a good one.
