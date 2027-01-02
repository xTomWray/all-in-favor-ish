# How we work

All work starts as a GitHub issue and moves from left to right across
[our board](https://github.com/xTomWray/all-in-favor-ish/issues/views/MDQ6VmlldzQ3NTU2). We work in a continuous flow,
without sprints or weekly deadlines. A milestone, such as `D02 · Groups and invitations`, is a demo: it is finished when
its issues are closed and Mot has tried the result.

## The board

The columns are the issues' own statuses. Change an issue's status and its card moves, and the other way round.

| Status | What it means | What moves it on |
| --- | --- | --- |
| Backlog | We may do it, but not yet | It is ready (see below) and we want it soon |
| Todo | It can start now | Someone starts it and sets In progress |
| In progress | Someone is building it. At most three at once | A linked pull request opens |
| In review | It waits for Mot to look and merge | The pull request merges |
| Done | The issue is closed | |

GitHub moves some cards itself:

- A pull request that says `Closes #14` moves the issue to In review, or to In progress while it is a draft. Merging it
  closes the issue, which moves it to Done.
- `Part of #14` does not link the issue, so set its status by hand.
- Assigning a person to a Backlog issue moves it to Todo. Don't assign someone just to make a note.

When three issues are in progress, finish one before you start another. Half-done work helps nobody, and two changes to
the same screen get in each other's way.

Keep three to five issues in Todo. Mot decides which one is next.

## When an issue is ready

- It says what a person can do afterwards, and has acceptance criteria that can be checked.
- Every issue under "Depends on" is closed, or the issue says which part can be built without it.
- No open question for Mot would change what gets built.

## Name the branch

Use the commit type, the issue's number and a few plain words, such as `feat/99-month-calendar`. The types are the ones
in [standards.md](standards.md#commit-messages). Leave out the number when the work has no issue, as in
`docs/how-we-work`.

## When an issue is done

- Every acceptance criterion is met and ticked, with the evidence in the pull request.
- The fast suite passes. A change to a screen has also been seen on the virtual phone.
- The pull request is merged. If something is still missing, the issue stays open and says what.

## Who does what

| Role | Who | Job |
| --- | --- | --- |
| Product owner | Mot | Decides what matters next, tries each demo and merges |
| Developer and tester | Claude | Takes the next Todo issue, builds and tests it, and opens the pull request |

Claude writes and tests the code, so the only independent review is Mot's. A pull request says what nobody has checked.

## New ideas and bugs

Open an issue, however small, and it lands in Backlog. A bug that stops you from using the app goes to Todo and is next.
A small fix to documentation or a rule does not need an issue.

## After each demo

Mot tries the app. We then write down what was confusing, agree on one thing to do better, and choose the next Todo
issues.
