using System;
using System.Collections.Generic;

namespace ShareFeatureKit
{
    /// <summary>
    /// Counts what is ready to claim. Paths work like folders: "goals" adds up "goals/daily" and "goals/weekly",
    /// so a main menu button and the tab behind it both know when to show a dot.
    /// </summary>
    public sealed class RedDots
    {
        private readonly Dictionary<string, Func<int>> _sources = new Dictionary<string, Func<int>>();
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>();
        private bool _isRefreshing;
        private bool _refreshAgain;

        /// <summary>Raised when any count changed. Read the counts you show again.</summary>
        public event Action Changed;

        /// <summary>Adds a dot of your own, such as "shop/free_gift". The function returns how many things wait there.</summary>
        public void Add(string path, Func<int> count)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith("/") || path.EndsWith("/")) throw new ArgumentException($"'{path}' is not a red dot path.", nameof(path));
            if (count == null) throw new ArgumentNullException(nameof(count));
            if (_sources.ContainsKey(path)) throw new ArgumentException($"There is already a red dot at '{path}'.", nameof(path));
            _sources.Add(path, count);
            Refresh();
        }

        /// <summary>How many things wait at this path and below it. An empty path counts everything.</summary>
        public int Count(string path = "")
        {
            var total = 0;
            foreach (var pair in _counts)
                if (string.IsNullOrEmpty(path) || pair.Key == path || pair.Key.StartsWith(path + "/", StringComparison.Ordinal))
                    total += pair.Value;
            return total;
        }

        public bool IsOn(string path = "") => Count(path) > 0;

        /// <summary>Counts again. The kit calls it when something changes, and FeatureKitRunner once a second.</summary>
        public void Refresh()
        {
            // Counting can start a new day, which changes goals and asks for another refresh. Finish this one first.
            if (_isRefreshing)
            {
                _refreshAgain = true;
                return;
            }

            var changed = false;
            _isRefreshing = true;
            try
            {
                do
                {
                    _refreshAgain = false;
                    foreach (var path in new List<string>(_sources.Keys))
                    {
                        var count = Math.Max(0, _sources[path]());
                        if (_counts.TryGetValue(path, out var old) && old == count) continue;
                        _counts[path] = count;
                        changed = true;
                    }
                } while (_refreshAgain);
            }
            finally
            {
                _isRefreshing = false;
            }
            if (changed) Changed?.Invoke();
        }
    }
}
