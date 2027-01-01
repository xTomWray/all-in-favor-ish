# How we work

All work starts as a [GitHub issue](https://github.com/xTomWray/all-in-favor-ish/issues) and moves across one board from
left to right. We work in a continuous flow, without sprints or weekly deadlines. A milestone, such as `D02 · Groups and
invitations`, is a demo: it is finished when its issues are closed and Mot has tried the result.

## The board

| Column | What it means | How an issue leaves it |
| --- | --- | --- |
| Backlog | We may do it, but not yet | It meets the "ready" rule below |
| Ready | It can start now. The top issue is next | Someone starts it |
| In progress | Someone is building it. At most three at once | Its pull request is open and the checks pass |
| In review | It waits for Mot to look and merge | The pull request is merged |
| Done | The issue is closed | |

When three issues are in progress, finish one before you start another. Half-done work helps nobody, and two changes to
the same screen get in each other's way.

Keep three to five issues in Ready, in the order we want them. Mot can change that order at any time.

## When an issue is ready

- It says what a person can do afterwards, and has acceptance criteria that can be checked.
- Every issue under "Depends on" is closed, or the issue says which part can be built without it.
- No open question for Mot would change what gets built.

## When an issue is done

- Every acceptance criterion is met and ticked, with the evidence in the pull request.
- The fast suite passes. A change to a screen has also been seen on the virtual phone.
- The pull request is merged. If something is still missing, the issue stays open and says what.

## Who does what

| Role | Who | Job |
| --- | --- | --- |
| Product owner | Mot | Decides what matters next, tries each demo and merges |
| Developer and tester | Claude | Takes the top Ready issue, builds and tests it, and opens the pull request |

Claude writes and tests the code, so the only independent review is Mot's. A pull request says what nobody has checked.

## New ideas and bugs

Open an issue, however small, and it lands in Backlog. A bug that stops you from using the app goes to the top of Ready.
A small fix to documentation or a rule does not need an issue.

## After each demo

Mot tries the app. We then write down what was confusing, agree on one thing to do better, and choose the next Ready
issues.
