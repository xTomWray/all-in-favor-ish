# Test one confirmed behavior: {key}

A person confirmed this behavior on commit {commit}, for issue #{issue}:

> {expected}

Acceptance scenarios: {scenarios}

## What to do

1. Create the branch `claude/stage-{key}` from `main` and push it. That reserves the task.
2. Look for a test that already proves the behavior. If there is one, link it. Otherwise extend or add one, at the lowest
   level that can prove it: xUnit for logic and storage, a Maestro flow only for what a person does on the screen.
3. Prove the test. It must pass on the confirmed commit, fail when you break the behavior on purpose, and pass on the
   newest `main`. Undo the break, and say in `provenBy` what you broke.
4. Fill in `tests` in `tests/stages/{key}.json`, and `gap` with anything the test can't show, such as an iPhone that
   nobody ran it on. Run `./build/ci.ps1 -Suite fast`, and open a pull request.

## Limits

- Change files under `tests` only, and the list of flows in `build/ci.ps1` and `docs/e2e.md` when you add a flow.
- Use fictional data only. You need no account, key or password.
- Do not add, change or remove a confirmation, and do not approve or merge your own pull request.

## When to stop

- The behavior is broken on `main`: don't change the app or weaken the test. Say so on the issue.
- You can't prove it after three different tries, or it needs something that doesn't exist yet: write the reason in
  `blocked`, and open a pull request with only that.
