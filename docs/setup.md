# Set up a development machine

The repository has three lanes:

| Lane | Projects | Needs |
| --- | --- | --- |
| Portable | `AllInFavorish.Core`, `AllInFavorish.Tests` | .NET only |
| Server | `AllInFavorish.Api`, `AllInFavorish.Api.Tests` | .NET and Java 17 or later. See [server.md](server.md) |
| Mobile | `AllInFavorish.Mobile` | .NET MAUI, plus the Android SDK or Xcode |

Run every command from the repository root.

## Portable lane (Windows or macOS)

Install:

- .NET SDK 11.0.101 or a later 11.0.1xx patch. `global.json` selects it.
- .NET 10 runtime. The core and its tests target `net10.0`, and SDK 11 does not include that runtime.

Check both with `dotnet --list-sdks` and `dotnet --list-runtimes`, then run the tests:

```shell
dotnet test --project tests/AllInFavorish.Tests/AllInFavorish.Tests.csproj
```

This restores and builds only the core and the tests, so it does not need the MAUI workload. Do not point it at
`AllInFavorish.slnx`, which also contains the mobile app.

## Android on Windows

Install Visual Studio 2026 with the **.NET Multi-platform App UI development** workload. It brings the MAUI workloads,
a JDK and an Android SDK. Without Visual Studio, run `dotnet workload install maui` and install JDK 21 and the
Android SDK yourself.

The Android SDK needs platform 37.0, build-tools and platform-tools. The app supports Android 7.0 (API 24) and later.

```shell
dotnet build src/AllInFavorish.Mobile/AllInFavorish.Mobile.csproj -f net11.0-android -c Debug
```

If the build cannot find the Android SDK or JDK, add
`-p:AndroidSdkDirectory="<android-sdk>" -p:JavaSdkDirectory="<jdk-21>"`.

## Android and iOS on macOS

Install the .NET SDK above, then:

```shell
dotnet workload install maui
```

For iOS, also install the Xcode version that the iOS workload asks for (Xcode 27.2 for workload 27.2), open it once to
finish its setup, and add an iOS simulator runtime. Then build for the simulator:

```shell
dotnet build src/AllInFavorish.Mobile/AllInFavorish.Mobile.csproj -f net11.0-ios -c Debug
```

> The iOS app builds and runs on GitHub's Macs. See [ios.md](ios.md).

The Android build command is the same as on Windows, once a JDK 21 and an Android SDK are installed.

## Working from a network share

Windows refuses to run programs, or load .NET libraries, from a share that grants read and write but not execute
permission. The tests then stop with `Access is denied`. Keep the source on the share and send build output to a
local folder:

```shell
dotnet test --project tests/AllInFavorish.Tests/AllInFavorish.Tests.csproj --artifacts-path "<local-folder>"
```

`dotnet build` accepts the same option.

## Demo data

Debug builds sign in one synthetic account with one fictional dinner. Answers to events have no service to go to yet, so
they stay pending. Groups come from the [local server](server.md): start it on the same computer, or the Groups tab works
offline with what the phone saved last.

**Demo** on the agenda opens a page that switches to one of two sets of invented people, from
`src/AllInFavorish.Mobile/Demo/Fixtures`:

- `synthetic-ci.json` has 12 friends, one group and three plans. The tests depend on it, so don't add to it.
- `synthetic-large.json` has 36 people, nine groups, couples, and plans from December to March. Extend this one for demos.

Both work the same way:

- **Load** checks the whole file, then imports it into an encrypted store of its own. Loading again keeps your answers.
- **Reset** deletes only that store and imports the file again. It also starts these people over on the local server. The other
  set and the dinner keep what they have.
- While a set is shown, the app's clock stands at the time in the file. The choice holds after a restart.
- The app shows the plans that the walkthrough's person can see and that have a date. The open poll is imported, but not
  shown yet. The walkthroughs and their expected results are checked, but never imported.

The project file leaves the `Demo` folder out of every other configuration, so a Release build starts with an
empty agenda. The `android` suite checks this. Use only invented people, places and events in this repository.

## Encrypted storage tests

These tests use the real SQLCipher library, which has no free ready-made Windows download. Build it once, and again
when its pinned version changes. On Windows this needs git and the Visual Studio C++ x64 tools:

```powershell
./native/build-sqlcipher.ps1
```

On Linux, run `native/build-sqlcipher.sh`. Then run the tests:

```shell
dotnet test --project tests/AllInFavorish.Local.Tests/AllInFavorish.Local.Tests.csproj
```

The Android and iOS builds download Zetetic's free Community libraries and check their SHA-256 hashes, so they do not
need this step.
