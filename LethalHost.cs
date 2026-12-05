using Il2Cpp;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using UnityEngine;

namespace LethalCustard;

internal sealed class LethalHost
{
    internal const float AboardRadius = 7f;
    internal const float PickRange = 3.6f;
    private const float ControlRange = 3f;
    private const float ResultTime = 9f;
    private const float NoiseMemory = 0.6f;

    private readonly LethalSettings _settings;
    private readonly LethalMonsters _monsters;
    private readonly LethalCampaign _campaign;
    private readonly List<NoiseEvent> _noises = new();
    private readonly List<string> _events = new();
    private readonly Dictionary<int, Vector3> _lastPositions = new();
    private readonly Dictionary<int, string> _names = new();
    private readonly Dictionary<int, float> _buryAt = new();
    private readonly System.Random _random;
    private readonly LethalHazards _hazards;
    private Weather _nextWeather;
    private bool _warned;
    private LethalGame _game;
    private List<(int Id, string Name)> _humans = new();
    private Vector3 _heli;
    private float _heliYaw;
    private float _ground;
    private float _ejectAt = -1f;
    private bool _placed;
    private float _begunAt;
    private float _takeoffAt = -1f;
    private float _leftAt = -1f;
    private bool _dropship;
    private bool _flew;
    private bool _door;
    private float _doorPower = 1f;
    private DayOutcome _outcome;
    private float _resultUntil = -1f;
    private float _nextBroadcast;
    private int _sequence;
    private readonly int _session = Environment.TickCount ^ Guid.NewGuid().GetHashCode();
    private int _lootVersion;
    private int _sentLootVersion = -1;
    private bool _dirty;
    private int _broadcasts;
    private float _lastBroadcast;
    private int _runId;
    private string _scene;
    private int _monitor = -1;
    private bool _mapView = true;
    private float _teleportReady;
    private float _inverseReady;
    private float _inverseAt = -1f;
    private string _routing;
    private string _shiftScene;
    private string _shiftTime;
    private string _time;
    private float _shiftAt = -1f;

    internal LethalHost(LethalSettings settings)
    {
        _settings = settings;
        _random = new System.Random(Environment.TickCount);
        _hazards = new LethalHazards(_random);
        _nextWeather = DayClock.Roll(_random);
        _time = LethalRoute.Times[_random.Next(LethalRoute.Times.Length)];
        _monsters = new LethalMonsters(Environment.TickCount ^ 0x4C43);
        _campaign = LethalRoute.Take() ?? new LethalCampaign(settings.Quota);
        _game = new LethalGame(settings.Rules, Environment.TickCount);
    }

    internal void Receive(int id, LethalMessage message)
    {
        switch (message.Kind)
        {
            case "noise" when float.IsFinite(message.Radius) && float.IsFinite(message.X) && float.IsFinite(message.Y) && float.IsFinite(message.Z):
                if (_game.Member(id) is { Alive: true })
                {
                    _noises.Add(new NoiseEvent(id, new Vector3(message.X, message.Y, message.Z), Mathf.Clamp(message.Radius, 0f, 60f), Time.time));
                }

                break;
            case "pick":
                Pick(id, message.Item);
                break;
            case "drop":
                Drop(id);
                break;
            case "died" when float.IsFinite(message.X) && float.IsFinite(message.Y) && float.IsFinite(message.Z) &&
                _game.Phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving && _game.Member(id) is { Alive: true }:
                Vector3 last = _lastPositions.TryGetValue(id, out Vector3 known) ? known : new Vector3(message.X, message.Y, message.Z);
                _game.Kill(id, last.x, last.y + 0.3f, last.z);
                _lootVersion++;
                Say(_game.Member(id).Name + " is down.");
                break;
            case "lever":
                Lever(id);
                break;
            case "door":
                Door(id, message.Item);
                break;
            case "use" when message.Text == "teleporter":
                UseTeleporter(id);
                break;
            case "use" when message.Text == "inverse":
                UseInverse(id);
                break;
            case "use" when message.Text == "unlatch":
                Unlatch(id, message.Item);
                break;
            case "cmd" when message.Text is { Length: > 0 and <= 120 }:
                LethalChannel.ToClient(GameAccess.Network, LethalMessage.Terminal(Terminal(id, message.Text)), id);
                break;
        }
    }

    internal void Stop()
    {
        _monsters.Clear();
    }

