using System.IO;
using UnityEngine;

namespace ShareFeatureKit
{
    /// <summary>Put this on one object in the first scene. Then use FeatureKitRunner.Kit from anywhere.</summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class FeatureKitRunner : MonoBehaviour
    {
        private static FeatureKitRunner _active;

        [SerializeField] private FeatureKitConfig config;
        [SerializeField] private string saveFileName = "feature-kit.json";

        private float _nextRefresh;

        public static FeatureKit Kit { get; private set; }

        // Needed when "Enter Play Mode" keeps statics from the last run.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStatics()
        {
            _active = null;
            Kit = null;
        }

        private void Awake()
        {
            if (_active != null)
            {
                Destroy(this);
                return;
            }
            if (config == null)
            {
                Debug.LogError("FeatureKitRunner needs a config. Create one with Assets > Create > Share Feature Kit > Config.", this);
                enabled = false;
                return;
            }

            Kit = config.CreateKit(new FileStorage(Path.Combine(Application.persistentDataPath, saveFileName)));
            _active = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            if (Kit.LoadResult == LoadResult.RestoredFromBackup || Kit.LoadResult == LoadResult.Unreadable)
                Debug.LogWarning($"Feature kit save: {Kit.LoadResult}.", this);
        }

        private void Update()
        {
            if (_active != this || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 1f;
            Kit.Goals.Refresh();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveIfActive();
        }

        private void OnApplicationQuit() => SaveIfActive();

        private void SaveIfActive()
        {
            if (_active == this) Kit.Save();
        }
    }
}
