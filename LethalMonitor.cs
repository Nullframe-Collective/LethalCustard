using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal sealed class ScreenFrame
{
    internal ShipPhase Phase;
    internal ExpeditionPhase Expedition;
    internal float DoorPower;
    internal bool DoorOpen;
    internal ExpeditionSnapshot State;
    internal IEnumerable<LootState> Loot;
    internal IReadOnlyDictionary<int, Transform> Bodies;
}

internal sealed class LethalMonitor
{
    private const float Interval = 0.1f;
    private const int MarkerLayer = 31;
    private static readonly Color Ink = new(0.35f, 1f, 0.35f);
    private static readonly Color Navy = new(0.0f, 0.0f, 0.22f);

    private readonly List<GameObject> _owned = new();
    private readonly List<(Renderer Renderer, Material Material)> _markers = new();
    private readonly List<Feed> _feeds = new();
    private Transform _ship;
    private RenderTexture _texture;
    private Camera _camera;
    private Material _mainMaterial;
    private PixelText _label;
    private PixelText _moon;
    private PixelText _quota;
    private PixelText _deadline;
    private PixelText _door;
    private PixelText _static;
    private PixelText _terminal;
    private Material _doorMaterial;
    private bool _broken;
    private Texture2D _circle;
    private Texture2D _triangle;
    private Texture2D _cone;
    private Shader _shader;
    private Shader _sprite;
    private float _next;

    internal Texture Texture => _texture;

    internal bool Live { get; private set; }

    private sealed class Feed
    {
        internal Camera Camera;
        internal RenderTexture Texture;
        internal float Interval;
        internal float Next;
        internal Vector3 Local;
        internal Vector3 Look;
    }

    internal void Update(Transform ship, ScreenFrame frame, bool on)
    {
        if (_broken)
        {
            return;
        }

        try
        {
            Step(ship, frame, on);
        }
        catch (Exception exception)
        {
            _broken = true;
            Live = false;
            MelonLoader.MelonLogger.Warning("Lethal Custard: ship screens disabled: " + exception);
            Dispose();
        }
    }

    private void Step(Transform ship, ScreenFrame frame, bool on)
    {
        if (!on || !ship || frame?.State == null)
        {
            Live = false;
            Show(false);
            return;
        }

        if (_broken)
        {
            return;
        }

        if (_ship != ship)
        {
            Dispose();
            try
            {
                Build(ship);
            }
            catch (Exception exception)
            {
                _broken = true;
                MelonLoader.MelonLogger.Warning("Lethal Custard: ship screens disabled: " + exception.Message);
                Dispose();
                return;
            }
        }

        Show(true);
        Texts(frame);
        foreach (Feed feed in _feeds)
        {
            if (Time.time >= feed.Next)
            {
                feed.Next = Time.time + feed.Interval;
                RenderFeed(feed);
            }
        }

        if (Time.time < _next)
        {
            return;
        }

        _next = Time.time + Interval;
        int target = frame.State.Monitor;
        PlayerNetworkController avatar = target >= 0 ? GameAccess.Players().FirstOrDefault(player => player.OwnerId == target) : null;
        Live = avatar;
        if (!avatar)
        {
            Clear(_texture, new Color(0.01f, 0.03f, 0.02f));
            return;
        }

        RenderMap(avatar, ship, frame);
    }

    internal void Dispose()
    {
        foreach (GameObject item in _owned.Where(item => item))
        {
            Object.Destroy(item);
        }

        foreach (Feed feed in _feeds.Where(feed => feed.Texture))
        {
            feed.Texture.Release();
            Object.Destroy(feed.Texture);
        }

        if (_texture)
        {
            _texture.Release();
            Object.Destroy(_texture);
        }

        _owned.Clear();
        _feeds.Clear();
        _markers.Clear();
        _texture = null;
        _camera = null;
        _ship = null;
    }