    internal void Update(NetworkManager manager)
    {
        if (!manager || !manager.ServerManager.Started)
        {
            return;
        }

        _humans = Humans(manager).ToList();
        _noises.RemoveAll(noise => Time.time - noise.Time > NoiseMemory);
        string scene = LethalMaps.SceneName;
        if (_scene != scene)
        {
            if (_scene != null)
            {
                _monsters.Clear();
                _game = new LethalGame(_settings.Rules, _random.Next());
                _placed = false;
                _routing = null;
                LethalRoute.Take();
                _lootVersion++;
                _dirty = true;
            }

            _scene = scene;
        }

        PassTime();
        if (!_placed && LethalMap.Playable)
        {
            _placed = true;
            (_heli, _heliYaw) = LethalMap.LandingSpot(_random);
            _ground = _heli.y;
            LethalProps.Refresh();
            _dropship = LethalProps.Has("Dropship");
            _dirty = true;
        }

        switch (_game.Phase)
        {
            case ExpeditionPhase.Running:
                Run();
                break;
            case ExpeditionPhase.Leaving:
                Takeoff();
                break;
            case ExpeditionPhase.Over:
                Results();
                break;
        }

        if (_dirty && Time.time - _lastBroadcast >= 0.12f || Time.time >= _nextBroadcast)
        {
            Broadcast(manager);
        }
    }

    private bool Inside(int id)
    {
        PlayerNetworkController avatar = GameAccess.Avatar(id);
        if (!avatar)
        {
            return false;
        }

        ShipPhase phase = ShipNow(out float clock);
        Vector3 root = ShipPlan.Root(_heli, phase, clock);
        return _dropship ? ShipPlan.InBay(avatar.transform.position, root, _heliYaw) : Vector3.Distance(avatar.transform.position, _heli) < AboardRadius;
    }

    private bool Near(int id, Vector3 local, float range = ControlRange)
    {
        PlayerNetworkController avatar = GameAccess.Avatar(id);
        if (!avatar || !_dropship)
        {
            return Inside(id);
        }

        ShipPhase phase = ShipNow(out float clock);
        Vector3 point = ShipPlan.World(local, ShipPlan.Root(_heli, phase, clock), _heliYaw);
        return Vector3.Distance(avatar.transform.position + Vector3.up, point) < range;
    }

    private void Lever(int id)
    {
        if (!_placed || !Near(id, ShipPlan.Lever))
        {
            return;
        }

        if (_game.Phase == ExpeditionPhase.Waiting && _humans.Count > 0 && _shiftScene == null && _shiftTime == null)
        {
            Begin();
        }
        else if (_game.Phase == ExpeditionPhase.Running && Landed && _game.Member(id) is { Alive: true })
        {
            _game.Leave();
            StartTakeoff(Name(id) + " pulled the lever. Lifting off!");
        }
    }

    private void Door(int id, int want)
    {
        if (!DoorUsable)
        {
            return;
        }

        Vector3 button = want == 0 ? ShipPlan.DoorCloseButton : ShipPlan.DoorOpenButton;
        if (!Near(id, button, ControlRange + 2.5f))
        {
            return;
        }

        string result = SetDoor(want < 0 ? !_door : want != 0);
        if (result == ShipPlan.Recharging)
        {
            Say(result);
        }

        _dirty = true;
    }

    private bool DoorUsable => _game.Phase == ExpeditionPhase.Running && ShipNow(out _) is ShipPhase.Descending or ShipPhase.Opening or ShipPhase.Open;

    private string SetDoor(bool open)
    {
        if (open == _door)
        {
            return open ? "The door is already open." : "The door is already locked.";
        }

        if (!open && _doorPower <= 0.02f)
        {
            return ShipPlan.Recharging;
        }

        _door = open;
        _dirty = true;
        return open ? "Door opened." : "Door locked.";
    }

    private bool Landed => _game.Phase == ExpeditionPhase.Running && Time.time - _begunAt >= ShipPlan.DescentTime + ShipPlan.OpenTime;

    private string Name(int id) => _game.Member(id)?.Name ?? _names.GetValueOrDefault(id) ?? "Someone";

