# Test the app on an iPhone simulator

`build/ci-ios.sh` holds every iOS check. It needs a Mac, so GitHub lends one when you start the job by hand.

## On GitHub

1. Open **Actions > iPhone simulator** in the repository.
2. Choose **Run workflow**, pick the branch and confirm.
3. When it ends, download **ios-reports** from the run's page. It has the versions used, test report, logs and
   screenshots.

Nothing else starts the job: not a push, a pull request or a schedule. It uses a standard runner, which is free while the
repository is public. If the repository becomes private, check the price of macOS runners first.

Sometimes GitHub has no free Mac, and the run ends with "The job was not acquired". Start it again later.

## On your own Mac

Install Xcode 27.2 with its iOS 27.2 simulator, the .NET SDK from `global.json`, a JDK 17 or later, and Python 3. Then:

```shell
./build/ci-ios.sh
```

The script installs the pinned iOS and Android workloads and downloads a pinned Maestro. `PHONE` and `RUNTIME` choose
another simulator, for example `RUNTIME=iOS-27-0`.

## What it checks

| Step | It fails when |
| --- | --- |
| Build | The Debug app does not build, or a package differs from the lock file |
| Encrypted storage | SQLCipher or the Keychain does not work, a restart loses data, or the file opens without its key |
| Flows | The [local server](server.md) does not start, or a flow in `tests/e2e` fails, is missing from the report, or the report is empty |

The flows are the same ones that [Android runs](e2e.md).

## What it does not prove

- A simulator is not an iPhone. Signing, speed, and the Keychain on a locked phone still need a real one.
- A simulator has no airplane mode. Answers to events have no service yet, so the offline flow still tests saving and
  restarting, but not losing a connection. The groups flow skips its offline notice.
- The Release app is not built or started here.
