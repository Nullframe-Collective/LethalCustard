using Il2Cpp;
using UnityEngine;

namespace LethalCustard;

internal sealed class LethalHazards
{
    private const float NoWater = -10000f;
    private const float BoltRadius = 2.6f;
    private const float ChargeTime = 5f;

    private readonly System.Random _random;
    private readonly List<Vector4> _patches = new();
    private readonly List<float> _flat = new();
    private readonly List<StrikeInfo> _strikes = new();
    private readonly Dictionary<int, Exposure> _exposure = new();
    private Weather _weather;
    private Vector3 _ground;
    private float _nextBolt;
    private float _nextCharge;
    private int _charged = -1;
    private float _chargedAt;
    private int _serial;

    internal LethalHazards(System.Random random) => _random = random;

    internal Weather Weather => _weather;

    internal bool PowerOut { get; set; }

    internal float Water { get; private set; } = NoWater;

    internal void Begin(Weather weather, Vector3 ground, IReadOnlyList<Vector3> reachable)
    {
        _weather = weather;
        _ground = ground;
        _patches.Clear();
        _flat.Clear();
        _strikes.Clear();
        _exposure.Clear();
        _charged = -1;
        PowerOut = false;
        Water = weather == Weather.Flooded ? ground.y + DayClock.FloodLevel(DayClock.StartMinute) : NoWater;
        _nextBolt = Time.time + 20f;
        _nextCharge = Time.time + 40f;
        if (weather != Weather.Rainy)
        {
            return;
        }

        List<Vector3> open = reachable.Where(point => Vector3.Distance(point, ground) > 14f).OrderBy(_ => _random.Next()).ToList();
        foreach (Vector3 point in open)
        {
            if (_patches.Count >= 16)
            {
                break;
            }

            if (_patches.All(patch => Vector3.Distance(patch, point) > 9f) && LethalMap.Snap(point, 2f, out Vector3 snapped))
            {
                _patches.Add(new Vector4(snapped.x, snapped.y, snapped.z, 1.8f + (float)_random.NextDouble() * 1.6f));
            }
        }

        _flat.AddRange(_patches.SelectMany(patch => new[] { patch.x, patch.y, patch.z, patch.w }));
    }

    internal void End()
    {
        _patches.Clear();
        _flat.Clear();
        _strikes.Clear();
        _charged = -1;
        Water = NoWater;
    }

    internal float Sink(int id) => _exposure.TryGetValue(id, out Exposure exposure) ? exposure.Sink : 0f;

    internal float Air(int id) => _exposure.TryGetValue(id, out Exposure exposure) ? exposure.Air : 0f;

    internal static bool InPatch(IReadOnlyList<float> patches, Vector3 feet)
    {
        if (patches == null)
        {
            return false;
        }

        for (int index = 0; index + 3 < patches.Count; index += 4)
        {
            float dx = feet.x - patches[index];
            float dz = feet.z - patches[index + 2];
            if (dx * dx + dz * dz < patches[index + 3] * patches[index + 3] && Mathf.Abs(feet.y - patches[index + 1]) < 1.2f)
            {
                return true;
            }
        }

        return false;
    }

    internal void Fill(ExpeditionSnapshot state)
    {
        state.Weather = (byte)_weather;
        state.Water = Water;
        state.PowerOut = PowerOut;
        state.Charged = _charged;
        state.Patches = _flat.ToList();
        _strikes.RemoveAll(strike => Time.time - strike.At > 3f);
        state.Strikes = _strikes.Select(strike => new StrikeInfo { Id = strike.Id, X = strike.X, Y = strike.Y, Z = strike.Z }).ToList();
    }