    private void Begin()
    {
        _takeoffAt = -1f;
        _resultUntil = -1f;
        _lastPositions.Clear();
        _runId++;
        _begunAt = Time.time;
        _flew = false;
        _door = false;
        _doorPower = 1f;
        _leftAt = -1f;
        _game = new LethalGame(_settings.Rules with { Quota = _campaign.Remaining }, _random.Next());
        _game.Start(_humans, _settings.Rules with { Quota = _campaign.Remaining });
        List<Vector3> points = LethalMap.LootPoints(_settings.Loot, _heli, _random);
        foreach (Vector3 point in points)
        {
            _game.Place(_game.RandomKind(), point.x, point.y, point.z, LethalMap.LootScale(point, _heli));
        }

        _heli.y = _ground;
        _ejectAt = -1f;
        Weather weather = _nextWeather;
        _warned = false;
        _hazards.Begin(weather, _heli, LethalMap.Reachable(_heli));
        _monsters.Begin(weather, _heli, _humans.Select(human => GameAccess.Avatar(human.Id)).Where(avatar => avatar)
            .Select(avatar => avatar.transform.position), LethalMap.Reachable(_heli), _game);
        _lootVersion++;
        Say($"Day {_campaign.Day}/{LethalCampaign.DaysPerQuota}: landing on {LethalRoute.Base(LethalMaps.SceneName)}. Weather: {DayClock.Name(weather)}.");
    }

    private void Run()
    {
        _game.Tick(Time.deltaTime);
        if (Landed && !_door && Time.time - _begunAt < ShipPlan.DescentTime + ShipPlan.OpenTime + 0.5f)
        {
            _door = true;
            _dirty = true;
        }

        if (Landed)
        {
            _doorPower = ShipPlan.NextPower(_doorPower, _door, Time.deltaTime);
            if (!_door && _doorPower <= 0f)
            {
                _door = true;
                _dirty = true;
            }
        }

        var crew = new Dictionary<int, PlayerNetworkController>();
        foreach ((int id, string name) in _humans)
        {
            if (_game.Join(id, name))
            {
                Say(name + " joined the expedition.");
            }
            else if (_game.Member(id) == null)
            {
                Bury(id);
            }
        }

        Vector3 root = ShipPlan.Root(_heli, ShipPhase.Open, 0f);
        foreach (Crew member in _game.Members.ToList())
        {
            if (!_humans.Any(human => human.Id == member.Id))
            {
                _game.Remove(member.Id);
                _lootVersion++;
                Say(member.Name + " left the expedition.");
                continue;
            }

            if (!member.Alive)
            {
                if (_campaign.Lose(member.Id))
                {
                    _dirty = true;
                }

                Bury(member.Id);
                continue;
            }

            PlayerNetworkController avatar = GameAccess.Avatar(member.Id);
            if (!avatar)
            {
                if (_lastPositions.TryGetValue(member.Id, out Vector3 last))
                {
                    _game.Kill(member.Id, last.x, last.y + 0.3f, last.z);
                    _lootVersion++;
                    Say(member.Name + " is down.");
                }
                else if (Time.time - _begunAt > 30f)
                {
                    _game.Kill(member.Id, _heli.x, _heli.y, _heli.z);
                    _dirty = true;
                }

                continue;
            }

            Vector3 position = avatar.transform.position;
            _lastPositions[member.Id] = position;
            crew[member.Id] = avatar;
            bool aboard = Landed && (_dropship
                ? ShipPlan.InBay(position, root, _heliYaw)
                : Vector3.Distance(Flat(position), Flat(_heli)) <= AboardRadius && Mathf.Abs(position.y - _heli.y) < 4f);
            if (aboard != member.Aboard)
            {
                _game.SetAboard(member.Id, aboard);
                _dirty = true;
            }

            if (aboard && _game.Carried(member.Id).Any())
            {
                int value = _game.Bank(member.Id);
                _lootVersion++;
                Say($"{member.Name} brought in ${value}.");
            }
        }

        Charge(crew);
        float minute = DayClock.MinuteLeft(_game.TimeLeft);
        _monsters.Update(crew, _noises, _dropship && Landed ? new ShipGate(_heli, _heliYaw, _door) : null, minute);
        _dirty |= _hazards.Update(minute, _game, crew, Aboard, Perish,
            id => LethalStore.ById("tanks") is { } tanks && _campaign.Owns(id, tanks) ? Exposure.TankSeconds : Exposure.DrownSeconds);
        if (_hazards.Weather == Weather.Flooded)
        {
            float floating = Mathf.Max(_ground, _hazards.Water - DayClock.FloatDraft);
            if (Mathf.Abs(floating - _heli.y) > 0.005f)
            {
                _heli.y = floating;
            }
        }

        if (!_warned && minute >= DayClock.WarningMinute)
        {
            _warned = true;
            Say("It is getting late. The autopilot leaves at midnight!");
        }

        _dirty |= _monsters.TakeChanged();
        if (_monsters.LootChanged)
        {
            _monsters.LootChanged = false;
            _lootVersion++;
            _dirty = true;
        }
        if (_game.Phase == ExpeditionPhase.Leaving)
        {
            StartTakeoff("Time is up. The autopilot is taking off!");
        }
        else if (_game.Phase == ExpeditionPhase.Over)
        {
            End();
        }
    }

