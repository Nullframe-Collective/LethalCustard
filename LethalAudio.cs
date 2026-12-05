using Il2Cpp;
using Il2CppFishNet.Object;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal sealed class LethalAudio
{
    private static readonly string[] Screams =
        { "crawler_scream", "Dipsy_Scream", "Po_Phase_1_Scream", "alien scream", "Claw_Tubbie_Scream" };

    private static readonly string[] Growls = { "claw_tubbie_idle", "SkinTubbyCry" };

    private static readonly string[] Distant =
        { "Mountain_Scream", "tinkiwinki_scream", "Claw_Tubbie_Scream", "SkinTubbyCry", "crawler_scream" };

    private static readonly string[] Steps = { "fs_stones_1", "fs_stones_2", "fs_stones_3", "fs_stones_4", "fs_stones_5", "fs_stones_7" };

    private sealed class Voice
    {
        internal Bot Bot;
        internal AudioSource Source;
        internal byte State = 255;
        internal CreatureKind Kind;
        internal float NextGrowl;
        internal float NextStep;
        internal Vector3 LastPosition;
    }

    private readonly Dictionary<string, List<AudioClip>> _clips = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Voice> _voices = new();
    private readonly System.Random _random = new();
    private GameObject _holder;
    private float _nextScan;
    private float _nextDistant;
    private bool _loaded;
    private float _nextLoad;

    internal void Update(LethalView view)
    {
        ExpeditionSnapshot state = view.State;
        bool running = state != null && (ExpeditionPhase)state.Phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving;
        if (!running)
        {
            return;
        }

        Prepare();
        if (Time.time >= _nextScan)
        {
            _nextScan = Time.time + 0.5f;
            Scan(state);
        }

        PlayerNetworkController me = GameAccess.LocalAvatar();
        Vector3 listener = view.ViewCamera() ? view.ViewCamera().transform.position : me ? me.transform.position : Vector3.zero;
        foreach (Voice voice in _voices.Values)
        {
            if (!voice.Bot || !voice.Source)
            {
                continue;
            }

            Vector3 position = voice.Bot.transform.position;
            Steps3D(voice, position);
            if (Time.time >= voice.NextGrowl && voice.State != (byte)MonsterState.Chase)
            {
                voice.NextGrowl = Time.time + 7f + (float)_random.NextDouble() * 12f;
                Play(voice.Source, LethalSynth.Get(voice.Kind + "_idle") ?? Pick(Growls), voice.State == (byte)MonsterState.Investigate ? 0.9f : 0.55f,
                    0.9f + (float)_random.NextDouble() * 0.2f);
            }
        }

        if (Time.time >= _nextDistant)
        {
            _nextDistant = Time.time + 40f + (float)_random.NextDouble() * 60f;
            DistantCry(listener);
        }
    }

    internal void Clear()
    {
        foreach (Voice voice in _voices.Values)
        {
            if (voice.Source)
            {
                Object.Destroy(voice.Source);
            }
        }

        _voices.Clear();
        if (_holder)
        {
            Object.Destroy(_holder);
        }

        _holder = null;
    }

    private void Scan(ExpeditionSnapshot state)
    {
        var states = state.Monsters.ToDictionary(info => info.Id, info => info.State);
        var kinds = state.Monsters.ToDictionary(info => info.Id, info => (CreatureKind)info.Type);
        var seen = new HashSet<int>();
        foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<Bot>()))
        {
            Bot bot = found.TryCast<Bot>();
            NetworkObject network = bot ? bot.GetComponent<NetworkObject>() : null;
            if (!network || bot.MKIONEGFBAH <= 0f)
            {
                continue;
            }

            int id = network.ObjectId;
            seen.Add(id);
            if (!_voices.TryGetValue(id, out Voice voice) || !voice.Source)
            {
                voice = new Voice
                {
                    Bot = bot,
                    Source = Spatial(bot.gameObject, 40f),
                    NextGrowl = Time.time + (float)_random.NextDouble() * 10f,
                    LastPosition = bot.transform.position
                };
                _voices[id] = voice;
            }

            voice.Kind = kinds.TryGetValue(id, out CreatureKind kind) ? kind : CreatureKind.Hound;
            byte now = states.TryGetValue(id, out byte known) ? known : (byte)MonsterState.Wander;
            if (now != voice.State)
            {
                if (now == (byte)MonsterState.Chase && voice.State != 255)
                {
                    Play(voice.Source, LethalSynth.Get(voice.Kind + "_chase") ?? Pick(Screams), 1f);
                }
                else if (now == (byte)MonsterState.Investigate && voice.State != 255)
                {
                    Play(voice.Source, LethalSynth.Get(voice.Kind + "_alert") ?? Pick(Growls), 0.85f);
                }

                voice.State = now;
            }
        }

        foreach (int id in _voices.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _voices.Remove(id);
        }
    }

    private void Steps3D(Voice voice, Vector3 position)
    {
        float moved = new Vector2(position.x - voice.LastPosition.x, position.z - voice.LastPosition.z).magnitude;
        voice.LastPosition = position;
        if (moved < 0.002f || Time.time < voice.NextStep)
        {
            return;
        }

        bool fast = voice.State == (byte)MonsterState.Chase;
        voice.NextStep = Time.time + (fast ? 0.27f : 0.5f);
        Play(voice.Source, Pick(Steps), fast ? 0.9f : 0.55f, 0.75f + (float)_random.NextDouble() * 0.15f);
    }

    private void DistantCry(Vector3 listener)
    {
        AudioClip clip = Pick(Distant);
        if (!clip)
        {
            return;
        }

        float angle = (float)_random.NextDouble() * Mathf.PI * 2f;
        float distance = 28f + (float)_random.NextDouble() * 18f;
        Vector3 point = listener + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
        var holder = new GameObject("LethalDistantCry");
        holder.transform.position = point;
        AudioSource source = Spatial(holder, 70f);
        source.pitch = 0.8f + (float)_random.NextDouble() * 0.2f;
        source.PlayOneShot(clip, 0.7f);
        Object.Destroy(holder, clip.length + 0.5f);
    }

    private void Prepare()
    {
        if (!_holder)
        {
            _holder = new GameObject("LethalAudio");
            Object.DontDestroyOnLoad(_holder);
            _nextDistant = Time.time + 25f;
        }

        if (!_loaded && Time.time >= _nextLoad)
        {
            _nextLoad = Time.time + 5f;
            Load();
        }
    }

    private void Load()
    {
        _clips.Clear();
        foreach (Object found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<AudioClip>()))
        {
            AudioClip clip = found.TryCast<AudioClip>();
            if (!clip)
            {
                continue;
            }

            if (!_clips.TryGetValue(clip.name, out List<AudioClip> list))
            {
                list = new List<AudioClip>();
                _clips[clip.name] = list;
            }

            list.Add(clip);
        }

        _loaded = Screams.Any(_clips.ContainsKey) && Steps.Any(_clips.ContainsKey);
    }

    private AudioClip Pick(IReadOnlyList<string> names)
    {
        List<AudioClip> pool = names.Where(_clips.ContainsKey).SelectMany(name => _clips[name]).Where(clip => clip).ToList();
        return pool.Count == 0 ? null : pool[_random.Next(pool.Count)];
    }

    private static void Play(AudioSource source, AudioClip clip, float volume, float pitch = 1f)
    {
        if (!source || !clip)
        {
            return;
        }

        source.pitch = pitch;
        source.PlayOneShot(clip, volume);
    }

    private static AudioSource Spatial(GameObject owner, float range)
    {
        AudioSource source = owner.AddComponent<AudioSource>();
        LethalMixer.Route(source);
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2f;
        source.maxDistance = range;
        source.dopplerLevel = 0f;
        source.playOnAwake = false;
        return source;
    }

    private static AudioSource Flat(GameObject owner, bool loop)
    {
        AudioSource source = owner.AddComponent<AudioSource>();
        LethalMixer.Route(source);
        source.spatialBlend = 0f;
        source.loop = loop;
        source.volume = 0f;
        source.playOnAwake = false;
        return source;
    }

    private static void Fade(AudioSource source, float target, float speed)
    {
        if (source)
        {
            source.volume = Mathf.MoveTowards(source.volume, target, Time.deltaTime * speed);
        }
    }
}
