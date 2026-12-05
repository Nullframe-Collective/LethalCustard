using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal enum ShipPhase : byte
{
    Parked,
    Descending,
    Opening,
    Open,
    Closing,
    Ascending,
    Gone,
    Orbit
}

internal static class ShipPlan
{
    internal const float DescentTime = 10f;
    internal const float OpenTime = 2f;
    internal const float CloseTime = 2.5f;
    internal const float AscentTime = 8f;
    internal const float TakeoffTime = CloseTime + AscentTime;
    internal const float OrbitHeight = 120f;
    internal const float Floor = 0.5f;
    internal const float Roof = 3.45f;
    internal const float Sink = 0f;
    internal const float DoorSlide = 1.32f;
    internal const float GateHalf = 1.4f;
    internal const float LockTime = 30f;
    internal const float RechargeTime = 6f;
    internal const float PullInDelay = 1f;
    internal const float PullInHeight = 45f;
    private static readonly Rect Hull = Rect.MinMaxRect(-2.8f, -4.6f, 2.8f, 3.6f);
    private static readonly Rect Bay = Rect.MinMaxRect(-2.6f, -4.4f, 2.6f, 3.4f);
    private static readonly Rect Deck = Rect.MinMaxRect(-4.65f, -6.25f, 4.65f, 6.25f);
    private static readonly Rect[] Ramps =
    {
        Rect.MinMaxRect(4.6f, 0.3f, 6.2f, 2.1f),
        Rect.MinMaxRect(-6.2f, 0.3f, -4.6f, 2.1f),
        Rect.MinMaxRect(-0.9f, 6.2f, 0.9f, 7.8f)
    };
    internal static readonly Vector3 Console = new(-2.2f, 1.4f, -2.8f);
    internal static readonly Vector3 Lever = new(1.5f, 1.47f, -4.0f);
    internal const string Recharging = "Door hydraulics are recharging.";
    internal static readonly Vector3 DoorOpenButton = new(2.6f, 1.3f, 2.62f);
    internal static readonly Vector3 DoorCloseButton = new(2.6f, 1.3f, 2.38f);
    internal static readonly Vector3 DoorDisplay = new(2.578f, 1.6f, 2.5f);
    internal static readonly Vector3 Emitter = new(1.6f, 3.28f, -0.8f);
    internal static readonly Vector3 TeleportPad = new(1.6f, Floor, -0.8f);
    internal static readonly Vector3 TeleportButton = new(2.6f, 1.6f, -1.9f);
    internal static readonly Vector3 InversePad = new(-1.4f, Floor, 1.9f);
    internal static readonly Vector3 InverseButton = new(-2.6f, 1.6f, 1.2f);
    internal const float ScreenZ = -4.6f + 0.15f + 0.08f + 0.077f;
    internal static readonly Rect MainScreen = new(-1.0f, 2.05f - 0.425f, 1.3f, 0.85f);
    internal static readonly Rect RearScreen = new(1.05f - 0.575f, 2.05f - 0.425f, 1.15f, 0.85f);
    internal static readonly Rect QuotaScreen = new(-1.02f, 2.67f, 0.6f, 0.5f);
    internal static readonly Rect DeadlineScreen = new(-0.37f, 2.67f, 0.6f, 0.5f);
    internal static readonly Rect StaticScreen = new(0.28f, 2.67f, 0.6f, 0.5f);
    internal static readonly Rect CabinScreen = new(0.93f, 2.67f, 0.6f, 0.5f);
    internal static readonly Vector3 DoorScreen = new(2.583f, 2.12f, 2.5f);
    internal static readonly Vector3 TerminalScreen = new(-2.322f, 2.05f, -2.8f);
    internal static readonly Vector3 RearCamera = new(0f, 3.15f, 3.9f);
    internal static readonly Vector3 DoorCamera = new(1.9f, 3.2f, 3.85f);
    internal static readonly Vector3 DoorLook = new(0.6f, 0.4f, 8.2f);
    internal static readonly Vector3 CabinCamera = new(2.4f, 3.15f, 3.3f);
    internal static readonly Vector3[] Nozzles =
    {
        new(-3.6f, 0.05f, -5f), new(3.6f, 0.05f, -5f), new(-3.6f, 0.05f, 5f), new(3.6f, 0.05f, 5f)
    };