    private bool Aboard(Vector3 position) => _dropship
        ? ShipPlan.OnShip(position, ShipPlan.Root(_heli, ShipPhase.Open, 0f), _heliYaw)
        : Vector3.Distance(Flat(position), Flat(_heli)) <= AboardRadius;

    private void Perish(int id, string why)
    {
        PlayerNetworkController avatar = GameAccess.Avatar(id);
        if (avatar)
        {
            Say(Name(id) + " " + why);
            GameAccess.Kill(avatar);
        }
    }

    private void StartTakeoff(string text)
    {
        _takeoffAt = Time.time + ShipPlan.TakeoffTime;
        _leftAt = Time.time;
        _door = false;
        Say(text);
    }

    private void Bury(int id)
    {
        if (Time.time < _buryAt.GetValueOrDefault(id))
        {
            return;
        }

        PlayerNetworkController avatar = GameAccess.Avatar(id);
        if (avatar)
        {
            _buryAt[id] = Time.time + 2f;
            GameAccess.Kill(avatar);
        }
    }

    private void Takeoff()
    {
        if (_dropship)
        {
            ShipPhase phase = ShipNow(out float clock);
            Vector3 root = ShipPlan.Root(_heli, phase, clock);
            foreach (Crew member in _game.Members.Where(member => member.Alive).ToList())
            {
                PlayerNetworkController avatar = GameAccess.Avatar(member.Id);
                if (!avatar || !ShipPlan.OnShip(avatar.transform.position, root, _heliYaw))
                {
                    continue;
                }

                if (!member.Aboard)
                {
                    _game.SetAboard(member.Id, true);
                    _dirty = true;
                }

                if (_game.Carried(member.Id).Any())
                {
                    int value = _game.Bank(member.Id);
                    _lootVersion++;
                    Say($"{member.Name} brought in ${value}.");
                }
            }
        }

        if (Time.time < _takeoffAt)
        {
            return;
        }

        foreach (Crew member in _game.Members.Where(member => member.Alive && !member.Aboard))
        {
            GameAccess.Kill(GameAccess.Avatar(member.Id));
        }

        _flew = true;
        _game.Finish();
        foreach (Crew member in _game.Members.Where(member => !member.Extracted))
        {
            _campaign.Lose(member.Id);
        }

        End();
    }

    private ShipPhase ShipNow(out float clock)
    {
        float now = Time.time;
        clock = 0f;
        switch (_game.Phase)
        {
            case ExpeditionPhase.Running:
                clock = now - _begunAt;
                if (clock < ShipPlan.DescentTime)
                {
                    return ShipPhase.Descending;
                }

                clock -= ShipPlan.DescentTime;
                if (clock < ShipPlan.OpenTime)
                {
                    return ShipPhase.Opening;
                }

                clock = 0f;
                return ShipPhase.Open;
            case ExpeditionPhase.Leaving:
                clock = now - _leftAt;
                if (clock < ShipPlan.CloseTime)
                {
                    return ShipPhase.Closing;
                }

                clock -= ShipPlan.CloseTime;
                return ShipPhase.Ascending;
            case ExpeditionPhase.Over when !_flew:
                return ShipPhase.Open;
            default:
                return ShipPhase.Orbit;
        }
    }

    private void End()
    {
        _monsters.Clear();
        _hazards.End();
        _nextWeather = DayClock.Roll(_random);
        _resultUntil = Time.time + ResultTime;
        int banked = _flew && _game.Members.Any(member => member.Extracted) ? _game.Banked : 0;
        int day = _campaign.Day;
        _outcome = _campaign.EndDay(banked);
        if (_outcome == DayOutcome.Fired && _flew)
        {
            _ejectAt = Time.time + 2.5f;
            _resultUntil = Time.time + 16f;
        }

        Say(banked > 0 ? $"Day {day} complete: ${banked} sold." : $"Day {day} lost: nothing was brought back.");
        Say(_outcome switch
        {
            DayOutcome.QuotaMet => $"Quota met! New quota: ${_campaign.Quota} in {LethalCampaign.DaysPerQuota} days.",
            DayOutcome.Fired => "The quota was missed. The crew is fired and the company starts over.",
            _ => $"{_campaign.DaysLeft} day(s) left to reach ${_campaign.Quota}."
        });
    }

