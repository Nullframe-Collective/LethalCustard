using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal sealed class LethalSky
{
    private const int Drops = 520;
    private const float HeavyWeight = 9f;

    private readonly List<GameObject> _patches = new();
    private readonly HashSet<int> _seenStrikes = new();
    private readonly List<(GameObject Bolt, float Until)> _bolts = new();
    private readonly System.Random _random = new();
    private Weather _applied = Weather.Clear;
    private bool _active;
    private GameObject _rain;
    private Mesh _rainMesh;
    private Vector3[] _drops;
    private Vector3[] _rainVertices;
    private GameObject _water;
    private GameObject _sparks;
    private Light _sparkLight;
    private AudioSource _sparkSound;
    private AudioSource _rainSound;
    private AudioSource _windSound;
    private float _nextRumble;
    private Material _sprite;
    private Texture2D _disc;
    private string _patchKey;
    private float _nextRoof;
    private bool _roofed;

    internal float Flash { get; private set; }

    internal bool Underwater { get; private set; }

    internal Weather Current => _active ? _applied : Weather.Clear;

    internal void Update(ExpeditionSnapshot state, bool running, Camera view, Func<int, Vector3?> lootAt)
    {
        Flash = Mathf.MoveTowards(Flash, 0f, Time.deltaTime * 3f);
        Weather weather = state != null && running ? (Weather)state.Weather : Weather.Clear;
        if (!running || weather == Weather.Clear)
        {
            if (_active)
            {
                Clear();
            }

            return;
        }

        if (!_active || weather != _applied)
        {
            Clear();
            Apply(weather);
        }

        Vector3 eye = view ? view.transform.position : Vector3.zero;
        UpdateRain(weather, eye);
        UpdateWater(state, eye);
        UpdatePatches(state);
        UpdateStrikes(state, eye);
        UpdateSparks(state, lootAt);
    }

    internal (float Factor, bool NoSprint) Movement(ExpeditionSnapshot state, Vector3 feet, float weight)
    {
        if (!_active || state == null)
        {
            return (1f, false);
        }

        if ((Weather)state.Weather == Weather.Rainy && LethalHazards.InPatch(state.Patches, feet))
        {
            return (weight >= HeavyWeight ? 0.06f : 0.42f, true);
        }

        float depth = state.Water - feet.y;
        if ((Weather)state.Weather == Weather.Flooded && depth > 0.45f)
        {
            return (depth > 1.2f ? 0.5f : 0.6f, true);
        }

        return (1f, false);
    }

    internal void Clear()
    {
        _active = false;
        Underwater = false;
        foreach (GameObject patch in _patches.Where(patch => patch))
        {
            Object.Destroy(patch);
        }

        _patches.Clear();
        _patchKey = null;
        foreach ((GameObject bolt, _) in _bolts.Where(pair => pair.Bolt))
        {
            Object.Destroy(bolt);
        }

        _bolts.Clear();
        foreach (GameObject item in new[] { _rain, _water, _sparks })
        {
            if (item)
            {
                Object.Destroy(item);
            }
        }

        _rain = null;
        _rainSound = null;
        _windSound = null;
        _nextRumble = 0f;
        _water = null;
        _sparks = null;
        _rainMesh = null;
    }

    internal static (float Density, Color Fog, float Ambient, float Sun, Color Tint) Look(Weather weather) => weather switch
    {
        Weather.Foggy => (0.085f, new Color(0.56f, 0.6f, 0.62f), 0.85f, 0.6f, Color.white),
        Weather.Eclipsed => (0.018f, new Color(0.16f, 0.02f, 0.01f), 0.4f, 0.22f, new Color(1f, 0.35f, 0.2f)),
        Weather.Stormy => (0.011f, new Color(0.36f, 0.39f, 0.44f), 0.8f, 0.6f, new Color(0.8f, 0.85f, 1f)),
        Weather.Rainy => (0.009f, new Color(0.42f, 0.45f, 0.48f), 0.85f, 0.7f, new Color(0.88f, 0.92f, 1f)),
        _ => (0.008f, new Color(0.35f, 0.42f, 0.45f), 0.9f, 0.8f, Color.white)
    };

    private void Apply(Weather weather)
    {
        _active = true;
        _applied = weather;
    }

    private Material Sprite(Color color)
    {
        _sprite ??= new Material(Shader.Find("Sprites/Default"));
        return new Material(_sprite) { color = color };
    }

    private void UpdateRain(Weather weather, Vector3 eye)
    {
        if (weather is not (Weather.Rainy or Weather.Stormy or Weather.Flooded))
        {
            return;
        }

        if (!_rain)
        {
            _rain = new GameObject("LethalRain");
            Object.DontDestroyOnLoad(_rain);
            _rainMesh = new Mesh { name = "LethalRainMesh" };
            _rainMesh.MarkDynamic();
            _drops = new Vector3[Drops];
            _rainVertices = new Vector3[Drops * 4];
            var triangles = new int[Drops * 6];
            for (int index = 0; index < Drops; index++)
            {
                _drops[index] = new Vector3((float)_random.NextDouble() * 30f - 15f, (float)_random.NextDouble() * 18f, (float)_random.NextDouble() * 30f - 15f);
                triangles[index * 6] = index * 4;
                triangles[index * 6 + 1] = index * 4 + 1;
                triangles[index * 6 + 2] = index * 4 + 2;
                triangles[index * 6 + 3] = index * 4 + 2;
                triangles[index * 6 + 4] = index * 4 + 3;
                triangles[index * 6 + 5] = index * 4;
            }

            _rainMesh.vertices = _rainVertices;
            _rainMesh.triangles = triangles;
            _rain.AddComponent<MeshFilter>().sharedMesh = _rainMesh;
            MeshRenderer renderer = _rain.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Sprite(new Color(0.75f, 0.8f, 0.9f, 0.32f));
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _rainSound = _rain.AddComponent<AudioSource>();
            LethalMixer.Route(_rainSound);
            _rainSound.loop = true;
            _rainSound.spatialBlend = 0f;
            _rainSound.volume = 0.3f;
            if (weather == Weather.Stormy)
            {
                _windSound = _rain.AddComponent<AudioSource>();
                LethalMixer.Route(_windSound);
                _windSound.loop = true;
                _windSound.spatialBlend = 0f;
                _windSound.volume = 0.35f;
            }
        }

        Loop(_rainSound, weather == Weather.Stormy ? "rain_heavy" : "rain");
        Loop(_windSound, "wind");
        if (weather != Weather.Flooded && Time.time >= _nextRumble)
        {
            bool first = _nextRumble <= 0f;
            _nextRumble = Time.time + (weather == Weather.Stormy ? 10f + (float)_random.NextDouble() * 18f : 30f + (float)_random.NextDouble() * 40f);
            if (!first)
            {
                Rumble(eye, weather == Weather.Stormy);
            }
        }

        if (Time.time >= _nextRoof)
        {
            _nextRoof = Time.time + 0.4f;
            _roofed = Physics.Raycast(eye + Vector3.up * 0.3f, Vector3.up, 40f, -1, QueryTriggerInteraction.Ignore);
        }

        _rain.transform.position = new Vector3(eye.x, eye.y - 6f, eye.z);
        if (_rainSound)
        {
            _rainSound.volume = Mathf.MoveTowards(_rainSound.volume, _roofed ? 0.12f : 0.3f, Time.deltaTime);
        }

        float fall = Mathf.Min(Time.deltaTime, 0.1f) * 16f;
        Vector3 side = Vector3.Cross(Vector3.up, Camera.main ? Camera.main.transform.forward : Vector3.forward).normalized * 0.012f;
        for (int index = 0; index < Drops; index++)
        {
            Vector3 drop = _drops[index];
            drop.y -= fall * (0.85f + (index % 7) * 0.05f);
            if (drop.y < 0f)
            {
                drop = new Vector3((float)_random.NextDouble() * 30f - 15f, Mathf.Repeat(drop.y, 18f) + (float)_random.NextDouble() * 2f,
                    (float)_random.NextDouble() * 30f - 15f);
            }

            _drops[index] = drop;
            bool shown = !_roofed || drop.sqrMagnitude > 0f && new Vector2(drop.x, drop.z).magnitude > 9f;
            Vector3 top = shown ? drop + Vector3.up * 0.55f : drop;
            _rainVertices[index * 4] = drop - side;
            _rainVertices[index * 4 + 1] = top - side;
            _rainVertices[index * 4 + 2] = top + side;
            _rainVertices[index * 4 + 3] = shown ? drop + side : drop - side;
        }

        _rainMesh.vertices = _rainVertices;
        _rainMesh.RecalculateBounds();
    }

    private void UpdateWater(ExpeditionSnapshot state, Vector3 eye)
    {
        bool flooded = (Weather)state.Weather == Weather.Flooded && state.Water > -9000f;
        Underwater = flooded && eye.y < state.Water;
        if (!flooded)
        {
            return;
        }

        if (!_water)
        {
            _water = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _water.name = "LethalFloodWater";
            Object.Destroy(_water.GetComponent<Collider>());
            Object.DontDestroyOnLoad(_water);
            _water.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _water.transform.localScale = new Vector3(900f, 900f, 1f);
            MeshRenderer renderer = _water.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Sprite(new Color(0.12f, 0.24f, 0.26f, 0.78f));
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        _water.transform.position = new Vector3(state.HeliX, state.Water, state.HeliZ);
    }

    private Texture2D Disc()
    {
        if (_disc)
        {
            return _disc;
        }

        const int size = 64;
        _disc = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var random = new System.Random(3);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float edge = 0.86f + 0.1f * Mathf.Sin(Mathf.Atan2(dy, dx) * 5f);
                float alpha = Mathf.Clamp01((edge - distance) * 8f);
                float shade = 0.8f + (float)random.NextDouble() * 0.2f;
                _disc.SetPixel(x, y, new Color(shade, shade, shade, alpha));
            }
        }

        _disc.Apply(false);
        return _disc;
    }

    private void UpdatePatches(ExpeditionSnapshot state)
    {
        List<float> patches = state.Patches ?? new List<float>();
        string key = state.RunId + ":" + patches.Count;
        if (key == _patchKey)
        {
            return;
        }

        _patchKey = key;
        foreach (GameObject patch in _patches.Where(patch => patch))
        {
            Object.Destroy(patch);
        }

        _patches.Clear();
        for (int index = 0; index + 3 < patches.Count; index += 4)
        {
            GameObject patch = GameObject.CreatePrimitive(PrimitiveType.Quad);
            patch.name = "LethalQuicksand";
            Object.Destroy(patch.GetComponent<Collider>());
            Object.DontDestroyOnLoad(patch);
            patch.transform.SetPositionAndRotation(new Vector3(patches[index], patches[index + 1] + 0.04f, patches[index + 2]),
                Quaternion.Euler(90f, index * 37f, 0f));
            patch.transform.localScale = new Vector3(patches[index + 3] * 2.1f, patches[index + 3] * 2.1f, 1f);
            Material material = Sprite(new Color(0.2f, 0.13f, 0.07f, 0.96f));
            material.mainTexture = Disc();
            MeshRenderer renderer = patch.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _patches.Add(patch);
        }
    }

    private void UpdateStrikes(ExpeditionSnapshot state, Vector3 eye)
    {
        foreach (StrikeInfo strike in state.Strikes ?? new List<StrikeInfo>())
        {
            if (_seenStrikes.Add(strike.Id))
            {
                Bolt(new Vector3(strike.X, strike.Y, strike.Z), eye);
            }
        }

        for (int index = _bolts.Count - 1; index >= 0; index--)
        {
            if (Time.time >= _bolts[index].Until)
            {
                if (_bolts[index].Bolt)
                {
                    Object.Destroy(_bolts[index].Bolt);
                }

                _bolts.RemoveAt(index);
            }
        }
    }

    private void Bolt(Vector3 point, Vector3 eye)
    {
        var holder = new GameObject("LethalBolt");
        Object.DontDestroyOnLoad(holder);
        holder.transform.position = point;
        Vector3 cursor = point + Vector3.up * 70f;
        Vector3 facing = Vector3.Cross(Vector3.up, (eye - point).normalized).normalized;
        if (facing.sqrMagnitude < 0.01f)
        {
            facing = Vector3.right;
        }

        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int step = 0; step < 14; step++)
        {
            Vector3 next = step == 13
                ? point
                : Vector3.Lerp(cursor, point, 1f / (14 - step)) + new Vector3((float)_random.NextDouble() - 0.5f, 0f, (float)_random.NextDouble() - 0.5f) * 5f;
            float width = 0.35f;
            int start = vertices.Count;
            vertices.Add(cursor - point - facing * width);
            vertices.Add(cursor - point + facing * width);
            vertices.Add(next - point + facing * width);
            vertices.Add(next - point - facing * width);
            triangles.AddRange(new[] { start, start + 1, start + 2, start + 2, start + 3, start });
            cursor = next;
        }

        var mesh = new Mesh { name = "LethalBoltMesh" };
        mesh.vertices = vertices.ToArray();
        mesh.triangles = triangles.ToArray();
        mesh.RecalculateBounds();
        holder.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = holder.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = Sprite(new Color(0.85f, 0.9f, 1f, 1f));
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var glow = new GameObject("LethalBoltLight");
        glow.transform.SetParent(holder.transform, false);
        glow.transform.localPosition = Vector3.up * 6f;
        Light light = glow.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.75f, 0.85f, 1f);
        light.range = 90f;
        light.intensity = 6f;
        AudioSource sound = holder.AddComponent<AudioSource>();
        LethalMixer.Route(sound);
        sound.spatialBlend = 0.7f;
        sound.rolloffMode = AudioRolloffMode.Linear;
        sound.minDistance = 20f;
        sound.maxDistance = 400f;
        _bolts.Add((holder, Time.time + 4.5f));
        AudioClip thunder = LethalSynth.Get(_random.NextDouble() < 0.5 ? "thunder" : "thunder2");
        if (thunder)
        {
            sound.PlayOneShot(thunder, 1f);
        }
        Object.Destroy(renderer, 0.35f);
        Object.Destroy(light, 0.25f);
        float distance = Vector3.Distance(eye, point);
        Flash = Mathf.Max(Flash, Mathf.Clamp01(1.2f - distance / 120f));
    }

    private static void Loop(AudioSource source, string clip)
    {
        if (!source)
        {
            return;
        }

        if (!source.clip)
        {
            source.clip = LethalSynth.Get(clip);
        }

        if (source.clip && !source.isPlaying)
        {
            source.Play();
        }
    }

    private void Rumble(Vector3 eye, bool storm)
    {
        AudioClip clip = LethalSynth.Get(_random.NextDouble() < 0.5 ? "thunder_far" : "thunder_far2");
        if (!clip)
        {
            return;
        }

        float angle = (float)_random.NextDouble() * Mathf.PI * 2f;
        var holder = new GameObject("LethalRumble");
        Object.DontDestroyOnLoad(holder);
        holder.transform.position = eye + new Vector3(Mathf.Cos(angle), 0.3f, Mathf.Sin(angle)) * 60f;
        AudioSource source = holder.AddComponent<AudioSource>();
        LethalMixer.Route(source);
        source.spatialBlend = 0.5f;
        source.minDistance = 40f;
        source.maxDistance = 500f;
        source.pitch = 0.85f + (float)_random.NextDouble() * 0.25f;
        source.PlayOneShot(clip, storm ? 0.9f : 0.6f);
        Object.Destroy(holder, clip.length + 1f);
        if (storm)
        {
            Flash = Mathf.Max(Flash, 0.18f + (float)_random.NextDouble() * 0.15f);
        }
    }

    private void UpdateSparks(ExpeditionSnapshot state, Func<int, Vector3?> lootAt)
    {
        Vector3? at = state.Charged >= 0 ? lootAt(state.Charged) : null;
        if (at == null)
        {
            if (_sparks)
            {
                _sparks.SetActive(false);
            }

            return;
        }

        if (!_sparks)
        {
            _sparks = new GameObject("LethalSparks");
            Object.DontDestroyOnLoad(_sparks);
            _sparkLight = _sparks.AddComponent<Light>();
            _sparkLight.type = LightType.Point;
            _sparkLight.color = new Color(0.5f, 0.8f, 1f);
            _sparkLight.range = 6f;
            _sparkSound = _sparks.AddComponent<AudioSource>();
            LethalMixer.Route(_sparkSound);
            _sparkSound.loop = true;
            _sparkSound.spatialBlend = 1f;
            _sparkSound.minDistance = 2f;
            _sparkSound.maxDistance = 30f;
            _sparkSound.rolloffMode = AudioRolloffMode.Linear;
        }

        if (!_sparks.activeSelf)
        {
            _sparks.SetActive(true);
        }

        Loop(_sparkSound, "zap");

        _sparks.transform.position = at.Value + Vector3.up * 0.3f;
        _sparkLight.intensity = _random.NextDouble() < 0.5 ? 0.2f : 3.5f;
    }
}