    internal static Vector3 Root(Vector3 ground, ShipPhase phase, float clock) => ground + Vector3.up * (Height(phase, clock) - Sink);

    internal static Vector3 Local(Vector3 world, Vector3 root, float yaw) => Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * (world - root);

    internal static Vector3 World(Vector3 local, Vector3 root, float yaw) => root + Quaternion.Euler(0f, yaw, 0f) * local;

    internal static bool InBay(Vector3 world, Vector3 root, float yaw) => InCabin(Local(world, root, yaw));

    internal static bool InCabin(Vector3 local) => Bay.Contains(new Vector2(local.x, local.z)) && local.y is > 0.1f and < 3.3f;

    internal static bool OnShip(Vector3 world, Vector3 root, float yaw) => OnShip(Local(world, root, yaw));

    internal static bool OnShip(Vector3 local) => (Deck.Contains(new Vector2(local.x, local.z)) || Ramps.Any(ramp => ramp.Contains(new Vector2(local.x, local.z)))) &&
        local.y is > -0.4f and < 6f;

    internal static bool InHull(Vector3 local) => Hull.Contains(new Vector2(local.x, local.z));

    internal static float DeckHeight(Vector3 local)
    {
        var flat = new Vector2(local.x, local.z);
        if (Deck.Contains(flat))
        {
            return Floor;
        }

        if (Ramps[0].Contains(flat))
        {
            return Floor * Mathf.Clamp01(1f - (local.x - 4.6f) / 1.6f);
        }

        if (Ramps[1].Contains(flat))
        {
            return Floor * Mathf.Clamp01(1f - (-local.x - 4.6f) / 1.6f);
        }

        return Ramps[2].Contains(flat) ? Floor * Mathf.Clamp01(1f - (local.z - 6.2f) / 1.6f) : 0f;
    }

    internal static bool InBayFloor(Vector3 local) => Bay.Contains(new Vector2(local.x, local.z));

    internal static bool AtDoorway(Vector3 local) => local.x is > -GateHalf and < GateHalf && local.z > 3.1f;

    internal static bool NearDoor(Vector3 local) => local.x is > -1.7f and < 1.7f && local.z is > 3.5f and < 5.8f;

    internal static Vector3 Doorstep => new(0f, Floor, 4.6f);

    internal static Vector3 IntoBay(Vector3 local) =>
        new(Mathf.Clamp(local.x, Bay.xMin + 0.3f, Bay.xMax - 0.3f), local.y, Mathf.Clamp(local.z, Bay.yMin + 0.3f, Bay.yMax - 0.3f));

    internal static Vector3 OutOfHull(Vector3 local)
    {
        Vector3 best = Doorstep;
        float bestDistance = float.MaxValue;
        foreach (Vector2 exit in new[]
        {
            new Vector2(Hull.xMin - 0.8f, local.z), new Vector2(Hull.xMax + 0.8f, local.z),
            new Vector2(local.x, Hull.yMin - 0.8f), new Vector2(local.x, Hull.yMax + 0.8f)
        })
        {
            float distance = (exit - new Vector2(local.x, local.z)).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = new Vector3(exit.x, local.y, exit.y);
            }
        }

