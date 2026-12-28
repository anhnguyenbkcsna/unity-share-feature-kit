using UnityEngine;

namespace ShareFeatureKit
{
    public sealed class JsonUtilitySerializer : IKitSerializer
    {
        public string Serialize(KitState state) => JsonUtility.ToJson(state);

        public KitState Deserialize(string data) => JsonUtility.FromJson<KitState>(data);
    }
}
