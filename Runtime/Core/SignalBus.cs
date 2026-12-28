using System;

namespace ShareFeatureKit
{
    /// <summary>The game reports what happened ("battle_won") and features listen.</summary>
    public sealed class SignalBus
    {
        public event Action<string, long> Published;

        public void Publish(string signal, long amount = 1)
        {
            if (string.IsNullOrEmpty(signal)) throw new ArgumentException("A signal needs a name.", nameof(signal));
            if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be above zero.");
            Published?.Invoke(signal, amount);
        }
    }
}