        return best;
    }

    internal static Vector3 Seat(int index)
    {
        int column = index % 2;
        int row = index / 2 % 4;
        return new Vector3(column == 0 ? -0.6f : 0.4f, Floor + 0.08f, -2.6f + row * 1.2f);
    }

    internal static float Height(ShipPhase phase, float clock) => phase switch
    {
        ShipPhase.Descending => OrbitHeight * Mathf.Pow(1f - Mathf.Clamp01(clock / DescentTime), 2.2f),
        ShipPhase.Ascending => OrbitHeight * Mathf.Pow(Mathf.Clamp01(clock / AscentTime), 2f),
        ShipPhase.Orbit or ShipPhase.Gone => OrbitHeight,
        _ => 0f
    };

    internal static bool Moving(ShipPhase phase) => phase is ShipPhase.Descending or ShipPhase.Ascending;

    internal static float NextPower(float power, bool open, float delta) =>
        Mathf.Clamp01(open ? power + delta / RechargeTime : power - delta / LockTime);

    internal static float Thrust(ShipPhase phase, float clock) => phase switch
    {
        ShipPhase.Descending => clock > DescentTime - 1.2f ? Mathf.Clamp01((DescentTime - clock) / 1.2f) * 0.6f + 0.4f : 1f,
        ShipPhase.Opening => Mathf.Clamp01(1f - clock / 1.2f) * 0.4f,
        ShipPhase.Closing => Mathf.Clamp01((clock - 1f) / (CloseTime - 1f)) * 0.6f,
        ShipPhase.Ascending => 1f,
        _ => 0f
    };
}

internal sealed class ShipView
{
    private GameObject _root;
    private Transform _door;
    private Transform _doorRight;
    private Vector3 _doorRightBase;
    private Vector3 _doorBase;
    private float _doorOffset;
    private Renderer _openLight;
    private Renderer _closeLight;
    private readonly List<(Transform Outer, Transform Inner, Light Light)> _flames = new();
    private AudioSource _engine;
    private Light _beacon;
    private readonly List<Light> _cabin = new();

    internal bool ForceOpen { get; set; }
    private float _rest;
    private float _leverAngle = -35f;
    private Transform _lever;
    private GameObject _teleporter;
    private GameObject _inverse;
    private float _nextRetry;
    private readonly float _nozzleY = ShipPlan.Nozzles[0].y;
    private Shader _shader;

    internal bool Dropship { get; private set; }
    internal Transform Root => _root ? _root.transform : null;

    internal void Update(Vector3 ground, float yaw, ShipPhase phase, float clock, bool door, ICollection<string> upgrades, bool power = true)
    {
        foreach (Light cabin in _cabin.Where(cabin => cabin && cabin.enabled != power))
        {
            cabin.enabled = power;
        }

        if (_root && !Dropship && Time.time >= _nextRetry)
        {
            _nextRetry = Time.time + 3f;
            LethalProps.Refresh();
            if (LethalProps.Has("Dropship"))
            {
                Clear();
            }
        }

        if (!_root)
        {
            Create();
            if (!_root)
            {
                return;
            }
        }

        Install(upgrades);
        bool visible = phase != ShipPhase.Gone;
        if (_root.activeSelf != visible)
        {
            _root.SetActive(visible);
        }

        _root.transform.SetPositionAndRotation(ShipPlan.Root(ground, phase, clock) + Vector3.up * (_rest + (Dropship ? 0f : ShipPlan.Sink)),
            Quaternion.Euler(0f, yaw, 0f));
        bool open = door && phase is ShipPhase.Descending or ShipPhase.Opening or ShipPhase.Open || ForceOpen;
        _doorOffset = Mathf.MoveTowards(_doorOffset, open ? ShipPlan.DoorSlide : 0f, Time.deltaTime * 2.2f);
        if (_door)
        {
            _door.localPosition = _doorBase + Vector3.left * _doorOffset;
        }

        if (_doorRight)
        {
            _doorRight.localPosition = _doorRightBase + Vector3.right * _doorOffset;
        }

        bool landed = phase is ShipPhase.Opening or ShipPhase.Open or ShipPhase.Closing;
        _leverAngle = Mathf.MoveTowards(_leverAngle, landed || phase == ShipPhase.Descending ? 35f : -35f, Time.deltaTime * 90f);
        if (_lever)
        {
            _lever.localRotation = Quaternion.Euler(_leverAngle, 0f, 0f);
        }

        if (_openLight && _closeLight)
        {
            _openLight.material.SetColor("_EmissionColor", open ? new Color(0.2f, 2.2f, 0.4f) : new Color(0.02f, 0.25f, 0.05f));
            _closeLight.material.SetColor("_EmissionColor", open ? new Color(0.3f, 0.03f, 0.02f) : new Color(2.4f, 0.2f, 0.1f));
        }

        float thrust = ShipPlan.Thrust(phase, clock);
        foreach ((Transform outer, Transform inner, Light light) in _flames)
        {
            bool on = thrust > 0.02f;
            if (outer.gameObject.activeSelf != on)
            {
                outer.gameObject.SetActive(on);
                inner.gameObject.SetActive(on);
            }

            float flicker = 0.85f + Mathf.PerlinNoise(Time.time * 18f, outer.GetInstanceID() * 0.01f) * 0.3f;
            float length = (1.2f + 2.6f * thrust) * flicker;
            outer.localScale = new Vector3(0.95f, length / 2f, 0.95f);
            outer.localPosition = new Vector3(outer.localPosition.x, _nozzleY - length / 2f, outer.localPosition.z);
            inner.localScale = new Vector3(0.5f, length * 0.35f, 0.5f);
            inner.localPosition = new Vector3(inner.localPosition.x, _nozzleY - length * 0.35f, inner.localPosition.z);
            light.intensity = thrust * (2.6f + flicker * 0.4f);
        }

        if (_engine)
        {
            _engine.volume = Mathf.MoveTowards(_engine.volume, thrust * 0.9f, Time.deltaTime * 1.5f);
            if (_engine.volume > 0.01f && !_engine.isPlaying && _engine.clip)
            {
                _engine.Play();
            }
            else if (_engine.volume <= 0.01f && _engine.isPlaying)
            {
                _engine.Stop();
            }
        }

        if (_beacon)
        {
            _beacon.intensity = Mathf.Repeat(Time.time, 1.4f) < 0.25f ? 4f : 0f;
        }
    }