    private void Results()
    {
        if (_resultUntil < 0f)
        {
            End();
            return;
        }

        if (Time.time >= _resultUntil)
        {
            _resultUntil = -1f;
            _ejectAt = -1f;
            _game = new LethalGame(_settings.Rules, _random.Next());
            _lootVersion++;
            _dirty = true;
            ScheduleTime();
        }
    }

    private string CurrentTime => LethalRoute.Fixed(LethalMaps.SceneName) ? LethalRoute.TimeName(LethalMaps.SceneName) : _time;

    private void ScheduleTime()
    {
        if (_routing != null)
        {
            return;
        }

        _shiftAt = Time.time + LethalVeil.FadeOut + 0.8f;
        if (LethalRoute.Fixed(LethalMaps.SceneName))
        {
            _shiftScene = LethalRoute.Later(LethalMaps.SceneName, _random);
            return;
        }

        string[] others = LethalRoute.Times.Where(time => time != _time).ToArray();
        _shiftTime = others[_random.Next(others.Length)];
        _shiftAt += 1.6f;
    }

    private void PassTime()
    {
        if (Time.time < _shiftAt)
        {
            return;
        }

        if (_shiftTime != null)
        {
            _time = _shiftTime;
            _shiftTime = null;
            _dirty = true;
        }

        string scene = _shiftScene;
        if (scene == null)
        {
            return;
        }

        _shiftScene = null;
        _dirty = true;
        if (_routing != null || _game.Phase != ExpeditionPhase.Waiting)
        {
            return;
        }

        LethalRoute.Carry(_campaign);
        if (!LethalRoute.Go(scene, out _))
        {
            LethalRoute.Take();
            return;
        }

        _routing = LethalRoute.Base(scene);
    }

    private string Terminal(int id, string input)
    {
        string[] words = input.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string command = words.Length > 0 ? words[0].ToLowerInvariant() : "";
        string rest = words.Length > 1 ? string.Join(" ", words.Skip(1)) : "";
        bool active = _game.Phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving;
        switch (command)
        {
            case "help":
                return "MOONS - list moons\nROUTE <moon> - fly to a moon (in orbit)\nSTORE - shop\nBUY <item> - buy an item\n" +
                    "VIEW MONITOR - show the main monitor\nSWITCH [name] - next crew member on the monitor\nDOOR - open/lock the door\n" +
                    "SCAN - loot on board\nQUOTA - company status\nPOWER - restore ship power\nCLEAR - clear screen";
            case "door":
                if (!DoorUsable)
                {
                    return "The door can only be used while landing or landed.";
                }

                return SetDoor(!_door);
            case "power":
                if (!_hazards.PowerOut)
                {
                    return "Ship power is fine.";
                }

                _hazards.PowerOut = false;
                _dirty = true;
                return "Ship power restored.";
            case "moons":
                return "Moons:\n" + string.Join("\n", LethalRoute.Moons().Select(moon =>
                    "  " + moon + (moon.Equals(LethalRoute.Base(LethalMaps.SceneName), StringComparison.OrdinalIgnoreCase) ? "   [orbiting]" : "")));
            case "route":
                return Route(id, rest);
            case "store":
                return Store(id);
            case "buy":
                return Buy(id, rest);
            case "view" when rest.Equals("monitor", StringComparison.OrdinalIgnoreCase):
                _mapView = true;
                return "Main monitor feed shown. Use SWITCH to change the crew member.";
            case "switch":
                return Switch(rest);
            case "scan":
                int count = active ? _game.Items.Count(item => item.Banked) : 0;
                int value = active ? _game.Banked : 0;
                return $"Scrap on board: {count} item(s) worth ${value}.";
            case "quota":
                return $"Day {_campaign.Day}/{LethalCampaign.DaysPerQuota}\nQuota: ${_campaign.Progress + (active ? _game.Banked : 0)} / ${_campaign.Quota}\nCredits: ${_campaign.Credits}";
            default:
                return LethalStore.Find(input) is { } item ? Buy(id, item.Id) : "Unknown command. Type HELP.";
        }
    }

    private bool Sheltered(Vector3 point) => _dropship && Landed &&
        ShipPlan.InHull(ShipPlan.Local(point, ShipPlan.Root(_heli, ShipPhase.Open, 0f), _heliYaw));