    private void Build(Transform ship)
    {
        _ship = ship;
        _shown = true;
        _texture = new RenderTexture(512, 288, 16) { name = "LethalRadar" };
        _texture.Create();
        _camera = NewCamera("LethalRadarCamera", _texture);
        _mainMaterial = WallScreen(ShipPlan.MainScreen, _texture, Color.white);
        _moon = new PixelText(156, 102);
        _label = new PixelText(220, 18);
        Rect main = ShipPlan.MainScreen;
        Screen(new Vector3(main.center.x, main.yMax - 0.055f, ShipPlan.ScreenZ + 0.004f), Quaternion.Euler(0f, 180f, 0f),
            new Vector2(main.width, 0.11f), _label.Texture, Color.white);
        Feed rear = AddFeed(ShipPlan.RearCamera, ShipPlan.RearCamera + new Vector3(0f, -1.2f, 6f), 320, 240, 0.15f, 75f);
        WallScreen(ShipPlan.RearScreen, rear.Texture, Color.white);
        Feed cabin = AddFeed(ShipPlan.CabinCamera, new Vector3(-0.6f, 1.2f, -3.6f), 120, 90, 0.25f, 80f);
        cabin.Texture.filterMode = FilterMode.Point;
        WallScreen(ShipPlan.CabinScreen, cabin.Texture, new Color(0.9f, 1f, 0.9f));
        _quota = new PixelText(84, 70);
        _deadline = new PixelText(84, 70);
        _static = new PixelText(84, 70);
        WallScreen(ShipPlan.QuotaScreen, _quota.Texture, Color.white);
        WallScreen(ShipPlan.DeadlineScreen, _deadline.Texture, Color.white);
        WallScreen(ShipPlan.StaticScreen, _static.Texture, Color.white);
        Feed door = AddFeed(ShipPlan.DoorCamera, ShipPlan.DoorLook, 200, 150, 0.2f, 75f);
        Screen(ShipPlan.DoorScreen, Quaternion.Euler(0f, 90f, 0f), new Vector2(0.42f, 0.4f), door.Texture, Color.white);
        _door = new PixelText(72, 36);
        _doorMaterial = Screen(ShipPlan.DoorDisplay, Quaternion.Euler(0f, 90f, 0f), new Vector2(0.4f, 0.2f), _door.Texture, Color.white);
        _terminal = new PixelText(132, 117);
        Screen(ShipPlan.TerminalScreen, Quaternion.Euler(0f, -90f, 0f), new Vector2(0.88f, 0.78f), _terminal.Texture, Color.white);
    }

    private bool _shown = true;

    private void Show(bool visible)
    {
        if (_ship && _shown != visible)
        {
            _shown = visible;
            foreach (GameObject item in _owned.Where(item => item && item.transform.parent == _ship))
            {
                item.SetActive(visible);
            }
        }
    }

    private void Texts(ScreenFrame frame)
    {
        ExpeditionSnapshot state = frame.State;
        bool briefing = frame.Expedition == ExpeditionPhase.Waiting || frame.Phase is ShipPhase.Descending or ShipPhase.Orbit;
        string moon = state.Moon ?? "Unknown";
        string time = state.Time ?? LethalRoute.TimeName(moon);
        string weather = DayClock.Name((Weather)state.Weather);
        if (briefing)
        {
            string head = frame.Phase == ShipPhase.Descending ? "LANDING ON:" : "ORBITING:";
            _moon.Draw(string.Join("\n", "", "", head, Wrap(LethalRoute.Base(moon).ToUpperInvariant(), 24), "", "TIME: " + time, "WEATHER: " + weather), Ink, Color.black);
            _mainMaterial.SetTexture("_EmissionMap", _moon.Texture);
        }
        else
        {
            _mainMaterial.SetTexture("_EmissionMap", _texture);
        }

        _label.Draw(briefing ? "" : "MONITORING: " + (state.MonitorName ?? "-"), new Color(0.2f, 0.9f, 1f), new Color(0f, 0.02f, 0.02f));
        _quota.Draw(string.Join("\n", "PROFIT", "QUOTA:", $"${state.Progress} / ${state.Quota}"), Ink, Navy);
        int left = Math.Max(1, state.Days - state.Day + 1);
        bool now = left == 1 && frame.Phase is ShipPhase.Closing or ShipPhase.Ascending or ShipPhase.Orbit &&
            frame.Expedition is ExpeditionPhase.Leaving or ExpeditionPhase.Over;
        _deadline.Draw(string.Join("\n", "DEADLINE:", now ? "NOW" : $"{left} {(left == 1 ? "DAY" : "DAYS")}"), Ink, Navy);
        _static.Draw(Mathf.Repeat(Time.time, 1.6f) < 0.8f ? "NO SIGNAL" : "", new Color(0.4f, 0.5f, 0.5f), new Color(0.02f, 0.03f, 0.03f));
        bool landed = frame.Phase is ShipPhase.Opening or ShipPhase.Open;
        Color amber = frame.DoorOpen || !landed ? new Color(1f, 0.55f, 0.1f) : new Color(1f, 0.15f, 0.1f);
        _door.Draw(string.Join("\n", "HYDRAULICS", landed ? Mathf.RoundToInt(frame.DoorPower * 100f) + "%" : "LOCKED"), amber, Color.black);
        _terminal.Draw(string.Join("\n", "CUSTARD OS", "", "CREDITS: $" + state.Credits, "", "TYPE \"HELP\"", "> _"), Ink,
            new Color(0.01f, 0.03f, 0.01f));
    }