    private void Install(ICollection<string> upgrades)
    {
        if (!Dropship || upgrades == null)
        {
            return;
        }

        if (!_teleporter && upgrades.Contains("teleporter"))
        {
            _teleporter = LethalProps.Spawn("Teleporter", _root.transform, false);
            if (_teleporter)
            {
                _teleporter.transform.localPosition = ShipPlan.Emitter;
                _teleporter.transform.localRotation = Quaternion.identity;
                Button(ShipPlan.TeleportButton, new Color(0.1f, 0.4f, 1f), new Color(0.3f, 1.2f, 3f), 1f);
                AddLight(ShipPlan.TeleportPad + Vector3.up * 1.2f, new Color(0.3f, 0.6f, 1f), 3f, 0.8f);
            }
        }

        if (!_inverse && upgrades.Contains("inverse"))
        {
            _inverse = LethalProps.Spawn("InverseTeleporter", _root.transform, true);
            if (_inverse)
            {
                _inverse.transform.localPosition = ShipPlan.InversePad + Vector3.up * 0.005f;
                _inverse.transform.localRotation = Quaternion.identity;
                Button(ShipPlan.InverseButton, new Color(0.8f, 0.05f, 0.03f), new Color(3f, 0.3f, 0.1f), -1f);
                AddLight(ShipPlan.InversePad + Vector3.up * 0.8f, new Color(1f, 0.2f, 0.1f), 2.5f, 0.7f);
            }
        }
    }

    private void Button(Vector3 local, Color color, Color glow, float side)
    {
        Material panel = Solid(new Color(0.08f, 0.08f, 0.09f), 0.4f);
        Part(PrimitiveType.Cube, local, new Vector3(0.08f, 0.5f, 0.4f), panel, _root.transform);
        Transform knob = Part(PrimitiveType.Cylinder, local + new Vector3(-0.06f * side, 0f, 0f), new Vector3(0.22f, 0.04f, 0.22f),
            Solid(color, 0.5f, glow), _root.transform);
        knob.localRotation = Quaternion.Euler(0f, 0f, 90f);
    }

    internal Vector3 SeatWorld(int index) => Root ? Root.TransformPoint(ShipPlan.Seat(index)) : Vector3.zero;

