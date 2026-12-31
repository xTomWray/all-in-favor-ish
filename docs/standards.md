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