    private string Store(int id)
    {
        var lines = new List<string> { $"Credits: ${_campaign.Credits}" };
        foreach (StoreItem item in LethalStore.Items)
        {
            string note = _campaign.Owns(id, item) ? "   [owned]" : !item.Upgrade && !item.Gear && _settings.Weapons ? "   [free here]" : "";
            lines.Add($"  {item.Name,-20} ${item.Price,4}{note}");
        }

        lines.Add("Type BUY <item>.");
        return string.Join("\n", lines);
    }

    private string Buy(int id, string text)
    {
        if (LethalStore.Find(text) is not { } item)
        {
            return "Unknown item. Type STORE.";
        }

        Purchase result = _campaign.Buy(id, item, _settings.Weapons);
        if (result == Purchase.Bought)
        {
            _dirty = true;
            Say(item.Upgrade ? $"{Name(id)} installed the {item.Name}." : $"{Name(id)} bought a {item.Name}.");
        }

        return result switch
        {
            Purchase.Bought => item.Upgrade ? $"{item.Name} installed. ${_campaign.Credits} left." : $"{item.Name} added to your loadout. ${_campaign.Credits} left.",
            Purchase.Owned => item.Upgrade ? "Already installed." : "You already own it.",
            Purchase.Free => "Weapons are already allowed on this server.",
            _ => $"Not enough credits: ${_campaign.Credits} of ${item.Price}."
        };
    }

    private string Route(int id, string text)
    {
        string moon = LethalRoute.Find(text);
        if (moon == null)
        {
            return "Unknown moon. Type MOONS.";
        }

        if (moon.Equals(LethalRoute.Base(LethalMaps.SceneName), StringComparison.OrdinalIgnoreCase))
        {
            return "Already orbiting " + moon + ". Pull the lever to land.";
        }

        if (_game.Phase != ExpeditionPhase.Waiting)
        {
            return "Routing is only possible in orbit.";
        }

        if (_routing != null)
        {
            return "Already routing to " + _routing + ".";
        }

        string scene = LethalRoute.Variant(moon, _random);
        LethalRoute.Carry(_campaign);
        if (!LethalRoute.Go(scene, out string error))
        {
            LethalRoute.Take();
            return error ?? "The route could not be set.";
        }

        _routing = moon;
        Say($"{Name(id)} set a course for {moon}.");
        return "Routing to " + moon + "...";
    }

    private List<int> Watchable()
    {
        bool active = _game.Phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving;
        return active
            ? _game.Members.Where(member => member.Alive).Select(member => member.Id).ToList()
            : _humans.Select(human => human.Id).ToList();
    }

    private int MonitorTarget()
    {
        List<int> ids = Watchable();
        if (!ids.Contains(_monitor))
        {
            _monitor = ids.Count > 0 ? ids[0] : -1;
        }

        return _monitor;
    }

    private string Switch(string text)
    {
        List<int> ids = Watchable();
        if (ids.Count == 0)
        {
            return "Nobody to watch.";
        }

        int current = MonitorTarget();
        if (text.Length > 0)
        {
            int match = ids.FirstOrDefault(id => Name(id).StartsWith(text, StringComparison.OrdinalIgnoreCase), -1);
            if (match < 0)
            {
                return "No crew member called " + text + ".";
            }

            _monitor = match;
        }
        else
        {
            _monitor = ids[(ids.IndexOf(current) + 1) % ids.Count];
        }

        _dirty = true;
        return "Monitor: " + Name(_monitor) + ".";
    }

    private Vector3 ShipPoint(Vector3 local) => ShipPlan.World(local, ShipPlan.Root(_heli, ShipPhase.Open, 0f), _heliYaw);

    private void UseTeleporter(int id)
    {
        if (!_campaign.Upgrades.Contains("teleporter") || _game.Phase != ExpeditionPhase.Running || !Landed ||
            !Near(id, ShipPlan.TeleportButton) || Time.time < _teleportReady)
        {
            return;
        }

        _teleportReady = Time.time + 10f;
        int target = MonitorTarget();
        Crew member = _game.Member(target);
        PlayerNetworkController avatar = GameAccess.Avatar(target);
        Vector3 arrival = ShipPoint(ShipPlan.TeleportPad + Vector3.up * 0.15f);
        LethalChannel.ToAll(GameAccess.Network, LethalMessage.Flash(arrival, 0));
        if (member is not { Alive: true } || !avatar || member.Aboard)
        {
            Say("The teleporter found nobody to bring back.");
            return;
        }

        Vector3 from = avatar.transform.position;
        if (_game.DropAll(target, from.x, from.y + 0.2f, from.z).Count > 0)
        {
            _lootVersion++;
        }

        LethalChannel.ToAll(GameAccess.Network, LethalMessage.Flash(from + Vector3.up, 0));
        LethalChannel.ToClient(GameAccess.Network, LethalMessage.Teleport(arrival), target);
        Say($"{member.Name} was teleported back to the ship.");
    }

