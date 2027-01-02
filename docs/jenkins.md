# Run the checks locally and in Jenkins

`build/ci.ps1` holds every check. The `Jenkinsfile` only calls it, so both places give the same result.

> The pipeline has passed in Jenkins on a separate Windows agent, for the branch that introduced it.

## In a terminal

```powershell
./build/ci.ps1 -Suite fast
./build/ci.ps1 -Suite android
./build/ci.ps1 -Suite e2e
```

If Windows blocks the script, start it with
`powershell -NoProfile -ExecutionPolicy Bypass -File build/ci.ps1 -Suite fast`.

| Suite | What it does |
| --- | --- |
| `fast` | Commit messages, [confirmed stages](stages.md), locked restore, format check, build, portable tests, encrypted storage tests and tests of the [local server](server.md) |
| `android` | Locked restore, Debug build, and a package that installs on its own |
| `e2e` | The app flows on a virtual Android phone. [e2e.md](e2e.md) covers its extra tools |

The exit code is 0 only when every step passed. A run also fails when a test project runs no tests or writes no report.
Test reports, the Android package and `summary.json` with step timings go to `artifacts/<suite>`.

SQLCipher is built on the first run and then reused until its build script or source list changes. Compiled output goes
to `artifacts/build`, or to your local application data folder when the repository is on a network share. Choose
another place with `-BuildRoot <folder>`. Do not run two suites at once with the same build folder.

## Set up Jenkins

You need a running Jenkins LTS with the suggested plugins, which include Pipeline, Git and JUnit. Also install the
**PowerShell** plugin if the `powershell` step is missing.

### 1. Keep builds off the controller

A build runs code from the repository, so it should not run as the account that holds Jenkins' own secrets.

1. Open **Manage Jenkins > Nodes > Built-In Node > Configure**.
2. Set **Number of executors** to `0` and save.

### 2. Add a Windows agent

1. Create a standard Windows account for builds, without administrator rights and separate from the Jenkins service
   account.
2. Give that account a short local work folder, such as `<drive>:\ci`. Avoid a network share: Windows can refuse to
   run programs from it.
3. In **Manage Jenkins > Nodes > New Node**, create a permanent agent:
   - **Number of executors:** `2`, so the fast checks run beside the Android lane.
   - **Remote root directory:** the work folder.
   - **Labels:** `windows-build android-emulator`.
   - **Usage:** only build jobs with matching labels.
   - **Launch method:** by connecting it to the controller, with **WebSocket** ticked.
4. Sign in as the build account and run the command that the node page shows. Treat the secret in it like a password,
   and never commit it.

The build account needs everything in [setup.md](setup.md): the .NET SDK, the .NET 10 runtime, git, the Visual Studio
C++ x64 tools, the MAUI workload, a JDK and the Android SDK. Install them for all users. The fast checks need
`JAVA_HOME` too, for the local server's database, which the first run downloads. The end-to-end stage also needs the
emulator, the virtual phone and Maestro from [e2e.md](e2e.md), with `JAVA_HOME`, `ANDROID_SDK_ROOT`, `MAESTRO_HOME`
and, if used, `ANDROID_AVD_HOME` set for that account. To check, run all three suites once in a terminal as that
account.

### 3. Connect GitHub

Jenkins reads the branches from GitHub and writes each result back, so a pull request shows whether its branch passed.

1. On GitHub, create a **fine-grained personal access token** for this repository only, with an expiry date:
   - **Commit statuses:** read and write.
   - **Contents:** read-only.
   - **Pull requests:** read-only.
2. In Jenkins, open **Manage Jenkins > Credentials** and add a **Username with password**. The username is your GitHub
   account, the password is the token, and `github-status` is a good ID. Never commit the token.
3. Under **Manage Jenkins > System**, set **Jenkins URL** to `http://localhost:8080/`, or to the port you chose.

Results stop appearing on GitHub when the token expires. Create a new one and replace the password in the credential.

### 4. Create the job

1. Choose **New Item > Multibranch Pipeline**.
2. Under **Branch Sources**, choose **Add source > GitHub**. This needs the **GitHub Branch Source** plugin. Pick the
   credential, enter the repository's HTTPS address and choose **Validate**.
3. Under **Behaviours**, set these three:
   - **Discover branches:** **Exclude branches that are also filed as PRs**. Otherwise a pull request builds twice.
   - **Discover pull requests from origin:** **The current pull request revision**.
   - **Discover pull requests from forks:** delete this entry. Code from forks would run on your computer as the build
     account.
4. Leave **Script Path** as `Jenkinsfile`.
5. Under **Scan Multibranch Pipeline Triggers**, tick **Periodically if not otherwise run** and choose 5 minutes. A
   Jenkins that listens only on this computer cannot receive GitHub webhooks.
6. Save. Jenkins finds the branches and pull requests, and builds each one.

Jenkins lists a pull request by its title and number, such as "feat: show a month calendar (#113)". `main` and branches
without an open pull request keep their branch name. Build only branches whose authors you trust.

If the job already has a **Git** source, delete it after you add the GitHub one. Changing the source or the discovery
settings builds every affected branch again. Jenkins may also remove the old entries together with their build history.

### Read the result on GitHub

A pull request shows the result as `continuous-integration/jenkins/pr-head`, and a branch without one shows it as
`continuous-integration/jenkins/branch`. The **Details** link opens only on the computer that runs Jenkins. The message
"Something is wrong with the build of this commit" often means that the build was cancelled, for example by a newer push.
It says nothing about the code until you have looked at the log.

## When several branches wait

- The fast checks get 20 minutes, counted from when they start. Time in the queue doesn't count.
- Only one build at a time does Android work, which means building the app or using the virtual phone. The others try
  again every minute and give their executor back in between. So on a two-executor agent, one executor stays free for
  fast checks, apart from those short tries.
- A run in a terminal that uses the virtual phone makes the Android work in Jenkins wait too.
- A new push to a branch cancels the build that is still running for that branch. Builds of `main` are never cancelled.
- A branch that changes only `docs` or the Markdown files next to the solution skips the Android build and the end-to-end
  tests. The fast checks always run, and `main` always runs everything.
- Each suite first checks the free memory and disk space, and the end-to-end suite also checks that the virtual phone has
  hardware acceleration. It waits up to 5 minutes for memory. If something is still missing, the build is red and its log
  says what. The limits are in `build/ci.ps1`. Nothing moves to another computer.
- A red build that never ran a stage says nothing about the code. Look for **Timeout has been exceeded** in its log.

## Not covered yet

- Waiting for an idle computer.
- iOS, which needs a Mac. GitHub lends one, as [ios.md](ios.md) explains.
