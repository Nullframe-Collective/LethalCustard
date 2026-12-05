using Il2Cpp;
using Il2CppFishNet.Object;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal enum CreatureKind : byte
{
    Hound,
    Lurker,
    Watcher,
    Magpie,
    Rammer,
    Leech,
    Rattler,
    Sentinel
}

[Flags]
internal enum CreatureFlags : byte
{
    None = 0,
    Frozen = 1,
    Ceiling = 2,
    Latched = 4,
    Winding = 8,
    Hunting = 16,
    Scanning = 32,
    Charging = 64
}

internal sealed record CreatureSpec(
    CreatureKind Kind,
    string Name,
    string Prefab,
    int Weight,
    int Cap,
    Vector3 Scale,
    Color Tint,
    Color? Eyes,
    float Health,
    Color? Glow = null);

internal static class Creatures
{
    internal static readonly CreatureSpec[] Specs =
    {
        new(CreatureKind.Hound, "Hound", "SUR/NewBorn_Runner_Bot", 30, 99, Vector3.one, new Color(0.8f, 0.76f, 0.72f), null, 100f),
        new(CreatureKind.Lurker, "Lurker", "SUR/NewBorn_Tall_Bot", 8, 3, new Vector3(1.05f, 1.15f, 1.05f), new Color(0.12f, 0.1f, 0.14f), null, 220f),
        new(CreatureKind.Watcher, "Watcher", "SUR/Security_Bot", 10, 5, Vector3.one * 1.08f, new Color(1f, 0.45f, 0.18f), new Color(2.6f, 1.8f, 0.4f), 900f, new Color(0.35f, 0.12f, 0.02f)),
        new(CreatureKind.Magpie, "Magpie", "SUR/NewBorn_Bot", 14, 7, new Vector3(0.62f, 0.58f, 0.62f), new Color(1f, 0.85f, 0.2f), new Color(2.4f, 2f, 0.3f), 60f, new Color(0.3f, 0.24f, 0.02f)),
        new(CreatureKind.Rammer, "Rammer", "SUR/Crawler_Droid_Bot", 12, 7, new Vector3(1.4f, 1.3f, 1.5f), new Color(0.85f, 0.18f, 0.12f), null, 260f, new Color(0.3f, 0.03f, 0.02f)),
        new(CreatureKind.Leech, "Leech", "SUR/Crawler_Droid_Bot", 12, 7, new Vector3(0.48f, 0.42f, 0.48f), new Color(1f, 0.97f, 0.88f), new Color(0.4f, 2.4f, 0.5f), 45f, new Color(0.08f, 0.3f, 0.1f)),
        new(CreatureKind.Rattler, "Rattler", "SUR/NewBorn_Beserker_Bot", 5, 2, Vector3.one * 0.82f, new Color(0.85f, 0.55f, 1f), new Color(2.6f, 0.4f, 2.2f), 1200f, new Color(0.22f, 0.06f, 0.28f)),
        new(CreatureKind.Sentinel, "Sentinel", "SUR/Soldier_Ranged_Bot", 9, 5, new Vector3(1.08f, 1.14f, 1.08f), new Color(0.4f, 0.55f, 1f), new Color(3f, 0.25f, 0.12f), 240f, new Color(0.04f, 0.1f, 0.3f))
    };

    internal static CreatureSpec Spec(CreatureKind kind) => Specs.FirstOrDefault(spec => spec.Kind == kind) ?? Specs[0];

    private static int Weight(CreatureSpec spec, DayStage stage)
    {
        bool calm = spec.Kind is CreatureKind.Magpie or CreatureKind.Leech or CreatureKind.Watcher;
        return stage switch
        {
            DayStage.Morning => calm ? spec.Weight * 2 : spec.Kind is CreatureKind.Hound or CreatureKind.Sentinel ? spec.Weight / 2 : 0,
            DayStage.Afternoon => spec.Weight,
            DayStage.Evening => calm ? spec.Weight / 2 : spec.Weight * 2,
            _ => calm ? spec.Weight / 3 : spec.Weight * 3
        };
    }

    internal static CreatureKind Roll(System.Random random, IReadOnlyCollection<CreatureKind> existing, DayStage stage = DayStage.Afternoon)
    {
        List<(CreatureSpec Spec, int Weight)> open = Specs.Where(spec => existing.Count(kind => kind == spec.Kind) < spec.Cap)
            .Select(spec => (spec, Weight(spec, stage))).Where(pair => pair.Item2 > 0).ToList();
        int roll = random.Next(Math.Max(1, open.Sum(pair => pair.Weight)));
        foreach ((CreatureSpec spec, int weight) in open)
        {
            if (roll < weight)
            {
                return spec.Kind;
            }

            roll -= weight;
        }

        return CreatureKind.Hound;
    }
}

internal sealed class CreatureLooks
{
    private sealed class Look
    {
        internal Bot Bot;
        internal Transform Model;
        internal Animator Animator;
        internal Quaternion Rotation;
        internal Vector3 Offset;
        internal CreatureKind Kind;
        internal bool Flipped;
    }

    private readonly Dictionary<int, Look> _looks = new();
    private readonly HashSet<CreatureKind> _warned = new();
    private readonly Dictionary<int, Transform> _bodies = new();
    private float _nextScan;
    private Shader _shader;

    internal IReadOnlyDictionary<int, Transform> Bodies => _bodies;

