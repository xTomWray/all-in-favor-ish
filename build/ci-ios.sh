#!/usr/bin/env bash
# Builds the Debug app for an iPhone simulator, checks its encrypted storage and runs the flows in tests/e2e.
# Needs a Mac with the Xcode, .NET SDK and tools listed in docs/ios.md. Reports go to artifacts/ios.
set -euo pipefail

cd "$(dirname "$0")/.."
app_id=com.example.allinfavorish
workload=11.0.101.1
xcode=27.2
maestro_version=2.14.0
maestro_hash=8ec4d45b57d8fe1cabac5063fba93fe8badd1b0768a01918be2c192b28b96500
phone=${PHONE:-iPhone 17}
runtime=${RUNTIME:-iOS-27-2}
reports=$PWD/artifacts/ios
work=${WORK:-${RUNNER_TEMP:-/tmp}/aif-ios}
device=
server=

rm -rf "$reports"
mkdir -p "$reports" "$work"

step() { printf '\n== %s\n' "$1"; date '+%H:%M:%S'; }
fail() { echo "FAILED: $1" >&2; exit 1; }
cleanup() { if [ -n "$server" ]; then kill "$server" || true; fi; if [ -n "$device" ]; then xcrun simctl shutdown "$device" || true; xcrun simctl delete "$device" || true; fi; }
trap cleanup EXIT

step 'Check tools'
[ -z "${DEVELOPER_DIR:-}" ] && [ -d "/Applications/Xcode_$xcode.app" ] && export DEVELOPER_DIR="/Applications/Xcode_$xcode.app/Contents/Developer"
xcodebuild -version | tee "$reports/versions.txt"
xcodebuild -version | grep -q "^Xcode $xcode" || fail "Xcode $xcode is needed."
{ sw_vers; echo "dotnet $(dotnet --version)"; java -version 2>&1; git rev-parse HEAD; } | tee -a "$reports/versions.txt"

step 'Install the workload'
dotnet workload install maui-ios maui-android --version "$workload" > "$reports/workload.log" 2>&1 || { tail -30 "$reports/workload.log"; fail 'The workload did not install.'; }

step 'Get Maestro'
if [ ! -x "$work/maestro/bin/maestro" ]; then
    curl -fsSL -o "$work/maestro.zip" "https://github.com/mobile-dev-inc/maestro/releases/download/cli-$maestro_version/maestro.zip"
    echo "$maestro_hash  $work/maestro.zip" | shasum -a 256 -c -
    unzip -q "$work/maestro.zip" -d "$work"
fi
export MAESTRO_CLI_NO_ANALYTICS=1 MAESTRO_CLI_ANALYSIS_NOTIFICATION_DISABLED=true MAESTRO_DISABLE_UPDATE_CHECK=true
# A Mac that is still busy starting the simulator can need more than the default two minutes.
export MAESTRO_DRIVER_STARTUP_TIMEOUT=300000

step 'Build'
project=src/AllInFavorish.Mobile/AllInFavorish.Mobile.csproj
dotnet restore "$project" --locked-mode
dotnet build "$project" --no-restore -f net11.0-ios -c Debug
app=$(find src/AllInFavorish.Mobile/bin -type d -name '*.app' | head -1)
[ -n "$app" ] || fail 'The build produced no app.'
echo "$app"

step 'Start a new simulator'
device=$(xcrun simctl create aif-iphone "$phone" "com.apple.CoreSimulator.SimRuntime.$runtime")
xcrun simctl bootstatus "$device" -b | tail -1
xcrun simctl install "$device" "$app"

# The Debug app prints one line about its encrypted storage. The second start must still read what the first one wrote.
step 'Check encrypted storage'
for run in 1 2; do
    log="$reports/storage-$run.txt"
    xcrun simctl launch --console-pty --terminate-running-process "$device" "$app_id" > "$log" 2>&1 &
    launch=$!
    for _ in $(seq 60); do grep -q AifStorageCheck "$log" && break; sleep 1; done
    xcrun simctl io "$device" screenshot "$reports/start-$run.png" 2> /dev/null
    kill "$launch" || true
    wait "$launch" || true
    grep AifStorageCheck "$log" | cut -c1-300 || fail 'The app printed no storage check.'
    grep -q "AifStorageCheck: PASS .* runs=$run keyless-read-refused=True" "$log" || fail "The storage check of start $run did not pass."
done

# The simulator shares this computer's network. The server starts with the demo friends and forgets everything afterwards.
step 'Start the local server'
dotnet restore src/AllInFavorish.Api --locked-mode
dotnet build src/AllInFavorish.Api --no-restore -c Debug
(cd src/AllInFavorish.Api/bin/Debug/net10.0 && ASPNETCORE_ENVIRONMENT=Development exec dotnet AllInFavorish.Api.dll --LocalDatabase:InMemory true) \
    > "$reports/server.log" 2>&1 &
server=$!
for _ in $(seq 120); do curl -fs -o /dev/null http://127.0.0.1:5080/openapi/v1.json && break; sleep 1; done
curl -fsS -o /dev/null http://127.0.0.1:5080/openapi/v1.json || { tail -40 "$reports/server.log"; fail 'The local server did not start.'; }

step 'Run the flows'
flows=0
"$work/maestro/bin/maestro" --device "$device" test --no-ansi --format JUNIT --output "$reports/e2e.junit.xml" \
    --test-output-dir "$reports/maestro" tests/e2e || flows=$?
python3 build/check-flows.py "$reports/e2e.junit.xml" tests/e2e || fail 'The flows did not pass.'
[ "$flows" -eq 0 ] || fail "Maestro stopped with exit code $flows."
echo 'iOS suite: passed'
