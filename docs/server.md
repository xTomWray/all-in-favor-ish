# Run the local server

The server keeps what friends share. So far that is private groups, friendships, shortcuts, couples and invitations to the app. It runs on your own computer only: it needs no AWS
account, and the sign-in for real people does not exist yet.

## Start it

You need the .NET SDK from [setup.md](setup.md), the **ASP.NET Core** 10 runtime, and Java 17 or later. Set `JAVA_HOME`
if `java` is not on your path. The JDK that builds the Android app works. `dotnet --list-runtimes` shows the runtimes.

```shell
dotnet run --project src/AllInFavorish.Api
```

The first start downloads [DynamoDB Local](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/DynamoDBLocal.html)
3.3.2, about 50 MB, and checks its SHA-256 hash. After that it works offline. The server listens on
`http://127.0.0.1:5080`, which other devices cannot reach.

| Who asks | Address |
| --- | --- |
| This computer, or an iPhone simulator on it | `http://127.0.0.1:5080` |
| An Android virtual phone | `http://10.0.2.2:5080` |

`build/play.cmd` starts a server of its own on port 5081, so you don't have to.

DynamoDB Local itself has no password and no setting that limits it to this computer. It uses a different free port each
time. If Windows asks whether Java may accept connections, choose **Cancel**: the server does not need it. Never put real
people's data in it.

What you create is kept in `AllInFavorish/dynamodb/data` in your local application data folder (`%LOCALAPPDATA%` on
Windows). Stop the server and delete that folder to start over. Add `--LocalDatabase:InMemory true` to forget everything
when the server stops. A script can add `--StopWithProcess` and its own process ID, so that the server never outlives it.

## Sign in as an invented person

A local server accepts the 12 demo friends from `synthetic-ci.json` (`u01` to `u12`), the 36 people of the large group from
`synthetic-large.json` (`f01` to `f36`), and `dinner`, who owns the app's one dinner. Name one in the request. There is no password.

```shell
curl -H "Authorization: Bearer test-u07" http://127.0.0.1:5080/v1/groups
```

Taylor (`u07`) belongs to Weekend Crew, and Sam (`u01`) owns it. Robin (`u10`) is in no group, so Robin gets the same
`404` for Weekend Crew as for a group that does not exist.

Being in a group together does not make two people friends. Taylor's friends are Sam (`u01`) and Jules (`u11`). Jules
also knows Robin, who opted out of friends' lists, so Taylor does not find Robin there. Sam keeps the friends list
private, so Taylor sees neither who is in it nor how many. The demo friendships are added once. One that you end stays
ended until you start over. This request does that for everybody in the same demo file, and deletes what they created.
The app sends it when you choose **Reset** under **Demo**:

```shell
curl -X POST -H "Authorization: Bearer test-u07" http://127.0.0.1:5080/development/demo/reset
```

Blake (`u06`, in Guys) and Dee (`u05`, in Girls) are a couple. Jules has asked to be shown as Taylor's partner and waits for an
answer. These are added once, too.

These identities cannot sign in anywhere else:

- The server adds them only in the `Development` environment. In every other one it answers `401` to everybody, until
  ID-01 adds the real sign-in.
- Their code is left out of Release builds. The `fast` suite checks this.

## What the service does

[openapi.v1.json](openapi.v1.json) describes every request. A running server also shows it at `/openapi/v1.json`. A test
compares the two. After a deliberate change, run the tests once with the environment variable `AIF_UPDATE_OPENAPI` set to
`1` and review the difference.

| Rule | How it is kept |
| --- | --- |
| A group never exists without its owner | One DynamoDB transaction writes the group, the membership and the receipt |
| A left membership never comes back | It is deleted, and joining again makes a new one. Invitations and shortcuts belong to the old one and stay without effect |
| An owner can't leave others without one | The server answers `409` until the owner has handed the group over. An owner who is the only member closes the group by leaving |
| A retry never makes a second group | The phone sends the same `operationId`, and the receipt returns the first result |
| Only an accepted app invitation makes a friend | One transaction marks the invitation as used, writes both sides of the friendship and, if the recipient wants it, the one membership |
| An invitation offers only what its sender may offer | The group's owner decides whether members may. The server checks it when the invitation is made and again, in the transaction, when it takes effect |
| A link that reaches the wrong person does nothing by itself | An invitation for a known account works only for that account. For somebody new, the first person to accept waits until the sender confirms them |
| A link preview uses nothing up | The code travels in the body of a `POST`. Opening an invitation changes nothing, and every unusable one gets the same `404` |
| Hidden people cannot be found | Listing, searching, choosing and blocking use the same filter. It applies opt-outs and blocks in both directions before the search |
| A private friends list tells nothing | The profile leaves out the number too, and nobody can be chosen or blocked through the list |
| A number never gives a hidden person away | The profile counts only the people whom the list would show |
| A block and a new friendship never both win | The transaction that connects two people also checks that neither blocked the other |
| Nobody is guessed into Guys or Girls | Only the person's own choice puts them there. Without one, they are in neither, and nothing tells that they didn't answer |
| Nobody is made somebody's partner | Two people are a couple only while each chose the other. One choice alone is a question that only the asked person sees |
| Ending a couple needs one person | It removes both choices. A block does the same, and later questions from the blocked person stay hidden without telling them |
| A shortcut stays private | It is stored under the stay in the group of whoever saved it, and only that person can read it |
| Only current members see a group | Every request reads the membership itself, not the list that points to it |

The table's layout is described in `src/AllInFavorish.Api/Storage/TableKeys.cs`.

## Test it

```shell
dotnet test --project tests/AllInFavorish.Api.Tests/AllInFavorish.Api.Tests.csproj
```

The tests send real requests to the server and use their own DynamoDB Local in memory. They do not touch your data.