    internal void Update(ExpeditionSnapshot state)
    {
        if (state?.Monsters == null)
        {
            return;
        }

        if (Time.time >= _nextScan)
        {
            _nextScan = Time.time + 0.5f;
            Scan(state);
        }

        foreach (MonsterInfo info in state.Monsters)
        {
            if (!_looks.TryGetValue(info.Id, out Look look) || !look.Bot)
            {
                continue;
            }

            var flags = (CreatureFlags)info.Flags;
            bool frozen = (flags & CreatureFlags.Frozen) != 0 || (flags & CreatureFlags.Winding) != 0 && look.Kind != CreatureKind.Rattler;
            if (look.Animator)
            {
                float speed = frozen ? 0f : (flags & CreatureFlags.Ceiling) != 0 ? 0.15f : 1f;
                if (!Mathf.Approximately(look.Animator.speed, speed))
                {
                    look.Animator.speed = speed;
                }
            }

            bool flip = (flags & CreatureFlags.Ceiling) != 0;
            if (look.Model && flip != look.Flipped)
            {
                look.Flipped = flip;
                look.Model.localRotation = flip ? look.Rotation * Quaternion.Euler(0f, 0f, 180f) : look.Rotation;
                look.Model.localPosition = look.Offset;
            }
        }
    }

    internal void Clear()
    {
        _looks.Clear();
        _bodies.Clear();
    }

    private void Scan(ExpeditionSnapshot state)
    {
        var kinds = state.Monsters.ToDictionary(info => info.Id, info => (CreatureKind)info.Type);
        _bodies.Clear();
        foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<Bot>()))
        {
            Bot bot = found.TryCast<Bot>();
            NetworkObject network = bot ? bot.GetComponent<NetworkObject>() : null;
            if (!network || !kinds.TryGetValue(network.ObjectId, out CreatureKind kind))
            {
                continue;
            }

            _bodies[network.ObjectId] = bot.transform;
            if (_looks.TryGetValue(network.ObjectId, out Look known) && known.Bot && known.Bot.Pointer == bot.Pointer)
            {
                continue;
            }

            try
            {
                _looks[network.ObjectId] = Style(bot, kind);
            }
            catch (Exception exception)
            {
                _looks[network.ObjectId] = new Look { Bot = bot, Kind = kind };
                if (_warned.Add(kind))
                {
                    MelonLoader.MelonLogger.Warning("Lethal Custard: could not restyle " + kind + ": " + exception.Message);
                }
            }
        }

        foreach (int id in _looks.Keys.Where(id => !_bodies.ContainsKey(id)).ToList())
        {
            _looks.Remove(id);
        }
    }

    private Look Style(Bot bot, CreatureKind kind)
    {
        CreatureSpec spec = Creatures.Spec(kind);
        bot.transform.localScale = spec.Scale;
        Animator animator = bot.GetComponentInChildren(Il2CppType.Of<Animator>(), true)?.TryCast<Animator>();
        Transform model = animator ? animator.transform : null;
        foreach (Renderer renderer in bot.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer.TryCast<ParticleSystemRenderer>() != null || !renderer.enabled && renderer.TryCast<SkinnedMeshRenderer>() == null)
            {
                continue;
            }

            foreach (Material material in renderer.materials)
            {
                if (material && material.HasProperty("_Color"))
                {
                    Color color = material.color;
                    material.color = new Color(color.r * spec.Tint.r, color.g * spec.Tint.g, color.b * spec.Tint.b, color.a);
                }

                if (material && spec.Glow is { } glow && material.HasProperty("_EmissionColor"))
                {
                    material.EnableKeyword("_EMISSION");
                    material.SetColor("_EmissionColor", glow);
                }
            }
        }

        if (spec.Eyes is { } eyes)
        {
            Eyes(bot, eyes);
        }

        return new Look
        {
            Bot = bot,
            Model = model,
            Animator = animator,
            Rotation = model ? model.localRotation : Quaternion.identity,
            Offset = model ? model.localPosition : Vector3.zero,
            Kind = kind
        };
    }

    private void Eyes(Bot bot, Color glow)
    {
        Transform head = bot.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(node => node.name.EndsWith("Head", StringComparison.OrdinalIgnoreCase) &&
                (node.name.Contains("Bip", StringComparison.OrdinalIgnoreCase) || node.name.StartsWith("Bind_", StringComparison.Ordinal) ||
                 node.name.StartsWith("AUTOMATE_", StringComparison.Ordinal)))
            ?? bot.GetComponentsInChildren<Transform>(true).FirstOrDefault(node => node.name.Contains("head", StringComparison.OrdinalIgnoreCase));
        if (!head)
        {
            return;
        }

        _shader ??= Shader.Find("Standard");
        var material = new Material(_shader) { color = Color.black };
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", glow);
        Vector3 forward = head.InverseTransformDirection(bot.transform.forward);
        Vector3 up = head.InverseTransformDirection(bot.transform.up);
        Vector3 right = head.InverseTransformDirection(bot.transform.right);
        float scale = 1f / Mathf.Max(0.01f, head.lossyScale.x);
        if (head.name == "Bind_Head")
        {
            float size = bot.transform.localScale.y / 0.82f;
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 world = head.position + (head.forward * 0.17f + head.up * 0.045f + head.right * side * 0.066f) * size;
                Eye(head, head.InverseTransformPoint(world), Vector3.one * 0.045f * size * scale, material);
            }

            return;
        }

        foreach (float side in new[] { -1f, 1f })
        {
            Eye(head, (forward * 0.13f + up * 0.06f + right * side * 0.055f) * scale, Vector3.one * 0.055f * scale, material);
        }
    }

    private static void Eye(Transform head, Vector3 local, Vector3 size, Material material)
    {
        GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Object.Destroy(eye.GetComponent<Collider>());
        eye.name = "LethalEye";
        eye.transform.SetParent(head, false);
        eye.transform.localPosition = local;
        eye.transform.localScale = size;
        Renderer renderer = eye.GetComponent<Renderer>();
        renderer.material = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
}
