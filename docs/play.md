# Play with the app

You can use the app on a virtual phone: a window on your PC that behaves like a real Android phone.

## Open it

Open the `build` folder and double-click **`play.cmd`**. On a network folder, Windows may show
"Open File - Security Warning" first. Choose **Run**.

A black window shows three steps, and then the phone opens with the app. The first time takes about five minutes, because
it builds the app and creates the phone. Later it usually takes a minute or two.

Double-click `play.cmd` again whenever the code has changed. It updates the app, and your answers stay.

If something goes wrong, the black window stays open and says what to do.

> Your PC needs the tools for Android from [setup.md](setup.md), and the emulator and system image from
> [e2e.md](e2e.md#set-up). Groups also need what [server.md](server.md#start-it) lists. Everything else works without it.

## What to try

Click where you would tap, and drag to scroll. Your keyboard types on the phone.

- **Answer the dinner.** Choose **Going**, **Maybe** or **Can't go**. The app says that it sends your answer when you're
  online, and it keeps saying that: the server doesn't take answers yet, so they stay on the phone.
- **Open the dinner.** Click its name. To go back, use the arrow at the top.
- **Close the app and open it again.** Drag up from the bottom edge, then find the app's icon. Your answer is still there.
- **Meet the 12 friends.** Choose **Demo** at the top, then **Load the 12 friends**. **Show the one dinner** returns to
  the start.
- **Meet the large group.** Choose **Demo**, then **Load the large group**. You are Alex, with 36 people, 24 friends, eight
  groups and plans from December to March. Use it to see how the app looks when a lot is going on.
- **Look at a friend.** Load the large group, open the **Friends** tab and choose somebody. Their profile shows the plans and
  groups you have together. **See list** shows their friends, unless they keep the list private, as Priya does.
- **Make a group.** Open the **Groups** tab, type a name and choose **Create group**. With the 12 friends loaded, you also
  see Weekend Crew and its members.
- **Invite somebody.** With the 12 friends loaded, open **Groups**, scroll to **Invite** on Weekend Crew, type a name and choose
  **Make invitation**. Then **Copy** the message. Choose **Demo > Use the app as somebody else** on the Agenda tab and pick
  Morgan Reed. Under **Groups > Invitations**, paste the message and accept. Switch back to Taylor and confirm under
  **Invitations**. Morgan is now in the group.
- **Decide who may invite.** As Sam Pike, open **Settings** on Weekend Crew and turn off the switch. Taylor can then only
  invite people without the group.
- **Leave, remove or hand over.** The same **Settings** page lets every member leave. As Sam Pike, it also lists the others
  with **Remove** and **Make owner**, and Sam can only leave after making somebody else the owner.
- **See a couple.** In Weekend Crew, a line connects Blake and Dee. Choose **Shortcuts > Girls** and go back: Dee now comes
  first. Under **Your partner** you can answer Jules, who asks to be shown with you.
- **Turn on airplane mode.** Drag down twice from the top of the phone and choose **Airplane mode**. Everything still works.
- **Turn on dark mode.** It is in the same place, or under **Settings > Display**.

All people, places and plans in the app are made up.

## Close it

Close the phone's window. The phone remembers where you were. The server for the groups stops with it, and keeps them for
the next time.

## Start fresh

- **Only the app:** hold its icon, choose **App info > Uninstall**, then double-click `play.cmd` again.
- **The 12 friends, or the large group:** choose **Demo > Reset the 12 friends** or **Reset the large group**. This brings back
  the plans, and also the friends, blocks and groups on the server. The other one stays as it is.
- **The groups:** close the phone, then delete the folder that [server.md](server.md#start-it) names.

## How this differs from the tests

| | `play.cmd` | The tests |
| --- | --- | --- |
| Phone | `aif-play`, in a window | `aif-api36`, hidden |
| Server | Port 5081, keeps the groups | Port 5080, forgets them |
| Your answers | Stay | Deleted before every run |
| Who decides what happens | You | The steps in `tests/e2e` |

They don't touch each other, so you can play while the tests run. Each phone needs about 3 GB of memory, so both together
can be slow.
