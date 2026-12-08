using System.Reflection;
using Il2Cpp;
using Il2CppInterop.Runtime;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal enum ShipControl
{
    None,
    Lever,
    Door,
    DoorClose,
    Terminal,
    Teleporter,
    Inverse
}

internal sealed class LethalView
{
    internal const float PickRange = 2.8f;

    private readonly LethalMap _map = new();
    private readonly LethalAudio _audio = new();
    private readonly LethalSky _sky = new();
    private bool _noSprint;
    private readonly Dictionary<int, GameObject> _lootObjects = new();
    private readonly Dictionary<int, LootState> _loot = new();
    private readonly List<string> _feed = new();
    private readonly Action<LethalMessage> _send;
    private readonly ShipView _ship = new();
    private GameObject _custardSource;
    private PlayerNetworkController _avatar;
    private FPScontroller _speedController;
    private (float Walk, float Run, float Crouch) _speeds;
    private Camera _weaponCamera;
    private Vector3 _lastPosition;
    private float _nextNoise;
    private byte _lastPhase = 255;
    private int _placedRun = -1;
    private float _veilAt = -1f;
    private int _diedRun = -1;
    private float _fallGuardUntil;
    private FPScontroller _fallController;
    private (float Limit, float Multiplier) _fall;
    private Vector3 _lastAlive;
    private float _nextSpawn;
    private float _usedControlAt;
    private readonly CreatureLooks _creatures = new();
    private bool _creaturesWarned;
    private int _spawnRequests;
    private int _loggedRun = -1;
    private byte _loggedPhase = 255;
    private float _ownedWait = -1f;
    private string _mapScene;
    private bool _mapReady;
    private readonly LethalMonitor _monitor = new();
    private readonly List<(Light Light, float Born)> _flashes = new();
    private bool _inputEnabled = true;
    private PlayerNetworkController _inputAvatar;
    private readonly List<string> _terminal = new();
    private Camera _spectator;
    private int _watching;
    private Vector3 _spectatorPosition;
    private float _spectatorYaw;
    private float _spectatorPitch = 18f;
    private float _spectatorDistance = 3.4f;
    private Vector3 _spectatorPivot;
    private float _spectatorReach = -1f;
    private int _spectatorTarget = -1;
    private readonly RaycastHit[] _spectatorHits = new RaycastHit[16];
    private float _nextOcclusion;
    private object _microphone;
    private PropertyInfo _transmitting;
    private PropertyInfo _level;
    private bool _microphoneSearched;

    internal LethalView(Action<LethalMessage> send, bool weapons)
    {
        _send = send;
        Weapons = weapons;
        LethalArmory.Reset();
        LethalArmory.Free = weapons;
    }

    internal bool Weapons { get; }
    internal ExpeditionSnapshot State { get; private set; }
    internal float SnapshotAt { get; private set; }
    internal IReadOnlyList<string> Feed => _feed;
    internal IReadOnlyDictionary<int, LootState> Loot => _loot;
    internal LootState Focus { get; private set; }
    internal ShipControl Control { get; private set; }
    internal bool TerminalOpen { get; private set; }
    internal int TerminalFrame { get; private set; }
    internal string TerminalInput { get; set; } = "";
    internal IReadOnlyList<string> TerminalLines => _terminal;
    internal float Noise { get; private set; }
    internal float Stamina { get; private set; } = 1f;
    internal bool Exhausted { get; private set; }
    internal float Dread { get; private set; }
    private float _nextDread;
    private float _dreadTarget;
    internal float ScanUntil { get; private set; }
    internal int LocalId => GameAccess.LocalId;
    internal CrewState Me => State?.Crew.FirstOrDefault(member => member.Id == LocalId);
    internal bool Spectating => State != null && (ExpeditionPhase)State.Phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving &&
        Me is not { Alive: true };
    internal bool Locked => State != null && (ExpeditionPhase)State.Phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving &&
        (Me is { Alive: false } || _diedRun == State.RunId || Me == null && State.Crew.Count >= 4);

    internal Camera SpectatorCamera => _spectator && _spectator.enabled ? _spectator : null;
    internal string Watching => State?.Crew.FirstOrDefault(member => member.Id == _watching)?.Name;
    internal Vector3 Heli => State == null ? Vector3.zero : new Vector3(State.HeliX, State.HeliY, State.HeliZ);

    internal IEnumerable<LootState> Carried =>
        Me?.Carry.Select(id => _loot.GetValueOrDefault(id)).Where(item => item != null) ?? Enumerable.Empty<LootState>();

    internal float Weight => Carried.Sum(item => item.Weight);

    internal void Receive(LethalMessage message)
    {
        if (message.Kind == "term" && message.Text != null)
        {
            Print(message.Text);
            return;
        }

        if (message.Kind == "tp" && float.IsFinite(message.X) && float.IsFinite(message.Y) && float.IsFinite(message.Z))
        {
            PlayerNetworkController me = GameAccess.LocalAvatar();
            if (me)
            {
                _fallGuardUntil = Time.time + 3f;
                Teleport(me, new Vector3(message.X, message.Y, message.Z), null);
            }

            return;
        }

        if (message.Kind == "fx" && float.IsFinite(message.X) && float.IsFinite(message.Y) && float.IsFinite(message.Z))
        {
            Flash(new Vector3(message.X, message.Y, message.Z), message.Item == 1 ? new Color(1f, 0.2f, 0.1f) : new Color(0.3f, 0.65f, 1f));
            return;
        }

        if (message.Kind != "state" || message.State == null)
        {
            return;
        }

        ExpeditionSnapshot state = message.State;
        if (State != null && state.Session == State.Session && state.Sequence <= State.Sequence)
        {
            return;
        }

        foreach (string text in state.Events)
        {
            _feed.Add(text);
            if (_feed.Count > 6)
            {
                _feed.RemoveAt(0);
            }
        }

        if (state.Loot != null && (state.RunId != _loggedRun || state.Phase != _loggedPhase))
        {
            _loggedRun = state.RunId;
            _loggedPhase = state.Phase;
            MelonLogger.Msg($"Lethal Custard: day {state.Day}, run {state.RunId}, phase {(ExpeditionPhase)state.Phase}, loot {state.Loot.Count}, moon {state.Moon}.");
        }

        if (state.Loot != null)
        {
            _loot.Clear();
            foreach (LootState item in state.Loot)
            {
                _loot[item.Id] = item;
            }
        }

        State = state;
        SnapshotAt = Time.time;
        LethalArmory.Set(state.Arsenal != null && state.Arsenal.TryGetValue(LocalId, out List<string> owned) ? owned : null);
    }

    private void Flash(Vector3 point, Color color)
    {
        var holder = new GameObject("LethalTeleportFlash");
        holder.transform.position = point;
        Light light = holder.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = 6f;
        light.intensity = 6f;
        light.renderMode = LightRenderMode.ForcePixel;
        _flashes.Add((light, Time.time));
    }

