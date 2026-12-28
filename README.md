# Share Feature Kit

Reusable game features for Unity, from idle games to tactics games. Made for Unity 6000.6.

| Feature | Where | What it does |
|---|---|---|
| 7-day login | `LoginCalendars` | One reward a day. Any number of days works, so it also makes a monthly calendar |
| Timed free gift | `TimedGifts` | A gift that comes back some hours after each claim |
| Daily and weekly quests, achievements | `Goals` | Count what the player does, reset on time and pay each reward once |
| Quest chests | `Goals` | Claimed quests give points, and points open chests |
| Wallet | `Wallet` | Coins, gems and countable items |
| Reward inbox | `Inbox` | Holds rewards until the player claims them |
| Red dots | `RedDots` | Counts what is ready to claim, for each button and tab |

Everything saves on the device. Leaderboards and the hour boss need a server, which is in [`Server~`](Server~/README.md).

## Work on the kit while you use it

Clone this repository next to your game, and in the game's `Packages/manifest.json` add:

```json
"com.anhnguyenbkcsna.share-feature-kit": "file:../../unity-share-feature-kit"
```

The path starts from the game's `Packages` folder. Unity then reads the kit straight from the clone, so a `git pull` there or an edit to a file is enough: Unity picks it up when you switch back to it.

## Set up

1. In Unity, open **Window > Package Manager**, choose **+ > Install package from git URL** and enter
   `https://github.com/anhnguyenbkcsna/unity-share-feature-kit.git`. To try a branch, add `#branch-name` to the end.
2. Choose **Assets > Create > Share Feature Kit > Example Config**. It comes with a login calendar, a free gift, quests, chests and achievements to change.
3. In your first scene, add `FeatureKitRunner` to an empty object and give it the config.
4. Open **Window > Share Feature Kit Viewer** and press Play. You can send signals and claim rewards there before your game has any screens.

## Use

```csharp
using ShareFeatureKit;

var kit = FeatureKitRunner.Kit;

kit.Signals.Publish("battle_won");             // moves every goal that listens to battle_won
kit.Goals.TryClaim("daily_win_3");             // true if it paid, and it pays once

int day = kit.LoginCalendars.TryClaim("login_7_days"); // the day it paid, or 0
kit.TimedGifts.TryClaim("free_gift");           // TimeLeft("free_gift") is for the countdown

long coins = kit.Wallet.Get("coin");
bool bought = kit.Wallet.TrySpend("coin", 100);

foreach (var message in kit.Inbox.Messages) { /* show it; claim with kit.Inbox.TryClaim(message.id) */ }

bool showDot = kit.RedDots.IsOn("goals/daily"); // or "goals", "login", "gifts", "inbox", or "" for everything
kit.RedDots.Add("shop/free_gift", () => 1);     // a dot of your own

var left = kit.Clock.TimeUntilReset(ResetPeriod.Daily); // for a countdown
```

Each part has a `Changed` event that tells your screens when to redraw.

**A quest chest** is a goal that listens to points. Give each daily quest a points signal such as `daily_points`, then add goals with that signal and targets of 20, 40 and 60.

## Good to know

- Resets happen at one UTC hour for all players, set in the config. For midnight in Vietnam, use hour 17, and week start Sunday for a week that begins on Monday there (17:00 Sunday UTC is 00:00 Monday in Vietnam).
- A finished reward that nobody claimed before the reset goes to the inbox.
- Moving the phone's clock back gives nothing. Moving it forward does start a new day early: stopping that needs a server.
- A player who misses a login day carries on where they were. Turn on **Restarts When Missed** to send them back to day 1.
- Don't change the `id` of a goal, a login calendar or a gift after release, because saves use it to find the player's progress.
- To save somewhere else, write a class that implements `IKitStorage`.

## Tests

Without Unity, run `dotnet test "DevTests~"` with the .NET 8 SDK.
Inside Unity, add `"testables": ["com.anhnguyenbkcsna.share-feature-kit"]` to your project's `Packages/manifest.json`, then use the Test Runner window.
