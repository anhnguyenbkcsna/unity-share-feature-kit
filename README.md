# Share Feature Kit

Reusable game features for Unity, from idle games to tactics games. Made for Unity 6000.6. Version 0.1.0 holds the shared parts that every feature runs on:

| Part | What it does |
|---|---|
| `Signals` | The game reports what happened, such as `battle_won` |
| `Goals` | Counts signals towards a target, resets daily or weekly, pays each reward once |
| `Wallet` | Coins, gems and countable items |
| `Inbox` | Holds rewards until the player claims them |
| `FileStorage` | Saves on the device and keeps the previous save as a backup |

A daily quest, a weekly quest and an achievement are the same goal with a different **Reset**: Daily, Weekly or Never.

## Set up

1. In Unity, open **Window > Package Manager**, choose **+ > Install package from git URL** and enter
   `https://github.com/anhnguyenbkcsna/unity-share-feature-kit.git`. To try a branch, add `#branch-name` to the end.
2. Choose **Assets > Create > Share Feature Kit > Config** and add your goals.
3. In your first scene, add `FeatureKitRunner` to an empty object and give it the config.

## Use

```csharp
using ShareFeatureKit;

var kit = FeatureKitRunner.Kit;

kit.Signals.Publish("battle_won");          // moves every goal that listens to battle_won

if (kit.Goals.Status("daily_win_3") == GoalStatus.ReadyToClaim)
    kit.Goals.TryClaim("daily_win_3");      // pays the wallet, once

long coins = kit.Wallet.Get("coin");
bool bought = kit.Wallet.TrySpend("coin", 100);

foreach (var message in kit.Inbox.Messages) { /* show it; claim with kit.Inbox.TryClaim(message.id) */ }

var left = kit.Clock.TimeUntilReset(ResetPeriod.Daily); // for a countdown
```

`Goals.Changed`, `Wallet.Changed` and `Inbox.Changed` tell your screens when to redraw.

## Good to know

- Resets happen at one UTC hour for all players, set in the config. For midnight in Vietnam, use hour 17, and week start Sunday for a week that begins on Monday there (17:00 Sunday UTC is 00:00 Monday in Vietnam).
- A finished reward that nobody claimed before the reset goes to the inbox.
- Moving the phone's clock back gives nothing. Moving it forward does start a new day early: stopping that needs a server.
- Don't change a goal's `id` after release, because saves use it to find the player's progress.
- To save somewhere else, write a class that implements `IKitStorage`.

## Tests

Without Unity, run `dotnet test "DevTests~"` with the .NET 8 SDK.
Inside Unity, add `"testables": ["com.anhnguyenbkcsna.share-feature-kit"]` to your project's `Packages/manifest.json`, then use the Test Runner window.
