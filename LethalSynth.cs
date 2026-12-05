using UnityEngine;

namespace LethalCustard;

internal static class LethalSynth
{
    private static readonly Dictionary<string, AudioClip> Clips = new(StringComparer.Ordinal);
    private static float _nextLoad;
    private static bool _loaded;
    private static UnityEngine.Il2CppAssetBundle _bundle;

    internal static AudioClip Get(string name)
    {
        if (!_loaded && Time.time >= _nextLoad)
        {
            _nextLoad = Time.time + 5f;
            Load();
        }

        return Clips.TryGetValue(name, out AudioClip clip) && clip ? clip : null;
    }

    private static void Load()
    {
        try
        {
            using System.IO.Stream stream = typeof(LethalSynth).Assembly.GetManifestResourceStream("LethalCustard.Sounds.bundle");
            if (stream == null)
            {
                _loaded = true;
                return;
            }

            using var memory = new System.IO.MemoryStream();
            stream.CopyTo(memory);
            _bundle ??= UnityEngine.Il2CppAssetBundleManager.LoadFromMemory(memory.ToArray());
            GameObject prefab = _bundle?.Load<GameObject>("LethalSounds");
            if (!prefab)
            {
                return;
            }

            prefab.hideFlags |= HideFlags.DontUnloadUnusedAsset;

            foreach (AudioSource source in prefab.GetComponentsInChildren<AudioSource>(true))
            {
                if (source.clip)
                {
                    source.clip.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                    source.clip.LoadAudioData();
                    Clips[source.gameObject.name] = source.clip;
                }
            }

            _loaded = Clips.Count > 0;
        }
        catch (Exception exception)
        {
            MelonLoader.MelonLogger.Warning("Lethal Custard: sounds failed to load: " + exception.Message);
        }
    }
}