    private void UpdateFlashes()
    {
        for (int index = _flashes.Count - 1; index >= 0; index--)
        {
            (Light light, float born) = _flashes[index];
            float age = Time.time - born;
            if (!light || age > 0.9f)
            {
                if (light)
                {
                    Object.Destroy(light.gameObject);
                }

                _flashes.RemoveAt(index);
                continue;
            }

            light.intensity = 6f * (1f - age / 0.9f);
        }
    }

    internal void Update()
    {
        Guard("veil", Veil);
        if (State == null || !OnHostMap)
        {
            return;
        }

        Guard("map", () =>
        {
            _map.ApplyNight();
            var stage = (ExpeditionPhase)State.Phase;
            bool outside = stage is ExpeditionPhase.Running or ExpeditionPhase.Leaving;
            float? minute = outside ? DayClock.MinuteLeft(State.TimeLeft) : null;
            _map.HoldNight(LethalMap.Darkness(State.Time ?? LethalRoute.TimeName(LethalMaps.SceneName), minute), outside ? (Weather)State.Weather : Weather.Clear);
        });
        var phase = (ExpeditionPhase)State.Phase;
        if (phase != (ExpeditionPhase)_lastPhase)
        {
            _lastPhase = (byte)phase;
            Guard("phase", () => Entered(phase));
        }

        Guard("ship", () => UpdateShip(phase));
        Guard("creatures", () => _creatures.Update(State));
        Guard("loot", UpdateLoot);
        UpdateSky(phase);
        Guard("occlusion", Unocclude);
        Guard("pulse", UpdatePulse);
        Guard("gear", UpdateGear);
        Guard("avatar", () => UpdateAvatar(phase));
        if (TerminalOpen)
        {
            Guard("terminal", Type);
        }

        if (Input.GetKeyDown(KeyCode.Q) && !TerminalOpen)
        {
            if (Time.time >= _nextScan)
            {
                _nextScan = Time.time + 1.5f;
                ScanUntil = Time.time + 4f;
                Pulse();
            }
        }

        Guard("audio", () => _audio.Update(this));
    }

    private readonly HashSet<string> _guardWarned = new();