    internal void Clear()
    {
        if (_root)
        {
            Object.Destroy(_root);
        }

        _root = null;
        _door = null;
        _doorOffset = 0f;
        _lever = null;
        _openLight = null;
        _doorRight = null;
        _cabin.Clear();
        _closeLight = null;
        _teleporter = null;
        _inverse = null;
        _flames.Clear();
    }

    private void Create()
    {
        LethalProps.Refresh();
        _root = LethalProps.Spawn("Dropship", null, true);
        Dropship = _root;
        if (_root)
        {
            Object.DontDestroyOnLoad(_root);
            foreach (Transform child in _root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == "DoorL")
                {
                    _door = child;
                    _doorBase = child.localPosition;
                }
                else if (child.name == "DoorR")
                {
                    _doorRight = child;
                    _doorRightBase = child.localPosition;
                }
                else if (child.name == "Walk" && child.GetComponent<Renderer>() is { } walk)
                {
                    walk.enabled = false;
                }
            }

            _rest = 0f;
            foreach (Vector3 nozzle in ShipPlan.Nozzles)
            {
                _flames.Add(Flame(nozzle));
            }

            BuildControls();
            _cabin.Add(AddLight(new Vector3(0f, 3.0f, -2.2f), new Color(1f, 0.93f, 0.82f), 6.5f, 2f));
            _cabin.Add(AddLight(new Vector3(0f, 3.0f, 1.2f), new Color(1f, 0.93f, 0.82f), 6.5f, 2f));
            AddLight(new Vector3(-3.6f, 4.2f, -5.2f), new Color(1f, 0.92f, 0.8f), 7f, 1.2f);
            AddLight(new Vector3(3.6f, 4.2f, 5.2f), new Color(1f, 0.92f, 0.8f), 7f, 1.2f);
            _beacon = AddLight(new Vector3(-2.2f, 5.6f, -4.1f), new Color(1f, 0.1f, 0.05f), 2.6f, 0f);
            _engine = _root.AddComponent<AudioSource>();
            LethalMixer.Route(_engine);
            _engine.spatialBlend = 1f;
            _engine.rolloffMode = AudioRolloffMode.Linear;
            _engine.minDistance = 6f;
            _engine.maxDistance = 90f;
            _engine.loop = true;
            _engine.volume = 0f;
            _engine.dopplerLevel = 0f;
            _engine.clip = Clip("Flame_Attack_4") ?? Clip("chainsaw_operating");
            return;
        }

        GameObject source = Resources.Load("SupplyHelicopter")?.TryCast<GameObject>();
        if (!source)
        {
            return;
        }

        _root = Object.Instantiate(source);
        _root.name = "LethalDropship";
        Object.DontDestroyOnLoad(_root);
        foreach (KillZone zone in _root.GetComponentsInChildren<KillZone>(true))
        {
            Object.Destroy(zone.gameObject);
        }

        foreach (Rigidbody body in _root.GetComponentsInChildren<Rigidbody>(true))
        {
            Object.Destroy(body);
        }

        Collider rootCollider = _root.GetComponent<Collider>();
        if (rootCollider)
        {
            Object.Destroy(rootCollider);
        }

        float lowest = 0f;
        foreach (Renderer renderer in _root.GetComponentsInChildren<Renderer>())
        {
            if (renderer.enabled && !renderer.GetComponentInParent<KillZone>())
            {
                lowest = Mathf.Min(lowest, renderer.bounds.min.y - _root.transform.position.y);
            }
        }