    private static string Wrap(string text, int width)
    {
        if (text.Length <= width)
        {
            return text;
        }

        int cut = text.LastIndexOf(' ', width);
        return cut > 0 ? text[..cut] + "\n" + Wrap(text[(cut + 1)..], width) : text[..width] + "\n" + Wrap(text[width..], width);
    }

    private Feed AddFeed(Vector3 local, Vector3 look, int width, int height, float interval, float far)
    {
        var texture = new RenderTexture(width, height, 16) { name = "LethalFeed" };
        texture.Create();
        Camera camera = NewCamera("LethalFeedCamera", texture);
        camera.fieldOfView = 68f;
        camera.farClipPlane = far;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.02f, 0.03f, 0.04f);
        camera.cullingMask &= ~(1 << MarkerLayer);
        var feed = new Feed { Camera = camera, Texture = texture, Interval = interval, Local = local, Look = look, Next = Time.time + interval * _feeds.Count * 0.3f };
        _feeds.Add(feed);
        return feed;
    }

    private Camera NewCamera(string name, RenderTexture texture)
    {
        var holder = new GameObject(name);
        Object.DontDestroyOnLoad(holder);
        _owned.Add(holder);
        Camera camera = holder.AddComponent<Camera>();
        camera.enabled = false;
        camera.targetTexture = texture;
        camera.nearClipPlane = 0.08f;
        GameObject main = GameObject.Find("__Room/TrueCamera");
        Camera source = main ? main.GetComponent<Camera>() : null;
        camera.cullingMask = source ? source.cullingMask : ~0;
        return camera;
    }

    private void RenderFeed(Feed feed)
    {
        Vector3 eye = _ship.TransformPoint(feed.Local);
        Vector3 target = _ship.TransformPoint(feed.Look);
        feed.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, Vector3.up));
        Color ambient = RenderSettings.ambientLight;
        RenderSettings.ambientLight = new Color(0.2f, 0.21f, 0.2f);
        try
        {
            feed.Camera.Render();
        }
        catch (Exception)
        {
        }
        finally
        {
            RenderSettings.ambientLight = ambient;
        }
    }

    private Material WallScreen(Rect rect, Texture texture, Color tint) =>
        Screen(new Vector3(rect.center.x, rect.center.y, ShipPlan.ScreenZ), Quaternion.Euler(0f, 180f, 0f), rect.size, texture, tint);

    private Material Screen(Vector3 local, Quaternion rotation, Vector2 size, Texture texture, Color tint)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "LethalScreen";
        Object.Destroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(_ship, false);
        quad.transform.localPosition = local + rotation * Vector3.back * 0.002f;
        quad.transform.localRotation = rotation;
        quad.transform.localScale = new Vector3(size.x, size.y, 1f);
        _shader ??= Shader.Find("Standard");
        var material = new Material(_shader) { color = Color.black };
        material.SetFloat("_Glossiness", 0.25f);
        material.EnableKeyword("_EMISSION");
        if (texture)
        {
            material.SetTexture("_EmissionMap", texture);
            material.SetColor("_EmissionColor", tint * 1.1f);
        }
        else
        {
            material.SetColor("_EmissionColor", tint);
        }

        Renderer renderer = quad.GetComponent<Renderer>();
        renderer.material = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _owned.Add(quad);
        return material;
    }

    private static void Clear(RenderTexture texture, Color color)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = texture;
        GL.Clear(true, true, color);
        RenderTexture.active = previous;
    }

    private void RenderMap(PlayerNetworkController avatar, Transform ship, ScreenFrame frame)
    {
        Vector3 center = avatar.transform.position;
        _camera.orthographic = true;
        _camera.orthographicSize = 18f;
        _camera.nearClipPlane = 56.8f;
        _camera.farClipPlane = 120f;
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = new Color(0.01f, 0.04f, 0.02f);
        float yaw = ship.eulerAngles.y;
        Quaternion view = Quaternion.Euler(90f, yaw, 0f);
        _camera.transform.SetPositionAndRotation(center + Vector3.up * 60f, view);
        int mask = _camera.cullingMask;
        _camera.cullingMask = mask | (1 << MarkerLayer);
        int used = PlaceMarkers(avatar, frame, yaw);
        bool fog = RenderSettings.fog;
        Color ambient = RenderSettings.ambientLight;
        RenderSettings.fog = false;
        RenderSettings.ambientLight = new Color(0.25f, 0.55f, 0.32f);
        try
        {
            _camera.Render();
        }
        catch (Exception)
        {
        }
        finally
        {
            RenderSettings.fog = fog;
            RenderSettings.ambientLight = ambient;
            _camera.cullingMask = mask;
            for (int index = 0; index < used; index++)
            {
                _markers[index].Renderer.gameObject.SetActive(false);
            }
        }
    }

    private int PlaceMarkers(PlayerNetworkController focus, ScreenFrame frame, float yaw)
    {
        float top = focus.transform.position.y + 3.02f;
        int used = 0;
        Color blue = new(0.2f, 0.45f, 1f);
        foreach (PlayerNetworkController player in GameAccess.Players())
        {
            Vector3 position = player.transform.position;
            float facing = player.transform.eulerAngles.y;
            Vector3 forward = Quaternion.Euler(0f, facing, 0f) * Vector3.forward;
            Mark(ref used, position + forward * 2.6f, top, new Vector2(4.4f, 5.2f), facing, _cone ??= ConeTexture(), new Color(0.2f, 0.45f, 1f, 0.75f));
            Mark(ref used, position, top + 0.12f, Vector2.one * 1.5f, 0f, _circle ??= CircleTexture(), blue);
        }

        foreach (LootState item in frame.Loot ?? Enumerable.Empty<LootState>())
        {
            if (item.Banked || item.Carrier != LootItem.Nobody)
            {
                continue;
            }

            Mark(ref used, new Vector3(item.X, item.Y, item.Z), top + 0.04f, Vector2.one * 1.1f, yaw, _triangle ??= TriangleTexture(), new Color(0.75f, 1f, 0.15f));
        }

        foreach (MonsterInfo info in frame.State.Monsters ?? new List<MonsterInfo>())
        {
            if (frame.Bodies == null || !frame.Bodies.TryGetValue(info.Id, out Transform body) || !body)
            {
                continue;
            }

            float size = (CreatureKind)info.Type switch
            {
                CreatureKind.Leech => 0.9f,
                CreatureKind.Magpie => 1.1f,
                CreatureKind.Hound => 1.5f,
                CreatureKind.Rattler => 1.4f,
                CreatureKind.Watcher => 2.0f,
                CreatureKind.Sentinel => 2.0f,
                CreatureKind.Lurker => 2.3f,
                CreatureKind.Rammer => 2.6f,
                _ => 1.6f
            };
            Mark(ref used, body.position, top + 0.08f, Vector2.one * size, 0f, _circle ??= CircleTexture(), new Color(1f, 0.12f, 0.08f));
        }

        return used;
    }

    private void Mark(ref int used, Vector3 position, float height, Vector2 size, float yaw, Texture2D texture, Color color)
    {
        if (used >= _markers.Count)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(marker.GetComponent<Collider>());
            Object.DontDestroyOnLoad(marker);
            _owned.Add(marker);
            marker.layer = MarkerLayer;
            Renderer renderer = marker.GetComponent<Renderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var material = new Material(Sprite());
            renderer.material = material;
            marker.SetActive(false);
            _markers.Add((renderer, material));
        }

        (Renderer current, Material mat) = _markers[used++];
        mat.mainTexture = texture;
        mat.color = color;
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color);
        }

        current.transform.SetPositionAndRotation(new Vector3(position.x, height, position.z), Quaternion.Euler(90f, yaw, 0f));
        current.transform.localScale = new Vector3(size.x, size.y, 1f);
        current.gameObject.SetActive(true);
    }

    private Shader Sprite()
    {
        if (_sprite)
        {
            return _sprite;
        }

        foreach (string name in new[] { "Sprites/Default", "UI/Default", "Unlit/Transparent", "Legacy Shaders/Transparent/Diffuse", "Standard" })
        {
            _sprite = Shader.Find(name);
            if (_sprite)
            {
                break;
            }
        }

        return _sprite;
    }

    private static Texture2D NewTexture() =>
        new(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };

    private static Texture2D CircleTexture()
    {
        Texture2D texture = NewTexture();
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                float distance = new Vector2(x - 31.5f, y - 31.5f).magnitude;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(30f - distance)));
            }
        }

        texture.Apply();
        return texture;
    }

    private static Texture2D TriangleTexture()
    {
        Texture2D texture = NewTexture();
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                float half = (60f - y) * 0.55f;
                bool inside = y >= 4 && y <= 60 && Mathf.Abs(x - 31.5f) <= half;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, inside ? 1f : 0f));
            }
        }

        texture.Apply();
        return texture;
    }

    private static Texture2D ConeTexture()
    {
        Texture2D texture = NewTexture();
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                float dx = x - 31.5f;
                float dy = y;
                float angle = Mathf.Abs(Mathf.Atan2(dx, dy) * Mathf.Rad2Deg);
                float alpha = angle < 38f && dy < 63f ? Mathf.Clamp01(1f - dy / 64f) * 0.8f + 0.15f : 0f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        return texture;
    }
}