    private void Guard(string part, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            if (_guardWarned.Add(part))
            {
                MelonLogger.Warning("Lethal Custard: " + part + " update failed: " + exception);
            }
        }
    }

    private bool OnHostMap
    {
        get
        {
            string scene = LethalMaps.SceneName;
            if (_mapScene != scene || !_mapReady)
            {
                bool ready = LethalMap.OnMap;
                if (_mapScene != scene || ready != _mapReady)
                {
                    MelonLogger.Msg($"Lethal Custard: scene {scene}, spawn markers {(ready ? "found" : "missing")}, host moon {State.Moon}.");
                }

                _mapScene = scene;
                _mapReady = ready;
            }

            return _mapReady && (string.IsNullOrEmpty(State.Moon) || State.Moon == scene);
        }
    }

    private void RequestSpawn()
    {
        if (Time.time < _nextSpawn)
        {
            return;
        }

        foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<RagdollController>()))
        {
            RagdollController ragdoll = found.TryCast<RagdollController>();
            if (ragdoll && ragdoll.HEPBEAEONFH && ragdoll.gameObject.activeInHierarchy)
            {
                _nextSpawn = Time.time + 6f;
                MelonLogger.Msg("Lethal Custard: respawning from the ragdoll.");
                ragdoll.IBDOAFPNPGJ();
                return;
            }
        }

        if (Object.FindObjectsOfType(Il2CppType.Of<PlayerNetworkController>())
            .Select(found => found.TryCast<PlayerNetworkController>())
            .Any(player => player && player.IsOwner))
        {
            if (_ownedWait < 0f)
            {
                _ownedWait = Time.time;
            }

            if (Time.time - _ownedWait < 10f)
            {
                _nextSpawn = Time.time + 2f;
                return;
            }
        }

        _ownedWait = -1f;

        _spawnRequests++;
        _nextSpawn = Time.time + Mathf.Min(30f, 8f * _spawnRequests);
        MelonLogger.Msg($"Lethal Custard: requesting a spawn ({_spawnRequests}).");
        Spawn("");
    }

    private void Veil()
    {
        string scene = LethalMaps.SceneName;
        if (State != null && !string.IsNullOrEmpty(State.Shift))
        {
            LethalVeil.Hold(scene, State.Shift, "DAY " + State.Day, LethalRoute.Base(State.Moon).ToUpperInvariant() + "  -  " + State.Shift);
            _veilAt = -1f;
            return;
        }

        if (LethalVeil.Abandoned(scene, State?.Time))
        {
            LethalVeil.Release();
            return;
        }

        if (State == null || !LethalVeil.Arrived(State.Time) || !OnHostMap || !GameAccess.LocalAvatar() ||
            (ExpeditionPhase)State.Phase != ExpeditionPhase.Waiting)
        {
            _veilAt = -1f;
            return;
        }

        if (_veilAt < 0f)
        {
            _veilAt = Time.unscaledTime + 1f;
        }
        else if (Time.unscaledTime >= _veilAt)
        {
            _veilAt = -1f;
            LethalVeil.Release();
        }
    }

    internal void LateUpdate()
    {
        UpdateSpectator();
    }

    internal void Leave()
    {
        if (_avatar)
        {
            TerminalOpen = false;
            SetInput(_avatar, true);
        }

        GuardFall(null, false);
        StopSwimming();
        _audio.Clear();
        _sky.Clear();
        RestoreSpeed();
        if (_weaponCamera)
        {
            _weaponCamera.enabled = true;
        }

        if (_spectator)
        {
            Object.Destroy(_spectator.gameObject);
        }

        foreach (GameObject item in _lootObjects.Values)
        {
            if (item)
            {
                Object.Destroy(item);
            }
        }

        _lootObjects.Clear();
        _creatures.Clear();
        _monitor.Dispose();
        foreach ((Light light, float _) in _flashes)
        {
            if (light)
            {
                Object.Destroy(light.gameObject);
            }
        }

        _flashes.Clear();
        LethalArmory.Reset();
        _ship.Clear();
        _map.RestoreNight();
        State = null;
    }

    private void Entered(ExpeditionPhase phase)
    {
        if (phase == ExpeditionPhase.Running)
        {
            _feed.Clear();
        }
    }

    internal ShipPhase ShipState => State == null ? ShipPhase.Gone : (ShipPhase)State.ShipPhase;

    internal float ShipClock => State == null ? 0f : State.ShipClock + (Time.time - SnapshotAt);

    private void UpdateShip(ExpeditionPhase phase)
    {
        Vector3? before = _ship.Root ? _ship.Root.position : null;
        _ship.Update(Heli, State.HeliYaw, ShipState, ShipClock, State.DoorOpen, State.Upgrades, !State.PowerOut);
        Carry(before);
        Camera view = ViewCamera();
        bool near = view && _ship.Root && Vector3.Distance(view.transform.position, _ship.Root.position) < 26f;
        _screens.Phase = ShipState;
        _screens.Expedition = phase;
        _screens.DoorOpen = State.DoorOpen;
        _screens.DoorPower = DoorPower;
        _screens.State = State;
        _screens.Loot = _loot.Values;
        _screens.Bodies = _creatures.Bodies;
        _monitor.Update(_ship.Root, _screens, _ship.Dropship && ShipState != ShipPhase.Gone && !State.PowerOut && (near || TerminalOpen));
        UpdateFlashes();
    }

    internal Texture MonitorTexture => _monitor.Texture;

    private readonly ScreenFrame _screens = new();

    internal float DoorPower => State == null ? 1f : ShipPlan.NextPower(State.DoorPower, State.DoorOpen, Time.time - SnapshotAt);

    private void Carry(Vector3? before)
    {
        PlayerNetworkController avatar = _avatar;
        if (before == null || !_ship.Dropship || !_ship.Root || !avatar || Me is not { Alive: true })
        {
            return;
        }

        Vector3 delta = _ship.Root.position - before.Value;
        if (delta.sqrMagnitude < 1e-8f || !ShipPlan.OnShip(avatar.transform.position, before.Value, State.HeliYaw))
        {
            return;
        }

        Physics.SyncTransforms();
        CharacterController body = GameAccess.Controller(avatar.GetComponent<FPScontroller>());
        if (body && body.enabled && delta.magnitude < 0.12f)
        {
            body.Move(delta);
            avatar.NONANCLLAIH = avatar.transform.position;
        }
        else
        {
            bool enabled = body && body.enabled;
            if (body)
            {
                body.enabled = false;
            }

            avatar.transform.position += delta;
            avatar.NONANCLLAIH = avatar.transform.position;
            if (body)
            {
                body.enabled = enabled;
            }
        }
    }

    internal LethalSky Sky => _sky;

    private float _nextScan;
    private GameObject _pulse;
    private Material _pulseMaterial;
    private float _pulseAt;
    private bool _ejecting;
    private Vector3 _ejectVelocity;
    private int _ejectRun = -1;
    private bool _ejectAlarm;
    private bool _ejectWind;

    internal float EjectClock => State == null || State.Eject < -50f || (ExpeditionPhase)State.Phase != ExpeditionPhase.Over ? float.NaN : State.Eject + (Time.time - SnapshotAt);

    private const float TankScale = 1.35f;
    private readonly Dictionary<int, GameObject> _tanks = new();
    private GameObject _tankTemplate;
    private float _nextGear;
    private float _nextTankTemplate;

    private void UpdateGear()
    {
        if (Time.time < _nextGear)
        {
            return;
        }

        _nextGear = Time.time + 0.5f;
        foreach (PlayerNetworkController player in GameAccess.Players())
        {
            bool wants = State.Arsenal != null && State.Arsenal.TryGetValue(player.OwnerId, out List<string> owned) && owned.Contains("tanks") &&
                GameAccess.Health(GameAccess.Damage(player)) > 0f;
            int key = player.GetInstanceID();
            GameObject worn = _tanks.TryGetValue(key, out GameObject known) && known ? known : null;
            if (!wants)
            {
                if (worn)
                {
                    Object.Destroy(worn);
                }

                _tanks.Remove(key);
                continue;
            }

            if (worn || !TankTemplate())
            {
                continue;
            }

            Transform spine = player.GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(node => node.name == "Bip001 Spine2" && UnderModel(node));
            GameObject copy = Object.Instantiate(_tankTemplate, spine ? spine : player.transform, false);
            copy.name = "LethalTanks";
            copy.SetActive(true);
            _tanks[key] = copy;
            if (spine)
            {
                Vector3 bone = spine.lossyScale;
                copy.transform.localPosition = new Vector3(0.026f, -0.0493f, -0.0081f);
                copy.transform.localRotation = new Quaternion(0.5532f, -0.3541f, -0.5755f, -0.4873f);
                copy.transform.localScale = new Vector3(TankScale / Mathf.Max(0.01f, Mathf.Abs(bone.x)), TankScale / Mathf.Max(0.01f, Mathf.Abs(bone.y)),
                    TankScale / Mathf.Max(0.01f, Mathf.Abs(bone.z)));
            }
            else
            {
                Vector3 scale = player.transform.lossyScale;
                copy.transform.localScale = new Vector3(TankScale / Mathf.Max(0.01f, scale.x), TankScale / Mathf.Max(0.01f, scale.y), TankScale / Mathf.Max(0.01f, scale.z));
                copy.transform.localPosition = new Vector3(0f, 1.29f, -0.13f);
                copy.transform.localRotation = Quaternion.identity;
            }

            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(true))
            {
                renderer.allowOcclusionWhenDynamic = false;
            }
        }
    }

    private static bool UnderModel(Transform node)
    {
        for (Transform current = node.parent; current; current = current.parent)
        {
            if (current.name == "PLAYER_MODEL")
            {
                return true;
            }
        }

        return false;
    }

    private bool TankTemplate()
    {
        if (_tankTemplate)
        {
            return true;
        }

        if (Time.time < _nextTankTemplate)
        {
            return false;
        }

        _nextTankTemplate = Time.time + 10f;
        if (!LethalProps.Has("Tanks"))
        {
            LethalProps.Refresh();
        }

        GameObject prop = LethalProps.Spawn("Tanks", null);
        if (!prop)
        {
            return false;
        }

        Object.DontDestroyOnLoad(prop);
        prop.SetActive(false);
        _tankTemplate = prop;
        return true;
    }

    private void Pulse()
    {
        Camera view = ViewCamera();
        Vector3 origin = view ? view.transform.position : Vector3.zero;
        if (!_pulse)
        {
            _pulse = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _pulse.name = "LethalScanPulse";
            Object.Destroy(_pulse.GetComponent<Collider>());
            Object.DontDestroyOnLoad(_pulse);
            _pulseMaterial = new Material(Shader.Find("Sprites/Default"));
            Renderer renderer = _pulse.GetComponent<Renderer>();
            renderer.sharedMaterial = _pulseMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        _pulse.transform.position = origin;
        _pulse.SetActive(true);
        _pulseAt = Time.time;
        PlayFlat("scan", 0.8f);
    }

    private void UpdatePulse()
    {
        if (!_pulse || !_pulse.activeSelf)
        {
            return;
        }

        float progress = (Time.time - _pulseAt) / 0.9f;
        if (progress >= 1f)
        {
            _pulse.SetActive(false);
            return;
        }

        float eased = 1f - (1f - progress) * (1f - progress);
        _pulse.transform.localScale = Vector3.one * (0.5f + eased * 60f);
        _pulseMaterial.color = new Color(0.35f, 0.85f, 1f, 0.22f * (1f - progress));
    }

    private static void PlayFlat(string clip, float volume)
    {
        AudioClip sound = LethalSynth.Get(clip);
        if (!sound)
        {
            return;
        }

        var holder = new GameObject("LethalOneShot");
        Object.DontDestroyOnLoad(holder);
        AudioSource source = holder.AddComponent<AudioSource>();
        LethalMixer.Route(source);
        source.spatialBlend = 0f;
        source.PlayOneShot(sound, volume);
        Object.Destroy(holder, sound.length + 0.5f);
    }

    private bool Ejecting(PlayerNetworkController avatar)
    {
        float clock = EjectClock;
        _ship.ForceOpen = clock is >= 0f and < 6f;
        if (clock > -3f && clock < 9f && _ejectRun != State.RunId)
        {
            _ejectRun = State.RunId;
            _ejectAlarm = false;
            _ejectWind = false;
        }

        if (clock > -2.6f && !_ejectAlarm && _ejectRun == State.RunId)
        {
            _ejectAlarm = true;
            PlayFlat("alarm", 0.7f);
        }

        if (clock >= 1f && !_ejectWind && _ejectRun == State.RunId)
        {
            _ejectWind = true;
            PlayFlat("wind", 1f);
        }

        CharacterController body = GameAccess.Controller(avatar.GetComponent<FPScontroller>());
        if (clock is >= 1f and < 5.5f && _ship.Dropship && _ship.Root)
        {
            if (!_ejecting)
            {
                _ejecting = true;
                _ejectVelocity = Vector3.zero;
            }

            _fallGuardUntil = Time.time + 3f;
            if (body && body.enabled)
            {
                body.enabled = false;
            }

            SetInput(avatar, false);
            Vector3 root = _ship.Root.position;
            Vector3 local = ShipPlan.Local(avatar.transform.position, root, State.HeliYaw);
            Vector3 gate = ShipPlan.World(new Vector3(0f, ShipPlan.Floor + 0.2f, 4.4f), root, State.HeliYaw);
            Vector3 back = _ship.Root.rotation * Vector3.forward;
            if (local.z < 3.9f)
            {
                _ejectVelocity = Vector3.MoveTowards(_ejectVelocity, (gate - avatar.transform.position).normalized * 9f, Time.deltaTime * 25f);
            }
            else
            {
                _ejectVelocity += (back * 6f + Vector3.down * 9f) * Time.deltaTime;
            }

            avatar.transform.position += _ejectVelocity * Time.deltaTime;
            avatar.transform.Rotate(Vector3.up, 140f * Time.deltaTime, Space.World);
            avatar.NONANCLLAIH = avatar.transform.position;
            return true;
        }

        if (_ejecting)
        {
            _ejecting = false;
            _fallGuardUntil = Time.time + 3f;
            if (body)
            {
                body.enabled = true;
            }

            if (_ship.Root)
            {
                Teleport(avatar, _ship.SeatWorld(Seat()), _ship.Root.rotation);
            }

            SetInput(avatar, true);
        }

        return false;
    }

    private void UpdateSky(ExpeditionPhase phase)
    {
        try
        {
            _sky.Update(State, phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving, ViewCamera(),
                id => _lootObjects.TryGetValue(id, out GameObject visual) && visual ? visual.transform.position : null);
        }
        catch (Exception exception)
        {
            if (!_skyWarned)
            {
                _skyWarned = true;
                MelonLogger.Warning("Lethal Custard: weather visuals failed: " + exception);
            }
        }
    }

    private bool _skyWarned;

    private void Unocclude()
    {
        if (Time.time < _nextOcclusion)
        {
            return;
        }

        _nextOcclusion = Time.time + 2f;
        foreach (PlayerNetworkController player in GameAccess.Players())
        {
            foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.allowOcclusionWhenDynamic)
                {
                    renderer.allowOcclusionWhenDynamic = false;
                }
            }
        }

        foreach (Transform body in _creatures.Bodies.Values.Where(body => body))
        {
            foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                renderer.allowOcclusionWhenDynamic = false;
            }
        }
    }

    private bool OnDeck(PlayerNetworkController avatar) => _ship.Dropship && _ship.Root &&
        ShipPlan.OnShip(avatar.transform.position, _ship.Root.position, State.HeliYaw);

    internal int Rescue { get; private set; } = -1;

    internal string RescueName => State?.Crew.FirstOrDefault(member => member.Id == Rescue)?.Name ?? "your crewmate";

    private int FindRescue(PlayerNetworkController avatar)
    {
        if (State?.Monsters == null)
        {
            return -1;
        }

        Camera view = ViewCamera();
        Vector3 eye = view ? view.transform.position : avatar.transform.position + Vector3.up * 1.6f;
        Vector3 forward = view ? view.transform.forward : avatar.transform.forward;
        foreach (MonsterInfo info in State.Monsters)
        {
            if (((CreatureFlags)info.Flags & CreatureFlags.Latched) == 0 || info.Latch < 0 || info.Latch == LocalId)
            {
                continue;
            }

            PlayerNetworkController victim = GameAccess.Players().FirstOrDefault(player => player.OwnerId == info.Latch);
            if (!victim)
            {
                continue;
            }

            Vector3 head = victim.transform.position + Vector3.up * 1.6f;
            if (Vector3.Distance(eye, head) < 2.6f && Vector3.Angle(forward, head - eye) < 40f)
            {
                return info.Latch;
            }
        }

        return -1;
    }

    internal bool Latched => State?.Monsters != null && State.Monsters.Any(info =>
        info.Latch == LocalId && ((CreatureFlags)info.Flags & CreatureFlags.Latched) != 0);

    internal IEnumerable<(MonsterInfo Info, Transform Body)> Creatures =>
        (State?.Monsters ?? new List<MonsterInfo>())
            .Select(info => (info, _creatures.Bodies.TryGetValue(info.Id, out Transform body) ? body : null))
            .Where(pair => pair.Item2);

    internal bool Winding
    {
        get
        {
            Camera view = ViewCamera();
            return view && Creatures.Any(pair => ((CreatureFlags)pair.Info.Flags & CreatureFlags.Winding) != 0 &&
                Vector3.Distance(pair.Body.position, view.transform.position) < 45f);
        }
    }

    internal bool MonitorLive => _monitor.Live;

    internal bool Installed(string upgrade) => State?.Upgrades != null && State.Upgrades.Contains(upgrade);

    private bool InShip(PlayerNetworkController avatar) => _ship.Root && (_ship.Dropship
        ? ShipPlan.InBay(avatar.transform.position, _ship.Root.position, State.HeliYaw)
        : Vector3.Distance(avatar.transform.position, Heli) < LethalHost.AboardRadius);

    private bool Orbiting(ExpeditionPhase phase) => phase == ExpeditionPhase.Waiting || phase == ExpeditionPhase.Over && ShipState == ShipPhase.Orbit;

    private void UpdateLoot()
    {
        var held = new Dictionary<int, Transform>();
        foreach (MonsterInfo info in State.Monsters ?? new List<MonsterInfo>())
        {
            if (info.Carry >= 0 && _creatures.Bodies.TryGetValue(info.Id, out Transform body) && body)
            {
                held[info.Carry] = body;
            }
        }

        foreach (int id in _lootObjects.Keys.ToList())
        {
            if (!_loot.TryGetValue(id, out LootState item) || item.Carrier != LootItem.Nobody && !held.ContainsKey(id))
            {
                if (_lootObjects[id])
                {
                    Object.Destroy(_lootObjects[id]);
                }

                _lootObjects.Remove(id);
            }
        }

        foreach (LootState item in _loot.Values)
        {
            Transform carrier = null;
            if (item.Carrier != LootItem.Nobody && !held.TryGetValue(item.Id, out carrier))
            {
                continue;
            }

            if (!_lootObjects.TryGetValue(item.Id, out GameObject visual) || !visual)
            {
                visual = LootVisuals.Create((LootKind)item.Kind, CustardSource());
                _lootObjects[item.Id] = visual;
            }

            Vector3 target = carrier ? carrier.position + Vector3.up * 0.75f * carrier.localScale.y : new Vector3(item.X, item.Y, item.Z);
            if ((visual.transform.position - target).sqrMagnitude > 0.0001f)
            {
                visual.transform.SetPositionAndRotation(target, Quaternion.Euler(0f, item.Id * 47f % 360f, 0f));
            }

            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 2.4f + item.Id);
            LootVisuals.Glint(visual, Time.time < ScanUntil ? 1.6f : pulse * 0.35f);
        }
    }

    private void UpdateAvatar(ExpeditionPhase phase)
    {
        PlayerNetworkController avatar = GameAccess.LocalAvatar();
        if (avatar != _avatar)
        {
            RestoreSpeed();
            _avatar = avatar;
            _lastPosition = avatar ? avatar.transform.position : Vector3.zero;
        }

        if (!avatar)
        {
            Focus = null;
            if (phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving && _placedRun == State.RunId && _diedRun != State.RunId)
            {
                _diedRun = State.RunId;
                _send(LethalMessage.Died(_lastAlive.x, _lastAlive.y, _lastAlive.z));
            }
            else if (phase == ExpeditionPhase.Waiting || phase == ExpeditionPhase.Running && Me is { Alive: true } && _placedRun != State.RunId)
            {
                RequestSpawn();
            }

            Control = ShipControl.None;
            TerminalOpen = false;
            return;
        }

        _spawnRequests = 0;
        _ownedWait = -1f;
        if (_diedRun != State.RunId)
        {
            _lastAlive = avatar.transform.position;
        }

        HideWeapons(avatar);
        bool orbiting = Orbiting(phase);
        if (Ejecting(avatar))
        {
            return;
        }

        if (orbiting && _ship.Root && !InShip(avatar))
        {
            _fallGuardUntil = Time.time + 3f;
            Teleport(avatar, _ship.Dropship ? _ship.SeatWorld(Math.Abs(LocalId) % 4) : Heli + Vector3.up * 0.2f, _ship.Root.rotation);
        }

        if (phase == ExpeditionPhase.Running && Me is { Alive: true } && _placedRun != State.RunId && _diedRun != State.RunId)
        {
            _placedRun = State.RunId;
            if (!InShip(avatar))
            {
                PlaceAtDropship(avatar);
            }
        }

        ShipPhase ship = ShipState;
        bool aboard = Me is { Alive: true } && _diedRun != State.RunId && OnDeck(avatar);
        if (aboard && ShipPlan.Moving(ship))
        {
            _fallGuardUntil = Time.time + 0.5f;
        }

        if (aboard && ship == ShipPhase.Ascending && ShipPlan.Height(ShipPhase.Ascending, ShipClock) > ShipPlan.PullInHeight && !InShip(avatar))
        {
            _fallGuardUntil = Time.time + 3f;
            Teleport(avatar, _ship.SeatWorld(Seat()), _ship.Root.rotation);
        }

        GuardFall(avatar, Time.time < _fallGuardUntil || orbiting);
        if (TerminalOpen && (!_ship.Root || Vector3.Distance(avatar.transform.position, _ship.Root.TransformPoint(ShipPlan.Console)) > 3.5f))
        {
            TerminalOpen = false;
        }

        SetInput(avatar, !TerminalOpen);
        Control =TerminalOpen ? ShipControl.None : FindControl(avatar);
        if (Input.GetKeyDown(KeyCode.E) && Control != ShipControl.None)
        {
            Use(Control);
            _usedControlAt = Time.time;
        }

        bool alive = Me is { Alive: true } && phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving;
        UpdateStamina(avatar, alive);
        Swim(avatar, alive);
        (float weather, bool noSprint) = alive ? _sky.Movement(State, avatar.transform.position, Weight) : (1f, false);
        _noSprint = noSprint;
        ApplySpeed(avatar, alive ? LethalCustard.Loot.SpeedFactor(Weight) * weather : 1f);
        UpdateDread(avatar, alive);
        if (!alive)
        {
            Focus = null;
            Noise = 0f;
            return;
        }

        Rescue = TerminalOpen ? -1 : FindRescue(avatar);
        if (Rescue >= 0 && Input.GetKeyDown(KeyCode.E))
        {
            _send(LethalMessage.Unlatch(Rescue));
            _usedControlAt = Time.time;
        }

        Focus = Control == ShipControl.None && !TerminalOpen && Rescue < 0 ? FindFocus(avatar) : null;
        if (Input.GetKeyDown(KeyCode.E) && Time.time - _usedControlAt > 0.2f && Focus != null && Me.Carry.Count < State.MaxCarry)
        {
            _send(LethalMessage.Pick(Focus.Id));
        }

        if (Input.GetKeyDown(KeyCode.G) && !TerminalOpen && Me.Carry.Count > 0)
        {
            Vector3 position = avatar.transform.position;
            _send(LethalMessage.Drop(position.x, position.y, position.z));
        }

        ReportNoise(avatar);
    }

    private ShipControl FindControl(PlayerNetworkController avatar)
    {
        if (!_ship.Dropship || !_ship.Root)
        {
            return ShipControl.None;
        }

        Camera view = ViewCamera();
        Vector3 eye = view ? view.transform.position : avatar.transform.position + Vector3.up * 1.6f;
        Vector3 forward = view ? view.transform.forward : avatar.transform.forward;
        ShipControl best = ShipControl.None;
        float bestAngle = 28f;
        foreach ((ShipControl control, Vector3 local) in new[]
        {
            (ShipControl.Lever, ShipPlan.Lever + Vector3.up * 0.25f),
            (ShipControl.Door, ShipPlan.DoorOpenButton),
            (ShipControl.DoorClose, ShipPlan.DoorCloseButton),
            (ShipControl.Terminal, ShipPlan.Console + Vector3.up * 0.4f),
            (ShipControl.Teleporter, ShipPlan.TeleportButton),
            (ShipControl.Inverse, ShipPlan.InverseButton)
        })
        {
            if (control == ShipControl.Teleporter && !Installed("teleporter") || control == ShipControl.Inverse && !Installed("inverse"))
            {
                continue;
            }

            Vector3 offset = _ship.Root.TransformPoint(local) - eye;
            float angle = Vector3.Angle(forward, offset);
            if (offset.magnitude < 2.4f && angle < bestAngle)
            {
                bestAngle = angle;
                best = control;
            }
        }

        return best;
    }

    private void Use(ShipControl control)
    {
        switch (control)
        {
            case ShipControl.Lever:
                _send(LethalMessage.Lever());
                break;
            case ShipControl.Door:
                _send(LethalMessage.Door(1));
                break;
            case ShipControl.DoorClose:
                _send(LethalMessage.Door(0));
                break;
            case ShipControl.Teleporter:
                _send(LethalMessage.Use("teleporter"));
                break;
            case ShipControl.Inverse:
                _send(LethalMessage.Use("inverse"));
                break;
            case ShipControl.Terminal:
                TerminalOpen = true;
                TerminalFrame = Time.frameCount;
                TerminalInput = "";
                if (_terminal.Count == 0)
                {
                    Print("NULLFRAME SHIP TERMINAL\nType HELP for commands.");
                }

                break;
        }
    }

    internal void Submit(string input)
    {
        string text = (input ?? "").Trim();
        TerminalInput = "";
        if (text.Length == 0)
        {
            return;
        }

        Print("> " + text);
        string lower = text.ToLowerInvariant();
        if (lower == "clear")
        {
            _terminal.Clear();
        }
        else
        {
            _send(LethalMessage.Command(text.Length > 120 ? text[..120] : text));
        }
    }

    internal void CloseTerminal() => TerminalOpen = false;

    internal Vector3? ControlPoint(ShipControl control) => _ship.Dropship && _ship.Root
        ? _ship.Root.TransformPoint(control switch
        {
            ShipControl.Lever => ShipPlan.Lever + Vector3.up * 0.55f,
            ShipControl.Door => ShipPlan.DoorOpenButton + Vector3.up * 0.25f,
            ShipControl.DoorClose => ShipPlan.DoorCloseButton + Vector3.up * 0.25f,
            ShipControl.Teleporter => ShipPlan.TeleportButton + Vector3.up * 0.42f,
            ShipControl.Inverse => ShipPlan.InverseButton + Vector3.up * 0.42f,
            _ => ShipPlan.Console + Vector3.up * 0.9f
        })
        : null;

    private void Type()
    {
        if (Time.frameCount == TerminalFrame)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab))
        {
            CloseTerminal();
            return;
        }

        foreach (char letter in Input.inputString ?? "")
        {
            if (letter == '\b')
            {
                if (TerminalInput.Length > 0)
                {
                    TerminalInput = TerminalInput[..^1];
                }
            }
            else if (letter is '\n' or '\r')
            {
                Submit(TerminalInput);
            }
            else if (!char.IsControl(letter) && TerminalInput.Length < 120)
            {
                TerminalInput += letter;
            }
        }
    }

    private void Print(string text)
    {
        foreach (string line in text.Split('\n'))
        {
            _terminal.Add(line);
        }

        while (_terminal.Count > 16)
        {
            _terminal.RemoveAt(0);
        }
    }

    private void SetInput(PlayerNetworkController avatar, bool enabled)
    {
        if (_inputEnabled == enabled && _inputAvatar == avatar)
        {
            return;
        }

        _inputEnabled = enabled;
        _inputAvatar = avatar;
        Behaviour input = avatar.GetComponent(Il2CppType.Of<FPSinput>())?.TryCast<Behaviour>();
        if (input)
        {
            input.enabled = enabled;
        }

        foreach (Component found in avatar.GetComponentsInChildren(Il2CppType.Of<FPSMouseLook>(), true))
        {
            Behaviour look = found.TryCast<Behaviour>();
            if (look)
            {
                look.enabled = enabled;
            }
        }

        Cursor.lockState = enabled ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !enabled;
    }

    private static void Spawn(string team)
    {
        RoomMultiplayerMenu menu = RoomMultiplayerMenu.KDJGMPKBLCC;
        if (menu)
        {
            menu.PGFALJHGEJN(team);
        }
    }

    private LootState FindFocus(PlayerNetworkController avatar)
    {
        Camera view = ViewCamera();
        Vector3 eye = view ? view.transform.position : avatar.transform.position + Vector3.up * 1.6f;
        Vector3 forward = view ? view.transform.forward : avatar.transform.forward;
        LootState best = null;
        float bestScore = float.MaxValue;
        foreach (LootState item in _loot.Values)
        {
            if (item.Carrier != LootItem.Nobody)
            {
                continue;
            }

            Vector3 offset = new Vector3(item.X, item.Y + 0.15f, item.Z) - eye;
            float distance = offset.magnitude;
            if (distance > PickRange + 1.2f)
            {
                continue;
            }

            float angle = Vector3.Angle(forward, offset);
            if (angle > 32f)
            {
                continue;
            }

            float score = angle + distance * 6f;
            if (score < bestScore)
            {
                bestScore = score;
                best = item;
            }
        }

        return best;
    }

    private void ReportNoise(PlayerNetworkController avatar)
    {
        if (Time.time < _nextNoise)
        {
            return;
        }

        float interval = 0.25f;
        _nextNoise = Time.time + interval;
        Vector3 position = avatar.transform.position;
        Vector3 moved = position - _lastPosition;
        _lastPosition = position;
        float speed = new Vector2(moved.x, moved.z).magnitude / interval;
        float radius = 0f;
        if (speed > 0.6f && speed < 40f)
        {
            float walk = Mathf.Max(1f, _speeds.Walk > 0f ? _speeds.Walk : 5f);
            radius = LethalCustard.Loot.NoiseRadius(Weight, speed > walk * 1.25f, speed < walk * 0.6f);
        }

        float voice = VoiceLevel();
        if (voice > 0f)
        {
            radius = Mathf.Max(radius, 10f + voice * 26f);
        }

        Noise = Mathf.Lerp(Noise, radius, 0.5f);
        if (radius > 0.5f)
        {
            _send(LethalMessage.Noise(position.x, position.y, position.z, radius));
        }
    }

    private float VoiceLevel()
    {
        if (!_microphoneSearched)
        {
            _microphoneSearched = true;
            try
            {
                MelonBase voice = MelonBase.RegisteredMelons.FirstOrDefault(melon => melon.Info.Name == "VoiceChat");
                FieldInfo field = voice?.GetType().GetField("_microphone", BindingFlags.Instance | BindingFlags.NonPublic);
                _microphone = field?.GetValue(voice);
                _transmitting = _microphone?.GetType().GetProperty("Transmitting", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                _level = _microphone?.GetType().GetProperty("Level", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            }
            catch (Exception)
            {
                _microphone = null;
            }
        }

        try
        {
            if (_microphone == null || _transmitting?.GetValue(_microphone) is not true)
            {
                return 0f;
            }

            return Mathf.Clamp01(_level?.GetValue(_microphone) is float level ? level : 0.5f);
        }
        catch (Exception)
        {
            return 0f;
        }
    }

    private int Seat() => Math.Max(0, State.Crew.FindIndex(member => member.Id == LocalId));

    private void PlaceAtDropship(PlayerNetworkController avatar)
    {
        int index = Seat();
        if (_ship.Dropship && _ship.Root)
        {
            Teleport(avatar, _ship.SeatWorld(index), _ship.Root.rotation);
            return;
        }

        float angle = State.HeliYaw * Mathf.Deg2Rad + Mathf.PI + (index - 1.5f) * 0.35f;
        Vector3 spot = Heli + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 5.5f;
        LethalMap.Snap(spot, 4f, out spot);
        Vector3 look = spot - Heli;
        look.y = 0f;
        Teleport(avatar, spot + Vector3.up * 0.1f, look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look.normalized) : null);
    }

    private void GuardFall(PlayerNetworkController avatar, bool guard)
    {
        FPScontroller controller = avatar ? avatar.GetComponent<FPScontroller>() : null;
        if (_fallController && (_fallController != controller || !guard))
        {
            if (_fallController.EILIILEFJED is { } previous)
            {
                previous.fallLimit = _fall.Limit;
                previous.fallDamageMultiplier = _fall.Multiplier;
            }

            _fallController = null;
        }

        if (!guard || !controller || _fallController == controller || controller.EILIILEFJED is not { } fall)
        {
            return;
        }

        _fallController = controller;
        _fall = (fall.fallLimit, fall.fallDamageMultiplier);
        fall.fallLimit = 100000f;
        fall.fallDamageMultiplier = 0f;
    }

    private static void Teleport(PlayerNetworkController avatar, Vector3 position, Quaternion? rotation)
    {
        FPScontroller controller = avatar.GetComponent<FPScontroller>();
        CharacterController body = GameAccess.Controller(controller);
        bool enabled = body && body.enabled;
        if (body)
        {
            body.enabled = false;
        }

        avatar.transform.position = position;
        if (rotation != null)
        {
            avatar.transform.rotation = rotation.Value;
        }

        avatar.NONANCLLAIH = avatar.transform.position;
        if (body)
        {
            body.enabled = enabled;
        }

        if (controller && controller.JJCOFCDEKPA != null)
        {
            controller.MNJPILLMGBL = Vector3.zero;
            controller.JJCOFCDEKPA.velocity = Vector3.zero;
        }
    }

    private void ApplySpeed(PlayerNetworkController avatar, float factor)
    {
        FPScontroller controller = avatar.GetComponent<FPScontroller>();
        if (!controller || controller.JJCOFCDEKPA == null)
        {
            return;
        }

        var movement = controller.JJCOFCDEKPA;
        if (_speedController != controller)
        {
            RestoreSpeed();
            _speedController = controller;
            _speeds = (movement.WalkSpeedNow, movement.RunSpeedNow, movement.CrouchSpeedNow);
        }

        movement.WalkSpeedNow = _speeds.Walk * factor;
        movement.RunSpeedNow = (Exhausted || _noSprint ? _speeds.Walk : _speeds.Run) * factor;
        movement.CrouchSpeedNow = _speeds.Crouch * factor;
    }

    private void UpdateStamina(PlayerNetworkController avatar, bool alive)
    {
        if (!alive)
        {
            Stamina = 1f;
            Exhausted = false;
            return;
        }

        FPScontroller controller = avatar.GetComponent<FPScontroller>();
        Vector3 velocity = controller && controller.JJCOFCDEKPA != null ? controller.JJCOFCDEKPA.velocity : Vector3.zero;
        float speed = new Vector2(velocity.x, velocity.z).magnitude;
        float walk = Mathf.Max(1f, _speeds.Walk > 0f ? _speeds.Walk : 5f) * LethalCustard.Loot.SpeedFactor(Weight);
        bool sprinting = !Exhausted && speed > walk * 1.15f;
        if (sprinting)
        {
            Stamina = Mathf.Max(0f, Stamina - LethalCustard.Loot.StaminaDrain(Weight) * Time.deltaTime);
            if (Stamina <= 0f)
            {
                Exhausted = true;
            }
        }
        else
        {
            Stamina = Mathf.Min(1f, Stamina + Time.deltaTime / LethalCustard.Loot.RecoverSeconds);
            if (Exhausted && Stamina >= LethalCustard.Loot.RecoverThreshold)
            {
                Exhausted = false;
            }
        }
    }

    private void UpdateDread(PlayerNetworkController avatar, bool alive)
    {
        if (Time.time < _nextDread)
        {
            Dread = Mathf.MoveTowards(Dread, _dreadTarget, Time.deltaTime * 1.5f);
            return;
        }

        _nextDread = Time.time + 0.2f;
        float target = 0f;
        if (alive)
        {
            Vector3 position = avatar.transform.position;
            foreach (Object found in Object.FindObjectsOfType(Il2CppType.Of<Bot>()))
            {
                Bot bot = found.TryCast<Bot>();
                if (!bot || bot.MKIONEGFBAH <= 0f)
                {
                    continue;
                }

                float distance = Vector3.Distance(bot.transform.position, position);
                target = Mathf.Max(target, Mathf.Clamp01(1f - (distance - 3f) / 13f));
            }
        }

        _dreadTarget = target;
        Dread = Mathf.MoveTowards(Dread, target, Time.deltaTime * 1.5f);
    }

    private FPScontroller _swimController;
    private (float Gravity, float Fall) _swimSaved;

    private void Swim(PlayerNetworkController avatar, bool alive)
    {
        FPScontroller controller = avatar.GetComponent<FPScontroller>();
        var movement = controller ? controller.JJCOFCDEKPA : null;
        float water = State.Water;
        float depth = water - avatar.transform.position.y;
        bool flooded = alive && movement != null && (Weather)State.Weather == Weather.Flooded && water > -9000f;
        bool deep = flooded && depth > 1.3f && !OnDeck(avatar);
        bool climb = flooded && depth > 0f && Input.GetKey(KeyCode.Space) && !TerminalOpen;
        if (!deep)
        {
            StopSwimming();
            if (climb)
            {
                Board(avatar);
            }

            return;
        }

        if (_swimController != controller)
        {
            StopSwimming();
            _swimController = controller;
            _swimSaved = (movement.gravityNow, movement.maxFallSpeedNow);
        }

        movement.gravityNow = 4f;
        movement.maxFallSpeedNow = 1.3f;
        controller.EBEKIBCCEDB = 0f;
        _fallGuardUntil = Time.time + 1f;
        if (!climb)
        {
            return;
        }

        Vector3 velocity = movement.velocity;
        velocity.y = depth > 1.5f ? 2.6f : Mathf.Max(velocity.y, 0f);
        movement.velocity = velocity;
        Board(avatar);
    }

    // Climbing out of flood water onto the floating ship. The reach covers the whole deck and its ramps and ladders
    // (the side ladders stick out to 6.2 m, past the old 5.4 m limit), and it also works from shallow water, where
    // the player is not swimming but the raised ramp is too high to step onto.
    private void Board(PlayerNetworkController avatar)
    {
        if (!_ship.Dropship || !_ship.Root || OnDeck(avatar))
        {
            return;
        }

        Vector3 root = _ship.Root.position;
        Vector3 local = ShipPlan.Local(avatar.transform.position, root, State.HeliYaw);
        float below = root.y + ShipPlan.Floor - avatar.transform.position.y;
        if (Mathf.Abs(local.x) > 6.9f || local.z is < -7f or > 8.6f || below is < 0.7f or > 2.6f)
        {
            return;
        }

        var spot = new Vector3(Mathf.Clamp(local.x, -4.3f, 4.3f), ShipPlan.Floor + 0.05f, Mathf.Clamp(local.z, -5.9f, 5.9f));
        if (ShipPlan.InHull(spot))
        {
            spot = ShipPlan.OutOfHull(spot);
            spot.y = ShipPlan.Floor + 0.05f;
        }

        _fallGuardUntil = Time.time + 2f;
        Teleport(avatar, ShipPlan.World(spot, root, State.HeliYaw), null);
    }

    private void StopSwimming()
    {
        if (_swimController && _swimController.JJCOFCDEKPA != null)
        {
            _swimController.JJCOFCDEKPA.gravityNow = _swimSaved.Gravity;
            _swimController.JJCOFCDEKPA.maxFallSpeedNow = _swimSaved.Fall;
        }

        _swimController = null;
    }

    private void RestoreSpeed()
    {
        if (_speedController && _speedController.JJCOFCDEKPA != null)
        {
            var movement = _speedController.JJCOFCDEKPA;
            movement.WalkSpeedNow = _speeds.Walk;
            movement.RunSpeedNow = _speeds.Run;
            movement.CrouchSpeedNow = _speeds.Crouch;
        }

        _speedController = null;
    }

    private void HideWeapons(PlayerNetworkController avatar)
    {
        if (Weapons)
        {
            return;
        }

        LethalArmory.Apply(avatar);
        if (!_weaponCamera)
        {
            GameObject found = GameObject.Find("__Room/TrueCamera/TrueWeaponCamera");
            _weaponCamera = found ? found.GetComponent<Camera>() : null;
        }

        bool show = LethalArmory.HasAny && LethalArmory.Allows(LethalArmory.Current(avatar));
        if (_weaponCamera && _weaponCamera.enabled != show)
        {
            _weaponCamera.enabled = show;
        }
    }

    private void UpdateSpectator()
    {
        bool active = Spectating && State.Crew.Any(member => member.Alive);
        if (active && !_spectator)
        {
            var holder = new GameObject("LethalSpectatorCamera");
            Object.DontDestroyOnLoad(holder);
            _spectator = holder.AddComponent<Camera>();
            GameObject main = GameObject.Find("__Room/TrueCamera");
            Camera source = main ? main.GetComponent<Camera>() : null;
            if (source)
            {
                _spectator.cullingMask = source.cullingMask;
                _spectator.depth = source.depth + 5f;
                _spectator.fieldOfView = source.fieldOfView;
            }

            _spectator.nearClipPlane = 0.05f;
            _spectator.farClipPlane = 120f;
            _spectator.clearFlags = CameraClearFlags.SolidColor;
            _spectator.backgroundColor = Color.black;
            _spectator.enabled = false;
        }

        if (_spectator && _spectator.enabled != active)
        {
            _spectator.enabled = active;
        }

        if (!active)
        {
            _spectatorReach = -1f;
            return;
        }

        List<CrewState> alive = State.Crew.Where(member => member.Alive).ToList();
        if (Input.GetMouseButtonDown(0) || alive.All(member => member.Id != _watching))
        {
            int current = alive.FindIndex(member => member.Id == _watching);
            _watching = alive[(current + 1) % alive.Count].Id;
        }

        PlayerNetworkController target = GameAccess.Avatar(_watching);
        if (!target)
        {
            return;
        }

        _spectatorYaw += Input.GetAxis("Mouse X") * 3f;
        _spectatorPitch = Mathf.Clamp(_spectatorPitch - Input.GetAxis("Mouse Y") * 3f, -80f, 85f);
        _spectatorDistance = Mathf.Clamp(_spectatorDistance - Input.GetAxis("Mouse ScrollWheel") * 4f, 1.2f, 9f);
        // Only the followed point and the boom length are smoothed; rotation follows the mouse directly. Smoothing
        // the whole camera position made the orbit lag behind the mouse and catch up in jerks, and the collision
        // cast hit the watched player's own hitboxes, creatures and loot, so the boom length jumped every frame.
        Vector3 head = target.transform.position + Vector3.up * 1.6f;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        bool snap = _spectatorTarget != _watching || _spectatorReach < 0f || (head - _spectatorPivot).sqrMagnitude > 25f;
        _spectatorTarget = _watching;
        _spectatorPivot = snap ? head : Vector3.Lerp(_spectatorPivot, head, 1f - Mathf.Exp(-dt * 18f));
        Quaternion look = Quaternion.Euler(_spectatorPitch, _spectatorYaw, 0f);
        Vector3 back = look * Vector3.back;
        float reach = SpectatorReach(_spectatorPivot, back, _spectatorDistance);
        _spectatorReach = snap || reach < _spectatorReach ? reach : Mathf.Lerp(_spectatorReach, reach, 1f - Mathf.Exp(-dt * 5f));
        _spectatorPosition = _spectatorPivot + back * _spectatorReach;
        _spectator.transform.SetPositionAndRotation(_spectatorPosition, look);
    }

    private float SpectatorReach(Vector3 pivot, Vector3 back, float distance)
    {
        int count = Physics.SphereCastNonAlloc(pivot, 0.2f, back, _spectatorHits, distance, -1, QueryTriggerInteraction.Ignore);
        float reach = distance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _spectatorHits[i];
            Collider collider = hit.collider;
            if (!collider || hit.distance <= 0f || hit.distance >= reach || !BlocksSpectator(collider))
            {
                continue;
            }

            reach = hit.distance;
        }

        return Mathf.Max(0.3f, reach - 0.1f);
    }

    private static bool BlocksSpectator(Collider collider)
    {
        if (collider.attachedRigidbody || collider.TryCast<CharacterController>())
        {
            return false;
        }

        Transform node = collider.transform;
        for (int depth = 0; node && depth < 10; depth++, node = node.parent)
        {
            if (node.GetComponent(Il2CppType.Of<PlayerNetworkController>()))
            {
                return false;
            }
        }

        return true;
    }

    internal Camera ViewCamera()
    {
        if (SpectatorCamera is { } spectator)
        {
            return spectator;
        }

        GameObject found = GameObject.Find("__Room/TrueCamera");
        Camera camera = found ? found.GetComponent<Camera>() : null;
        return camera && camera.isActiveAndEnabled ? camera : Camera.main;
    }

    private GameObject CustardSource()
    {
        if (_custardSource)
        {
            return _custardSource;
        }

        foreach (Object found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<GameObject>()))
        {
            GameObject candidate = found.TryCast<GameObject>();
            if (candidate && candidate.name == "Custard" && !candidate.scene.IsValid())
            {
                _custardSource = candidate;
                break;
            }
        }

        return _custardSource;
    }
}
