using System;
using System.Collections.Generic;
using System.Linq;

namespace ShareFeatureKit
{
    /// <summary>Coins, gems and countable items in one place.</summary>
    public sealed class Wallet
    {
        private readonly KitState _state;
        private readonly Action _save;

        internal Wallet(KitState state, Action save)
        {
            _state = state;
            _save = save;
        }

        /// <summary>Item id and its new balance.</summary>
        public event Action<string, long> Changed;

        /// <summary>Ids of all items the player has had, including those at zero.</summary>
        public IEnumerable<string> Items => _state.balances.Select(b => b.itemId);

        public long Get(string itemId)
        {
            var index = IndexOf(itemId);
            return index < 0 ? 0 : _state.balances[index].amount;
        }

        public void Add(string itemId, long amount)
        {
            Validate(itemId, amount);
            Change(itemId, amount);
            _save();
            Changed?.Invoke(itemId, Get(itemId));
        }

        /// <summary>Takes the amount only if the player has enough. Returns false otherwise.</summary>
        public bool TrySpend(string itemId, long amount)
        {
            Validate(itemId, amount);
            if (Get(itemId) < amount) return false;
            Change(itemId, -amount);
            _save();
            Changed?.Invoke(itemId, Get(itemId));
            return true;
        }

        internal void AddWithoutSaving(IReadOnlyList<Reward> rewards)
        {
            foreach (var reward in rewards) Change(reward.itemId, reward.amount);
        }

        internal void Announce(IReadOnlyList<Reward> rewards)
        {
            foreach (var itemId in rewards.Select(r => r.itemId).Distinct().ToArray())
                Changed?.Invoke(itemId, Get(itemId));
        }

        internal static void Validate(string itemId, long amount)
        {
            if (string.IsNullOrEmpty(itemId)) throw new ArgumentException("An item needs an id.", nameof(itemId));
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be above zero.");
        }

        private void Change(string itemId, long delta)
        {
            var index = IndexOf(itemId);
            var old = index < 0 ? 0 : _state.balances[index].amount;
            // Stop at the largest number instead of wrapping round to a negative balance.
            var next = delta > 0 && old > long.MaxValue - delta ? long.MaxValue : old + delta;
            if (index < 0) _state.balances.Add(new Reward(itemId, next));
            else _state.balances[index] = new Reward(itemId, next);
        }

        private int IndexOf(string itemId) => _state.balances.FindIndex(b => b.itemId == itemId);
    }

    /// <summary>Holds rewards until the player claims them.</summary>
    public sealed class RewardInbox
    {
        private readonly KitState _state;
        private readonly Wallet _wallet;
        private readonly Action _save;

        internal RewardInbox(KitState state, Wallet wallet, Action save)
        {
            _state = state;
            _wallet = wallet;
            _save = save;
        }

        public event Action Changed;

        public IReadOnlyList<InboxMessage> Messages => _state.inbox;

        /// <param name="source">Where the reward came from, such as a quest id, so the game can show a title.</param>
        public long Send(string source, params Reward[] rewards)
        {
            if (rewards == null || rewards.Length == 0) throw new ArgumentException("Send at least one reward.", nameof(rewards));
            foreach (var reward in rewards) Wallet.Validate(reward.itemId, reward.amount);
            var id = SendWithoutSaving(source, rewards);
            _save();
            Announce();
            return id;
        }

        /// <summary>Pays the message into the wallet and removes it. Returns false if it was already claimed.</summary>
        public bool TryClaim(long messageId)
        {
            var index = _state.inbox.FindIndex(m => m.id == messageId);
            if (index < 0) return false;
            var rewards = _state.inbox[index].rewards;
            _state.inbox.RemoveAt(index);
            _wallet.AddWithoutSaving(rewards);
            _save();
            _wallet.Announce(rewards);
            Announce();
            return true;
        }

        internal long SendWithoutSaving(string source, IEnumerable<Reward> rewards)
        {
            var id = _state.nextInboxId++;
            _state.inbox.Add(new InboxMessage { id = id, source = source, rewards = new List<Reward>(rewards) });
            return id;
        }

        internal void Announce() => Changed?.Invoke();
    }
}