    private void Unlatch(int id, int victim)
    {
        PlayerNetworkController helper = GameAccess.Avatar(id);
        PlayerNetworkController target = GameAccess.Avatar(victim);
        if (id == victim || !helper || !target || _game.Member(id) is not { Alive: true } ||
            Vector3.Distance(helper.transform.position, target.transform.position) > 3.2f)
        {
            return;
        }

        if (_monsters.Unlatch(victim))
        {
            Say($"{Name(id)} pulled the Leech off {Name(victim)}.");
        }
    }

    private void UseInverse(int id)
    {
        if (!_campaign.Upgrades.Contains("inverse") || _game.Phase != ExpeditionPhase.Running || !Landed ||
            !Near(id, ShipPlan.InverseButton) || Time.time < _inverseReady)
        {
            return;
        }

        _inverseReady = Time.time + 25f;
        _inverseAt = Time.time + 3f;
        LethalChannel.ToAll(GameAccess.Network, LethalMessage.Flash(ShipPoint(ShipPlan.InversePad + Vector3.up), 1));
        Say("Inverse teleporter charging. Step on the pad!");
    }

    private Vector3 InversePoint()
    {
        List<Vector3> safe = LethalMap.Reachable(_heli)
            .Where(point => Vector3.Distance(Flat(point), Flat(_heli)) > 25f)
            .ToList();
        if (safe.Count == 0)
        {
            safe = LethalMap.SpawnMarkers().Select(marker => marker.position).ToList();
        }

        Vector3 point = safe.Count > 0 ? safe[_random.Next(safe.Count)] : _heli + Vector3.up;
        return LethalMap.Snap(point, 2.5f, out Vector3 snapped) ? snapped : point;
    }

    private void Charge(Dictionary<int, PlayerNetworkController> crew)
    {
        if (_inverseAt < 0f || Time.time < _inverseAt)
        {
            return;
        }

        _inverseAt = -1f;
        Vector3 pad = ShipPoint(ShipPlan.InversePad);
        int sent = 0;
        foreach ((int id, PlayerNetworkController avatar) in crew)
        {
            Vector3 position = avatar.transform.position;
            if (Vector3.Distance(Flat(position), Flat(pad)) > 0.95f || Mathf.Abs(position.y - pad.y) > 1.5f)
            {
                continue;
            }

            if (_game.DropAll(id, pad.x + 0.9f, pad.y + 0.2f, pad.z).Count > 0)
            {
                _lootVersion++;
            }

            Vector3 target = InversePoint() + Vector3.up * 0.15f;
            LethalChannel.ToAll(GameAccess.Network, LethalMessage.Flash(target + Vector3.up, 1));
            LethalChannel.ToClient(GameAccess.Network, LethalMessage.Teleport(target), id);
            sent++;
        }

        LethalChannel.ToAll(GameAccess.Network, LethalMessage.Flash(pad + Vector3.up, 1));
        Say(sent > 0 ? $"Inverse teleporter sent {sent} crew member(s) into the facility." : "The inverse teleporter fired at an empty pad.");
    }

    private void Pick(int id, int itemId)
    {
        LootItem item = _game.Items.FirstOrDefault(found => found.Id == itemId);
        PlayerNetworkController avatar = GameAccess.Avatar(id);
        if (item == null || !avatar || Vector3.Distance(avatar.transform.position, new Vector3(item.X, item.Y, item.Z)) > PickRange)
        {
            return;
        }

        if (_game.Pick(id, itemId) == null)
        {
            _lootVersion++;
            _monsters.Taken(itemId, new Vector3(item.X, item.Y, item.Z), id);
        }
    }

    private void Drop(int id)
    {
        PlayerNetworkController avatar = GameAccess.Avatar(id);
        if (!avatar)
        {
            return;
        }

        Vector3 point = avatar.transform.position + avatar.transform.forward * 0.8f;
        LethalMap.Snap(point, 2f, out point);
        if (_game.Drop(id, point.x, point.y + 0.05f, point.z) != null)
        {
            _lootVersion++;
        }
    }

    private void Say(string text)
    {
        _events.Add(text);
        _dirty = true;
    }

