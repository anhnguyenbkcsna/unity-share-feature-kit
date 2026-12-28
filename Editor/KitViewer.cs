using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ShareFeatureKit.Editor
{
    /// <summary>Shows the running kit and lets you try every feature before the game has screens for them.</summary>
    internal sealed class KitViewer : EditorWindow
    {
        private Vector2 _scroll;
        private string _signal = "battle_won";
        private string _amount = "1";

        [MenuItem("Window/Share Feature Kit Viewer")]
        private static void Open() => GetWindow<KitViewer>("Feature Kit");

        // Called about ten times a second.
        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            var kit = FeatureKitRunner.Kit;
            if (!Application.isPlaying || kit == null)
            {
                GUILayout.Label("Press Play in a scene that has a FeatureKitRunner with a config.");
                return;
            }

            _scroll = GUILayout.BeginScrollView(_scroll);
            DrawSignal(kit);
            DrawWallet(kit);
            DrawLogin(kit);
            DrawGifts(kit);
            DrawGoals(kit);
            DrawInbox(kit);
            GUILayout.EndScrollView();
        }

        private void DrawSignal(FeatureKit kit)
        {
            Title("Send a signal", 0);
            GUILayout.BeginHorizontal();
            _signal = GUILayout.TextField(_signal);
            _amount = GUILayout.TextField(_amount, GUILayout.Width(60));
            var isValid = long.TryParse(_amount, out var amount) && amount > 0 && _signal.Length > 0;
            if (Button("Send", isValid)) kit.Signals.Publish(_signal, amount);
            GUILayout.EndHorizontal();
        }

        private static void DrawWallet(FeatureKit kit)
        {
            Title("Wallet", 0);
            var items = kit.Wallet.Items.ToArray();
            GUILayout.Label(items.Length == 0 ? "Empty" : string.Join("   ", items.Select(id => $"{id}: {kit.Wallet.Get(id)}")));
        }

        private static void DrawLogin(FeatureKit kit)
        {
            foreach (var calendar in kit.LoginCalendars.All)
            {
                Title(calendar.Id, kit.RedDots.Count("login/" + calendar.Id));
                for (var day = 1; day <= calendar.Days.Count; day++)
                {
                    var status = kit.LoginCalendars.DayStatus(calendar.Id, day);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"Day {day}   {Describe(calendar.Days[day - 1])}   {status}");
                    if (Button("Claim", status == LoginDayStatus.ReadyToClaim)) kit.LoginCalendars.TryClaim(calendar.Id);
                    GUILayout.EndHorizontal();
                }
            }
        }

        private static void DrawGifts(FeatureKit kit)
        {
            foreach (var gift in kit.TimedGifts.All)
            {
                Title(gift.Id, kit.RedDots.Count("gifts/" + gift.Id));
                var left = kit.TimedGifts.TimeLeft(gift.Id);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{Describe(gift.Rewards)}   " + (left > System.TimeSpan.Zero ? $"ready in {(int)left.TotalHours}h {left.Minutes}m {left.Seconds}s" : "ready"));
                if (Button("Claim", left == System.TimeSpan.Zero)) kit.TimedGifts.TryClaim(gift.Id);
                GUILayout.EndHorizontal();
            }
        }

        private static void DrawGoals(FeatureKit kit)
        {
            foreach (var group in kit.Goals.All.GroupBy(g => g.Group).ToArray())
            {
                Title(group.Key.Length == 0 ? "goals" : group.Key, kit.RedDots.Count(group.Key.Length == 0 ? "goals" : "goals/" + group.Key));
                var left = kit.Clock.TimeUntilReset(group.First().Reset);
                if (left != null) GUILayout.Label($"Resets in {(int)left.Value.TotalHours}h {left.Value.Minutes}m");
                foreach (var goal in group)
                {
                    var status = kit.Goals.Status(goal.Id);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{goal.Id}   {kit.Goals.Progress(goal.Id)}/{goal.Target}   {Describe(goal.Rewards)}   {status}");
                    if (Button("Claim", status == GoalStatus.ReadyToClaim)) kit.Goals.TryClaim(goal.Id);
                    GUILayout.EndHorizontal();
                }
            }
        }

        private static void DrawInbox(FeatureKit kit)
        {
            Title("Inbox", kit.RedDots.Count("inbox"));
            foreach (var message in kit.Inbox.Messages.ToArray())
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{message.source}   {Describe(message.rewards)}");
                if (Button("Claim", true)) kit.Inbox.TryClaim(message.id);
                GUILayout.EndHorizontal();
            }
        }

        private static void Title(string text, int redDots)
        {
            GUILayout.Space(10);
            GUILayout.Label(redDots > 0 ? $"{text}  ({redDots} to claim)" : text, GUI.skin.box);
        }

        private static bool Button(string text, bool enabled)
        {
            var before = GUI.enabled;
            GUI.enabled = before && enabled;
            var pressed = GUILayout.Button(text, GUILayout.Width(70));
            GUI.enabled = before;
            return pressed;
        }

        private static string Describe(System.Collections.Generic.IEnumerable<Reward> rewards) =>
            string.Join(", ", rewards.Select(r => $"{r.amount} {r.itemId}"));
    }
}
