# Coding standards

The build enforces these rules, so a local build, Visual Studio and CI all report the same problems.

| Rule | Where it is set | What you see |
| --- | --- | --- |
| Every warning is an error | `Directory.Build.props` | The build fails |
| Nullable reference types | `Directory.Build.props` | `CS86xx` |
| .NET analyzers, recommended set | `Directory.Build.props` | `CAxxxx` |
| Code style | `.editorconfig` | `IDExxxx` |
| XML documentation on public members | `Directory.Build.props` | `CS1591`, `CS1572`, `CS1573` |
| Pinned packages | `Directory.Packages.props` and `packages.lock.json` | `NU1004` |

There are three exceptions:

- Test classes may leave out XML documentation (`tests/Directory.Build.props`), and their names may use underscores.
- Published package advisories (`NU1901` to `NU1904`) stay warnings, so a new advisory does not break an old commit.
- The iOS delegate classes keep Apple's names.

Fix a finding instead of suppressing it. If a rule really does not fit, suppress it for the smallest scope and say why
next to it.

## Commit messages

Write the first line as [Conventional Commits](https://www.conventionalcommits.org/) describes: a type, a colon, and a
short command.

```text
fix: center the answer buttons
```

| Type | Use it for |
| --- | --- |
| `feat` | Something new that a user can do or see |
| `fix` | A bug fix |
| `docs` | Documentation only |
| `test` | Tests only |
| `refactor` | A code change that neither adds a feature nor fixes a bug |
| `perf` | A speed or memory improvement |
| `style` | Formatting only |
| `build` | Packages, project files and build scripts |
| `ci` | Jenkins and the checks it runs |
| `chore` | Upkeep that fits no other type |
| `revert` | Undoing an earlier commit |

- Choose the type by what the change does for the user. A feature that comes with tests and documentation is a `feat`.
- You can name the area in parentheses, such as `fix(rsvp): keep the answer after a restart`.
- Put `!` before the colon when the change breaks something that others rely on, and explain it in the message.
- Name a pull request the same way, because GitHub uses its title as the message when you squash.

`build/check-commits.ps1` checks the first line as part of the fast suite. It skips merge commits and every commit made
before this rule. To correct your last message, run `git commit --amend`. Do not rewrite commits that are already on
`main`.

## Linking issues

Name the issue in the pull request's description, by its GitHub number:

- `Closes #14` when the pull request meets every acceptance criterion. GitHub closes the issue when it merges into `main`.
- `Part of #14` when it does not. Say what is still missing, and the issue stays open.

Write the keyword again for each issue, as in `Closes #14, closes #15`. Our own ticket IDs, such as `MOB-03`, do not
link. A small change that has no issue can say so.

## Before you push

```powershell
./build/ci.ps1 -Suite fast
```

This runs every check above and the tests. [jenkins.md](jenkins.md) describes it.

Run `dotnet format AllInFavorish.slnx --no-restore` to repair formatting.

## Changing a package

Edit the version in `Directory.Packages.props`, run `dotnet restore AllInFavorish.slnx`, and commit the changed
`packages.lock.json` files with it. A locked restore fails when they do not match.

## Writing documentation comments

Say what a caller needs to know and cannot see in the signature: units, limits, what `null` means, what is thrown and
when. The build checks that a comment exists and names real parameters. Only a reviewer can check that it is true.