    private void Broadcast(NetworkManager manager)
    {
        _nextBroadcast = Time.time + 0.5f;
        _lastBroadcast = Time.time;
        _dirty = false;
        bool active = _game.Phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving;
        var state = new ExpeditionSnapshot
        {
            Sequence = ++_sequence,
            Session = _session,
            Build = LethalBuild.Id,
            Phase = (byte)_game.Phase,
            Result = (byte)_game.Result,
            TimeLeft = _game.TimeLeft,
            DoorOpen = _door,
            DoorPower = _doorPower,
            RunId = _runId,
            NextRun = _resultUntil >= 0f ? Mathf.Max(0f, _resultUntil - Time.time) : 0f,
            Quota = _campaign.Quota,
            Shift = _shiftScene != null ? LethalRoute.TimeName(_shiftScene) : _shiftTime,
            Time = CurrentTime,
            Progress = _campaign.Progress + (active ? _game.Banked : 0),
            Banked = active || _game.Phase == ExpeditionPhase.Over ? _game.Banked : 0,
            Credits = _campaign.Credits,
            Day = _campaign.Day,
            Days = LethalCampaign.DaysPerQuota,
            Outcome = (byte)_outcome,
            Moon = LethalMaps.SceneName,
            Upgrades = _campaign.Upgrades.ToList(),
            Arsenal = _campaign.Arsenal.ToDictionary(pair => pair.Key, pair => pair.Value.ToList()),
            Monitor = MonitorTarget(),
            MapView = _mapView,
            MaxCarry = _game.Rules.MaxCarry,
            HeliX = _heli.x,
            HeliY = _heli.y,
            HeliZ = _heli.z,
            HeliYaw = _heliYaw,
            ShipPhase = (byte)ShipNow(out float clock),
            ShipClock = clock,
            LootVersion = _lootVersion,
            NextWeather = (byte)_nextWeather,
            Eject = _ejectAt > 0f && _game.Phase == ExpeditionPhase.Over ? Time.time - _ejectAt : -100f,
            Events = new List<string>(_events),
            Monsters = _monsters.Infos.ToList()
        };
        _events.Clear();
        _hazards.Fill(state);
        if (_game.Phase is ExpeditionPhase.Waiting or ExpeditionPhase.Over)
        {
            state.Weather = (byte)_nextWeather;
        }

        state.MonitorName = state.Monitor >= 0 ? Name(state.Monitor) : null;

        foreach (Crew member in _game.Members)
        {
            state.Crew.Add(new CrewState
            {
                Id = member.Id,
                Name = member.Name,
                Alive = member.Alive,
                Aboard = member.Aboard,
                Extracted = member.Extracted,
                Banked = member.Banked,
                Sink = _hazards.Sink(member.Id),
                Air = _hazards.Air(member.Id),
                Carry = _game.Carried(member.Id).Select(item => item.Id).ToList()
            });
        }

        bool lootChanged = _sentLootVersion != _lootVersion;
        if (lootChanged || ++_broadcasts % 4 == 0)
        {
            _sentLootVersion = _lootVersion;
            state.Loot = _game.Items.Where(item => !item.Banked).Select(item => new LootState
            {
                Id = item.Id,
                Kind = (byte)item.Kind,
                Value = item.Value,
                Weight = item.Weight,
                X = item.X,
                Y = item.Y,
                Z = item.Z,
                Carrier = item.Carrier
            }).ToList();
        }

        LethalChannel.ToAll(manager, LethalMessage.Snapshot(state));
    }

    private static Vector3 Flat(Vector3 value) => new(value.x, 0f, value.z);

    private IEnumerable<(int Id, string Name)> Humans(NetworkManager manager)
    {
        foreach (NetworkConnection connection in manager.ServerManager.Clients.Values)
        {
            if (connection == null || !connection.IsAuthenticated)
            {
                continue;
            }

            int id = connection.ClientId;
            var avatar = GameAccess.Players().FirstOrDefault(player => player.OwnerId == id);
            string name = avatar ? GameAccess.Name(avatar) : null;
            if (!string.IsNullOrWhiteSpace(name))
            {
                _names[id] = name;
            }

            yield return (id, _names.GetValueOrDefault(id) ?? "Player " + id);
        }
    }
}

internal sealed class LethalSettings
{
    internal int Quota { get; init; } = 300;
    internal float Minutes { get; init; } = DayClock.DaySeconds / 60f;
    internal int Loot { get; init; } = 45;
    internal int MaxCarry { get; init; } = 4;
    internal bool Weapons { get; init; }

    internal ExpeditionRules Rules => new(Quota, Minutes, MaxCarry, 4);
}