    internal bool Update(float minute, LethalGame game, IReadOnlyDictionary<int, PlayerNetworkController> crew, Func<Vector3, bool> onShip,
        Action<int, string> kill, Func<int, float> drownSeconds = null)
    {
        bool changed = false;
        if (_weather == Weather.Flooded)
        {
            Water = _ground.y + DayClock.FloodLevel(minute);
        }

        foreach (var pair in crew)
        {
            Vector3 feet = pair.Value.transform.position;
            bool sand = _weather == Weather.Rainy && InPatch(_flat, feet);
            bool under = _weather == Weather.Flooded && feet.y + 1.55f < Water && !onShip(feet);
            if (!_exposure.TryGetValue(pair.Key, out Exposure exposure))
            {
                _exposure[pair.Key] = exposure = new Exposure();
            }

            if (exposure.Step(Time.deltaTime, sand, under, drownSeconds?.Invoke(pair.Key) ?? Exposure.DrownSeconds))
            {
                exposure.Reset();
                kill(pair.Key, sand ? "sank into the quicksand." : "drowned.");
            }
        }

        if (_weather != Weather.Stormy)
        {
            return changed;
        }

        float now = Time.time;
        if (now >= _nextBolt && crew.Count > 0)
        {
            _nextBolt = now + 7f + (float)_random.NextDouble() * 9f;
            PlayerNetworkController near = crew.Values.ElementAt(_random.Next(crew.Count));
            Vector3 around = near.transform.position + new Vector3((float)_random.NextDouble() - 0.5f, 0f, (float)_random.NextDouble() - 0.5f) * 90f;
            if (!onShip(around) && LethalMap.Snap(around, 8f, out Vector3 ground) && Vector3.Distance(ground, near.transform.position) > 6f)
            {
                Strike(ground, crew, onShip, kill);
                changed = true;
            }
        }

        if (_charged < 0 && now >= _nextCharge)
        {
            _nextCharge = now + 22f + (float)_random.NextDouble() * 18f;
            List<LootItem> metal = game.Items.Where(item => !item.Banked && DayClock.Metal(item.Kind) && !onShip(Where(game, item, crew))).ToList();
            if (metal.Count > 0)
            {
                _charged = metal[_random.Next(metal.Count)].Id;
                _chargedAt = now;
                changed = true;
            }
        }

        if (_charged >= 0 && now - _chargedAt >= ChargeTime)
        {
            LootItem item = game.Items.FirstOrDefault(found => found.Id == _charged);
            _charged = -1;
            changed = true;
            if (item != null && !item.Banked)
            {
                Strike(Where(game, item, crew), crew, onShip, kill);
            }
        }

        return changed;
    }

    private static Vector3 Where(LethalGame game, LootItem item, IReadOnlyDictionary<int, PlayerNetworkController> crew) =>
        item.Carrier != LootItem.Nobody && crew.TryGetValue(item.Carrier, out PlayerNetworkController carrier) && carrier
            ? carrier.transform.position
            : new Vector3(item.X, item.Y, item.Z);

    private void Strike(Vector3 point, IReadOnlyDictionary<int, PlayerNetworkController> crew, Func<Vector3, bool> onShip, Action<int, string> kill)
    {
        Vector3 hitPoint = point;
        bool lethal = true;
        if (onShip(point))
        {
            PowerOut = true;
            lethal = false;
        }
        else if (Physics.Raycast(point + Vector3.up * 0.6f, Vector3.up, out RaycastHit roof, 80f, -1, QueryTriggerInteraction.Ignore) &&
            !roof.collider.GetComponentInParent<PlayerNetworkController>())
        {
            hitPoint = roof.point;
            lethal = false;
        }

        _strikes.Add(new StrikeInfo { Id = ++_serial, X = hitPoint.x, Y = hitPoint.y, Z = hitPoint.z, At = Time.time });
        if (!lethal)
        {
            return;
        }

        foreach (var pair in crew)
        {
            if (pair.Value && Vector3.Distance(pair.Value.transform.position, point) < BoltRadius)
            {
                kill(pair.Key, "was struck by lightning.");
            }
        }
    }
}
