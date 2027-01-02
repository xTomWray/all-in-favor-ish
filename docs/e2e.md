# Test the app on a virtual phone

The flows in `tests/e2e` start the real Debug app on an Android emulator and check what a person sees. They use
[Maestro](https://docs.maestro.dev), run entirely on your computer and need no Maestro account.

| Flow | What it proves |
| --- | --- |
| `calendar` | The arrows change the month, an empty month says so, and a double tap or the answer button opens the day's answers |
| `demo-profile` | The 12 demo friends load, load again without losing an answer, and reset. The large group loads and resets, also on the server. The dinner stays separate |
| `friends` | Friends are not the group's members. A friend's profile shows the shared group and event, and opens their list only when asked, unless it is private. That list and its search leave out the viewer, somebody who opted out and somebody blocked |
| `groups` | A member sees a group's name, their role and its members, creates a second group, switches between the two, and finds both after an offline restart |
| `invitations` | A member offers a group and sees what accepting does. The recipient finds a cleared Join still cleared, accepts, and joins only after the sender confirms who it is |
| `membership` | A member leaves and no longer sees the group. Its owner can't leave before making somebody else the owner, and then can |
| `open-event` | The dinner opens from the agenda, its address can be copied, and back returns to the agenda |
| `own-plan` | A new plan needs a name, survives a restart, can be changed, and is deleted only after a confirmation |
| `partner` | Two partners stand together, in an order that follows the viewer's own list. A question alone pairs nobody and can be taken back. Accepting makes a couple, and ending it asks first |
| `shortcuts` | Only the person's own choice puts them into Guys or Girls. A shortcut starts from Guys, gets one more person, is renamed, survives a restart, and is deleted after a confirmation |
| `offline-rsvp` | Offline, a Going answer shows as pending in both views, is not counted on the event page, and survives a restart without duplicating the event |

> The same flows run on an iPhone simulator. See [ios.md](ios.md).

## Set up

1. Install a JDK, version 17 or later, and set `JAVA_HOME`. The flows were checked with JDK 21.
2. Download `maestro.zip` for **Maestro 2.14.0** from its
   [release page](https://github.com/mobile-dev-inc/maestro/releases/tag/cli-2.14.0). Compare its SHA-256, for example
   with `Get-FileHash maestro.zip`:

   ```text
   8ec4d45b57d8fe1cabac5063fba93fe8badd1b0768a01918be2c192b28b96500
   ```

3. Unpack it to a local folder, and set `MAESTRO_HOME` to the `maestro` folder inside, which contains `bin`.
4. Install the Android emulator, platform-tools and the system image `system-images;android-36;google_apis;x86_64`, and
   set `ANDROID_SDK_ROOT`. Create a virtual phone named `aif-api36` with that image. If virtual phones are not in the
   default place, also set `ANDROID_AVD_HOME`.
   If the emulator is in another SDK folder than the build tools, point `ANDROID_SDK_ROOT` to the emulator's folder and
   `AndroidSdkDirectory` to the one that builds the app. Otherwise the build stops with `XA5205`.

The suite turns Maestro's analytics and update check off. It stops when it finds another Maestro version, so an upgrade
is always a deliberate change to `build/ci.ps1` and this page.

## Run

```powershell
./build/ci.ps1 -Suite e2e
```

This builds the app and the [local server](server.md) first. The server uses port 5080, keeps nothing afterwards, and must
not be running already. To test a package that you already have, add
`-Package artifacts/android/com.example.allinfavorish-Signed.apk`. Reports go to `artifacts/e2e`: `e2e.junit.xml` for
Jenkins, and `maestro` with logs, plus a screenshot and the screen's elements when a flow fails, and `server.log`.

The suite fails when a flow fails, when the report is missing or empty, and when the report does not contain exactly the
flows listed in `build/ci.ps1`. Add a new flow to that list.

### The virtual phone

- The suite uses the phone on port 5580. It starts `aif-api36` when needed and stops it afterwards. It leaves a phone
  that was already running on.
- Only one run uses the phone at a time. Others wait, for 30 minutes unless you set `-LockMinutes`. Windows releases the
  reservation when a run crashes. It is a file in the shared `ProgramData` folder, so it also holds between Windows
  accounts.
- Every run removes the app and its data first, and turns airplane mode off at the start and at the end.
- The suite turns the phone's Wi-Fi off and uses mobile data. All virtual phones share one helper process for Wi-Fi,
  `netsimd`, and the app lost some of its requests while they went through it. The setting stays on that phone.
- The suite creates the emulator's settings folder, `.android` in the account's home folder or `ANDROID_EMULATOR_HOME`,
  when it is missing. Without it the emulator never starts the phone, and a new build account doesn't have it.
- The suite hides Android's own crash and "isn't responding" messages on the phone, because one of them can cover the app
  while a new phone is still busy. The setting stays on that phone.
- When the phone doesn't start, the console shows the last lines of both `emulator-*.log` files.
- After a crash, a phone that the suite had started can stay on. The next run uses it.
- Maestro gets a new home folder for each run, inside the build folder. With a shared one, a run that starts within 21
  seconds of a crash tries to join the dead session and fails.
- Maestro's temp folder is inside that home folder, and the suite removes both after each run. Each time a flow clears the
  app, Maestro 2.14.0 leaves a full copy of it, about 136 MB, in its temp folder. If you run `maestro` yourself, delete the
  `tmp*.apk` files it leaves in your own temp folder.

## How MAUI identifiers appear

On Android, an `AutomationId` becomes the view's resource id, with the application id in front:

| In the app | In the screen's elements |
| --- | --- |
| `AutomationId="event-title"` | `com.example.allinfavorish:id/event-title` |
| Agenda card, `agenda-<event id>-open` | `com.example.allinfavorish:id/agenda-<event id>-open` |
| Calendar day, `day-2027-01-23` | `com.example.allinfavorish:id/day-2027-01-23` |
| Shared control, `event-<event id>-rsvp-status` | `com.example.allinfavorish:id/event-<event id>-rsvp-status` |

`<event id>` is the event's identifier without dashes. In a flow, write the part after `id/`. Maestro reads `id` and
`text` as regular expressions that must match the whole value.

Android has no field for this identifier, so MAUI keeps it in the view's spoken description and hides it there while it
maps the semantics. When code sets an `AutomationId` on a view that is already on screen, it must map them again with
`Handler?.UpdateValue(nameof(IView.Semantics))`, as `RsvpControl` does. Otherwise a screen reader speaks the identifier,
and a flow can't find the element by `id`.

A label's text is its `text`. A `SemanticProperties.Description` is a separate value, `accessibilityText`.

On iOS, an `AutomationId` is the whole resource id, without the application id. A `SemanticProperties.Description` hides
the label's text, so a flow that both platforms run accepts either, such as `(Venue. )?The Imaginary Bistro`.

To see the current screen's elements, run `maestro --device emulator-5580 hierarchy`.

## Write a flow

- Select by `id`, and assert the visible text with it. Don't use coordinates or fixed waits: Maestro already waits for an
  element to appear.
- Start with `launchApp` and `clearState: true`, so that a flow does not depend on another one.
- After every `launchApp`, run `shared/wait-for-agenda.yaml`, because a busy computer can start the app slowly.
- Go back with `shared/back.yaml`, or `shared/back-to-groups.yaml` on the Groups tab, because iOS has no back button. Become
  another of the 12 friends with `shared/use-as.yaml`. Go offline with `shared/offline.yaml`, and then also use
  `shared/online.yaml` in `onFlowComplete`.
- Break the expectation once and watch the flow fail before you trust it.