        _rest = Mathf.Clamp(-lowest, 0f, 6f);
        AddLight(new Vector3(0f, 4.5f, 0f), new Color(1f, 0.92f, 0.8f), 16f, 2.2f);
        _beacon = AddLight(new Vector3(0f, 7f, 0f), new Color(1f, 0.1f, 0.05f), 22f, 0f);
    }

    private void BuildControls()
    {
        Material metal = Solid(new Color(0.18f, 0.18f, 0.19f), 0.6f);
        Material red = Solid(new Color(0.7f, 0.05f, 0.03f), 0.5f, new Color(1.2f, 0.1f, 0.05f));
        Part(PrimitiveType.Cube, ShipPlan.Lever, new Vector3(0.22f, 0.08f, 0.3f), metal, _root.transform);
        var pivot = new GameObject("LeverPivot");
        pivot.transform.SetParent(_root.transform, false);
        pivot.transform.localPosition = ShipPlan.Lever + Vector3.up * 0.04f;
        _lever = pivot.transform;
        Part(PrimitiveType.Cylinder, new Vector3(0f, 0.18f, 0f), new Vector3(0.035f, 0.18f, 0.035f), metal, pivot.transform);
        Part(PrimitiveType.Sphere, new Vector3(0f, 0.37f, 0f), Vector3.one * 0.09f, red, pivot.transform);
        _openLight = DoorKnob(ShipPlan.DoorOpenButton, new Color(0.05f, 0.5f, 0.1f));
        _closeLight = DoorKnob(ShipPlan.DoorCloseButton, new Color(0.6f, 0.05f, 0.03f));
    }

    private Renderer DoorKnob(Vector3 local, Color color)
    {
        Transform knob = Part(PrimitiveType.Cylinder, local + new Vector3(-0.03f, 0f, 0f), new Vector3(0.13f, 0.025f, 0.13f),
            Solid(color, 0.5f, color * 2f), _root.transform);
        knob.localRotation = Quaternion.Euler(0f, 0f, 90f);
        return knob.GetComponent<Renderer>();
    }

    private Transform Part(PrimitiveType type, Vector3 position, Vector3 scale, Material material, Transform parent)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        Object.Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().material = material;
        return part.transform;
    }

    private Material Solid(Color color, float smoothness, Color emission = default)
    {
        _shader ??= Shader.Find("Standard");
        var material = new Material(_shader) { color = color };
        material.SetFloat("_Glossiness", smoothness);
        if (emission != default)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
        }

        return material;
    }

    private (Transform Outer, Transform Inner, Light Light) Flame(Vector3 nozzle)
    {
        Transform outer = Cone(nozzle, new Color(1f, 0.45f, 0.08f, 0.55f), new Color(3f, 1.1f, 0.2f));
        Transform inner = Cone(nozzle, new Color(1f, 0.9f, 0.6f, 0.8f), new Color(4f, 3.4f, 1.6f));
        var holder = new GameObject("FlameLight");
        holder.transform.SetParent(_root.transform, false);
        holder.transform.localPosition = nozzle + Vector3.down * 2.6f;
        Light light = holder.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.55f, 0.2f);
        light.range = 7f;
        light.intensity = 0f;
        outer.gameObject.SetActive(false);
        inner.gameObject.SetActive(false);
        return (outer, inner, light);
    }

    private Transform Cone(Vector3 nozzle, Color color, Color emission)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.Destroy(part.GetComponent<Collider>());
        part.name = "Flame";
        part.transform.SetParent(_root.transform, false);
        part.transform.localPosition = nozzle;
        _shader ??= Shader.Find("Standard");
        var material = new Material(_shader) { color = color };
        material.SetFloat("_Mode", 2f);
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        material.SetInt("_ZWrite", 0);
        material.EnableKeyword("_ALPHABLEND_ON");
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", emission);
        material.renderQueue = 3100;
        Renderer renderer = part.GetComponent<Renderer>();
        renderer.material = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return part.transform;
    }

    private Light AddLight(Vector3 local, Color color, float range, float intensity)
    {
        var holder = new GameObject("DropshipLight");
        holder.transform.SetParent(_root.transform, false);
        holder.transform.localPosition = local;
        Light light = holder.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = range;
        light.intensity = intensity;
        light.renderMode = LightRenderMode.ForcePixel;
        light.shadows = LightShadows.None;
        return light;
    }

    private static AudioClip Clip(string name)
    {
        foreach (Object found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<AudioClip>()))
        {
            AudioClip clip = found.TryCast<AudioClip>();
            if (clip && clip.name == name)
            {
                return clip;
            }
        }

        return null;
    }
}
