using Il2Cpp;
using Il2CppFishNet.Object;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal enum MonsterState
{
    Wander,
    Investigate,
    Chase
}

internal readonly record struct ShipGate(Vector3 Ground, float Yaw, bool Door);

internal readonly record struct NoiseEvent(int Player, Vector3 Position, float Radius, float Time);

internal sealed class LethalMonsters
{
    private const float ContactRange = 2.8f;
    private const float CloseHearing = 6f;
    private const float LoseRange = 18f;

    private sealed class Brain
    {
        internal NetworkObject Object;
        internal Bot Bot;
        internal GameObject Lure;
        internal CreatureKind Kind;
        internal MonsterState State;
        internal CreatureFlags Flags;
        internal int Mode;
        internal float Until;
        internal float ModeUntil;
        internal int Target = -1;
        internal float LostAt;
        internal float SeenAt;
        internal float SightCheck;
        internal float StrayAt = -1f;
        internal float StuckAt = -1f;
        internal Vector3 StuckFrom;
        internal Vector3 LastSeen;
        internal float BaseSpeed;
        internal bool Aboard;
        internal float Offset = -1f;
        internal float BaseOffset = -1f;
        internal float Hover;
        internal float Health;
        internal bool Hurt;
        internal float Anger;
        internal float Charge;
        internal float Threshold;
        internal float Calm;
        internal float NextLook;
        internal bool Seen;
        internal float NextThink;
        internal float NextBite;
        internal float NextSight;
        internal bool InSight;
        internal float Ceiling;
        internal Vector3 Home;
        internal int Carrier;
        internal int Carrying = -1;
        internal int Latch = -1;
        internal readonly HashSet<int> Hoard = new();
        internal readonly HashSet<int> Skip = new();
        internal int Grudge = -1;
        internal readonly Dictionary<int, Vector3> Watched = new();
        internal UnityEngine.AI.NavMeshAgent Agent;
        internal float Reach;
        internal float CarryUntil;
        internal Vector3 Spot;
    }

    private readonly List<Brain> _brains = new();
    private readonly List<float> _respawns = new();
    private readonly System.Random _random;
    private Vector3 _safe;
    private List<Vector3> _haunts = new();
    private float _mapScale = 1f;
    private const float SpawnNear = 45f;
    private const float SpawnFar = 110f;
    private const float StrayRange = 170f;
    private const float StrayTime = 120f;
    private const float StuckTime = 6f;
    private Weather _weather;
    private float _minute = DayClock.StartMinute;
    private float _nextSpawn;
    private int _eclipseCap = DayClock.MaxEclipse;
    private int _serial;
    private ShipGate? _ship;
    private LethalGame _game;
    private bool _changed;

    internal LethalMonsters(int seed) => _random = new System.Random(seed);

    internal bool LootChanged { get; set; }

    internal bool TakeChanged()
    {
        bool changed = _changed;
        _changed = false;
        return changed;
    }

    internal int Alive => _brains.Count;

    internal IEnumerable<MonsterInfo> Infos => _brains.Where(brain => brain.Object).Select(brain => new MonsterInfo
    {
        Id = brain.Object.ObjectId,
        State = (byte)brain.State,
        Type = (byte)brain.Kind,
        Flags = (byte)brain.Flags,
        Latch = brain.Latch,
        Carry = brain.Carrying
    });

    internal Weather Weather => _weather;

    internal void Begin(Weather weather, Vector3 safe, IEnumerable<Vector3> players, IEnumerable<Vector3> haunts, LethalGame game)
    {
        Clear();
        _game = game;
        _safe = safe;
        _weather = weather;
        _minute = DayClock.StartMinute;
        _haunts = haunts.Where(point => Vector3.Distance(point, safe) > 35f).ToList();
        _mapScale = LethalMap.MapScale(_haunts);
        List<Vector3> crew = players.ToList();
        _eclipseCap = DayClock.EclipseCap(_random);
        int count = Target(_minute);
        for (int index = 0; index < count; index++)
        {
            Spawn(crew, false);
        }

        _nextSpawn = Time.time + 20f;
    }

    internal void Clear()
    {
        foreach (Brain brain in _brains)
        {
            Drop(brain);
            if (brain.Object && brain.Object.IsSpawned)
            {
                NetworkSpawner.Despawn(brain.Object.gameObject);
            }

            if (brain.Lure)
            {
                Object.Destroy(brain.Lure);
            }
        }

        _brains.Clear();
        _respawns.Clear();
    }

    internal bool Unlatch(int victim)
    {
        Brain leech = _brains.FirstOrDefault(brain => brain.Kind == CreatureKind.Leech && brain.Mode == 2 && brain.Latch == victim);
        if (leech == null)
        {
            return false;
        }

        leech.Latch = -1;
        Flee(leech, leech.Object.transform.position, Time.time, 8f);
        return true;
    }

    internal void Taken(int itemId, Vector3 where, int player)
    {
        foreach (Brain brain in _brains.Where(brain => brain.Kind == CreatureKind.Magpie))
        {
            if (brain.Hoard.Remove(itemId) || Vector3.Distance(where, brain.Home) < 4f)
            {
                Provoke(brain, player, 15f);
                brain.Grudge = itemId;
            }
        }
    }

    internal void Update(IReadOnlyDictionary<int, PlayerNetworkController> crew, IReadOnlyList<NoiseEvent> noises, ShipGate? ship, float minute)
    {
        _ship = ship;
        _minute = minute;
        float now = Time.time;
        foreach (Brain brain in _brains.ToList())
        {
            if (!brain.Object || !brain.Object.IsSpawned || !brain.Bot || brain.Bot.MKIONEGFBAH <= 0f)
            {
                Drop(brain);
                if (brain.Lure)
                {
                    Object.Destroy(brain.Lure);
                }

                _brains.Remove(brain);
                _nextSpawn = Math.Max(_nextSpawn, now + 20f);
            }
        }

        List<Vector3> alive = crew.Values.Where(avatar => avatar).Select(avatar => avatar.transform.position).ToList();
        foreach (Brain brain in _brains.ToList())
        {
            if (!Stray(brain, alive, now))
            {
                continue;
            }

            Drop(brain);
            if (brain.Object && brain.Object.IsSpawned)
            {
                NetworkSpawner.Despawn(brain.Object.gameObject);
            }

            if (brain.Lure)
            {
                Object.Destroy(brain.Lure);
            }

            _brains.Remove(brain);
            _nextSpawn = Math.Min(_nextSpawn, now + 3f);
        }

        if (now >= _nextSpawn && _brains.Count < Target(minute))
        {
            _nextSpawn = now + 5f + (float)_random.NextDouble() * 5f;
            Spawn(crew.Values.Where(avatar => avatar).Select(avatar => avatar.transform.position).ToList());
        }

        foreach (Brain brain in _brains)
        {
            Unstick(brain, now);
            float health = brain.Bot.MKIONEGFBAH;
            brain.Hurt = health < brain.Health - 0.5f;
            brain.Health = health;
            CreatureFlags before = brain.Flags;
            MonsterState state = brain.State;
            brain.Flags = CreatureFlags.None;
            brain.Hover = 0f;
            switch (brain.Kind)
            {
                case CreatureKind.Lurker:
                    Lurker(brain, crew, now);
                    break;
                case CreatureKind.Watcher:
                    Watcher(brain, crew, now);
                    break;
                case CreatureKind.Magpie:
                    Magpie(brain, crew, now);
                    break;
                case CreatureKind.Rammer:
                    Rammer(brain, crew, noises, now);
                    break;
                case CreatureKind.Leech:
                    Leech(brain, crew, now);
                    break;
                case CreatureKind.Rattler:
                    Rattler(brain, crew, now);
                    break;
                case CreatureKind.Sentinel:
                    Sentinel(brain, crew, now);
                    break;
                default:
                    Hound(brain, crew, noises, now);
                    break;
            }

            Arm(brain, InReach(brain, crew, now) && brain.Kind switch
            {
                CreatureKind.Lurker => brain.Mode == 2,
                CreatureKind.Watcher => (brain.Flags & CreatureFlags.Frozen) == 0,
                CreatureKind.Magpie => brain.Mode == 2,
                CreatureKind.Leech => false,
                CreatureKind.Rattler => brain.Mode == 2,
                CreatureKind.Sentinel => brain.Mode == 2,
                _ => true
            });
            _changed |= before != brain.Flags || state != brain.State;
            Steer(brain);
            Fence(brain);
        }
    }

    private bool InReach(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now)
    {
        if (now < brain.NextSight)
        {
            return brain.InSight;
        }

        brain.NextSight = now + 0.15f;
        Transform body = brain.Object.transform;
        Vector3 chest = body.position + Vector3.up * Mathf.Clamp(body.localScale.y, 0.4f, 1.5f) * 0.8f;
        float range = brain.Reach + 3f;
        brain.InSight = crew.Values.Any(avatar => avatar && Vector3.Distance(avatar.transform.position, body.position) < range &&
            SameSide(body.position, avatar.transform.position) && Clear(chest, avatar.transform.position + Vector3.up * 1.1f));
        return brain.InSight;
    }

    private bool SameSide(Vector3 monster, Vector3 player)
    {
        if (_ship == null || _ship.Value.Door)
        {
            return true;
        }

        return ShipPlan.InHull(ShipLocal(monster)) == ShipPlan.InHull(ShipLocal(player));
    }

    private static void Arm(Brain brain, bool hostile)
    {
        float reach = hostile ? brain.Reach : 0f;
        if (Mathf.Abs(brain.Bot.GCGCHJIBMIN - reach) > 0.01f)
        {
            brain.Bot.GCGCHJIBMIN = reach;
        }
    }

    private void Hound(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, IReadOnlyList<NoiseEvent> noises, float now)
    {
        Vector3 position = brain.Object.transform.position;
        foreach (var pair in crew)
        {
            if (pair.Value && Vector3.Distance(pair.Value.transform.position, position) <= ContactRange && Reachable(brain, pair.Value.transform.position))
            {
                Chase(brain, pair.Key, pair.Value, now);
            }
        }

        NoiseEvent? heard = null;
        float best = float.MaxValue;
        foreach (NoiseEvent noise in noises)
        {
            float distance = Vector3.Distance(noise.Position, position);
            if (distance <= noise.Radius && distance < best && Reachable(brain, noise.Position))
            {
                best = distance;
                heard = noise;
            }
        }

        if (heard is { } sound)
        {
            if (best <= Mathf.Max(CloseHearing, sound.Radius * 0.45f) && crew.TryGetValue(sound.Player, out PlayerNetworkController loud) && loud &&
                Reachable(brain, loud.transform.position))
            {
                Chase(brain, sound.Player, loud, now);
            }
            else if (brain.State != MonsterState.Chase)
            {
                brain.State = MonsterState.Investigate;
                brain.Until = now + 14f;
                brain.Lure.transform.position = LethalMap.NearPoint(sound.Position, 1.5f, _random);
            }
        }

        switch (brain.State)
        {
            case MonsterState.Chase:
                if (!crew.TryGetValue(brain.Target, out PlayerNetworkController target) || !target)
                {
                    Investigate(brain, brain.LastSeen, now);
                    break;
                }

                bool blocked = !Reachable(brain, target.transform.position);

                if (now >= brain.SightCheck)
                {
                    brain.SightCheck = now + 0.25f;
                    if (!blocked && Clear(position + Vector3.up, target.transform.position + Vector3.up * 1.1f))
                    {
                        brain.SeenAt = now;
                        brain.LastSeen = target.transform.position;
                    }
                }

                if (now - brain.SeenAt > 6f)
                {
                    Investigate(brain, brain.LastSeen, now);
                    break;
                }

                if (blocked || Vector3.Distance(target.transform.position, position) > LoseRange)
                {
                    if (now - brain.LostAt > (blocked ? 2.5f : 4f))
                    {
                        Investigate(brain, brain.LastSeen, now);
                        break;
                    }
                }
                else
                {
                    brain.LostAt = now;
                }

                Pursue(brain, target);
                Pace(brain);
                return;
            case MonsterState.Investigate:
                if (now > brain.Until || Vector3.Distance(position, brain.Lure.transform.position) < 2f)
                {
                    Wander(brain, now);
                }

                break;
            default:
                if (now > brain.Until)
                {
                    Wander(brain, now);
                }

                break;
        }

        Aim(brain, brain.Lure.transform);
        Pace(brain);
    }

    private void Lurker(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now)
    {
        PlayerNetworkController target = Keep(brain, crew, 40f);
        if (!target)
        {
            brain.Mode = 0;
            Roam(brain, now, 2.2f);
            return;
        }

        Vector3 position = brain.Object.transform.position;
        float distance = Vector3.Distance(position, target.transform.position);
        bool spotted = Spotted(brain, crew, now, 32f, 24f, target);
        brain.Anger = spotted ? brain.Anger + Time.deltaTime : Mathf.Max(0f, brain.Anger - Time.deltaTime * 0.2f);
        if (brain.Mode != 2 && (brain.Hurt || brain.Anger > 2.5f))
        {
            brain.Mode = 2;
            brain.ModeUntil = now + 12f;
        }

        switch (brain.Mode)
        {
            case 2:
                brain.State = MonsterState.Chase;
                Pursue(brain, target);
                Speed(brain, 8f);
                if (now > brain.ModeUntil)
                {
                    brain.Anger = 0f;
                    Flee(brain, target.transform.position, now, 6f);
                }

                return;
            case 1:
                brain.State = MonsterState.Wander;
                Speed(brain, 6.5f);
                Aim(brain, brain.Lure.transform);
                if (now > brain.ModeUntil)
                {
                    brain.Mode = 0;
                }

                return;
            default:
                brain.State = MonsterState.Wander;
                if (spotted)
                {
                    Flee(brain, target.transform.position, now, 3.5f);
                    return;
                }

                if (distance < 2.3f && Reachable(brain, target.transform.position))
                {
                    GameAccess.Hurt(target, 85f);
                    Flee(brain, target.transform.position, now, 10f);
                    return;
                }

                Vector3 behind = target.transform.position - Flatten(target.transform.forward) * (distance > 6f ? 4.5f : 1.6f);
                brain.Lure.transform.position = LethalMap.Snap(behind, 3f, out Vector3 snapped) ? snapped : target.transform.position;
                Aim(brain, brain.Lure.transform);
                Speed(brain, distance > 14f ? 5.5f : 3.6f);
                return;
        }
    }

    private void Watcher(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now)
    {
        bool watched = Spotted(brain, crew, now, 38f, 40f, null);
        PlayerNetworkController target = Keep(brain, crew, 45f);
        if (watched)
        {
            brain.Flags |= CreatureFlags.Frozen;
            brain.State = MonsterState.Wander;
            Hold(brain);
            return;
        }

        if (target)
        {
            brain.State = MonsterState.Investigate;
            Pursue(brain, target);
            Speed(brain, 10.5f);
            return;
        }

        brain.State = MonsterState.Wander;
        Roam(brain, now, 2f);
    }

    private void Magpie(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now)
    {
        Vector3 position = brain.Object.transform.position;
        if (brain.Hurt)
        {
            PlayerNetworkController near = Nearest(brain, crew, 25f);
            if (near)
            {
                Provoke(brain, crew.First(pair => pair.Value == near).Key, 15f);
            }
        }

        if (brain.Mode == 2)
        {
            bool holding = _game != null && brain.Grudge >= 0 && _game.Carried(brain.Target).Any(item => item.Id == brain.Grudge);
            if ((now < brain.ModeUntil || holding) && crew.TryGetValue(brain.Target, out PlayerNetworkController foe) && foe &&
                Reachable(brain, foe.transform.position))
            {
                brain.State = MonsterState.Chase;
                Pursue(brain, foe);
                Speed(brain, 5.8f);
                return;
            }

            brain.Mode = 0;
            brain.Target = -1;
            if (_game != null && brain.Grudge >= 0 && _game.Items.FirstOrDefault(item => item.Id == brain.Grudge) is { Carrier: LootItem.Nobody, Banked: false })
            {
                Fetch(brain, brain.Grudge, now);
            }

            brain.Grudge = -1;
        }

        brain.State = MonsterState.Wander;
        if (brain.Carrying >= 0)
        {
            brain.Lure.transform.position = brain.Home;
            Aim(brain, brain.Lure.transform);
            Speed(brain, 3.4f);
            if (now > brain.CarryUntil && LethalMap.Snap(position, 2f, out Vector3 nest))
            {
                brain.Home = nest;
            }

            if (Vector3.Distance(Flatten(position), Flatten(brain.Home)) < 1.8f)
            {
                Vector3 spot = brain.Home + new Vector3((float)_random.NextDouble() - 0.5f, 0f, (float)_random.NextDouble() - 0.5f) * 1.6f;
                LootItem item = _game?.Release(brain.Carrier, spot.x, brain.Home.y + 0.05f, spot.z);
                if (item != null)
                {
                    brain.Hoard.Add(item.Id);
                    LootChanged = true;
                }

                brain.Carrying = -1;
            }

            return;
        }

        if (brain.Mode == 1)
        {
            LootItem wanted = _game?.Items.FirstOrDefault(item => item.Id == brain.Target);
            if (wanted == null || wanted.Carrier != LootItem.Nobody || wanted.Banked || now > brain.ModeUntil)
            {
                if (wanted != null && now > brain.ModeUntil)
                {
                    brain.Skip.Add(wanted.Id);
                }

                brain.Mode = 0;
                brain.Target = -1;
            }
            else
            {
                var spot = new Vector3(wanted.X, wanted.Y, wanted.Z);
                brain.Lure.transform.position = spot;
                Aim(brain, brain.Lure.transform);
                Speed(brain, 3.6f);
                if (Vector3.Distance(Flatten(position), Flatten(spot)) < 2f && Mathf.Abs(position.y - spot.y) < 2.5f && _game.Seize(wanted.Id, brain.Carrier))
                {
                    brain.Carrying = wanted.Id;
                    brain.CarryUntil = now + 25f;
                    brain.Mode = 0;
                    brain.Target = -1;
                    LootChanged = true;
                }

                return;
            }
        }

        if (_game != null && now >= brain.NextThink)
        {
            brain.NextThink = now + 1.2f;
            LootItem nearest = _game.Items
                .Where(item => !item.Banked && item.Carrier == LootItem.Nobody && !brain.Hoard.Contains(item.Id) && !brain.Skip.Contains(item.Id))
                .Select(item => (Item: item, Spot: new Vector3(item.X, item.Y, item.Z)))
                .Where(pair => Vector3.Distance(pair.Spot, brain.Home) > 3.5f && Vector3.Distance(pair.Spot, position) < 40f && !Sheltered(pair.Spot) &&
                    LethalMap.Snap(pair.Spot, 1.5f, out _))
                .OrderBy(pair => Vector3.Distance(pair.Spot, position))
                .Select(pair => pair.Item)
                .FirstOrDefault();
            if (nearest != null)
            {
                Fetch(brain, nearest.Id, now);
                return;
            }
        }

        if (now > brain.Until || Vector3.Distance(Flatten(position), Flatten(brain.Lure.transform.position)) < 1.2f && now > brain.Until - 4f)
        {
            brain.Until = now + 4f + (float)_random.NextDouble() * 4f;
            brain.Lure.transform.position = LethalMap.NearPoint(brain.Home, 12f, _random);
        }

        Aim(brain, brain.Lure.transform);
        Speed(brain, 2.2f);
    }

    private static void Fetch(Brain brain, int itemId, float now)
    {
        brain.Mode = 1;
        brain.Target = itemId;
        brain.ModeUntil = now + 15f;
    }

    private void Rammer(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, IReadOnlyList<NoiseEvent> noises, float now)
    {
        switch (brain.Mode)
        {
            case 1:
                if (now < brain.ModeUntil && crew.TryGetValue(brain.Target, out PlayerNetworkController prey) && prey && Reachable(brain, prey.transform.position))
                {
                    brain.Flags |= CreatureFlags.Charging;
                    brain.State = MonsterState.Chase;
                    Pursue(brain, prey);
                    Speed(brain, 12.5f);
                    return;
                }

                brain.Mode = 2;
                brain.ModeUntil = now + 2.4f;
                return;
            case 2:
                brain.State = MonsterState.Wander;
                Hold(brain, 0.8f);
                if (now > brain.ModeUntil)
                {
                    brain.Mode = 0;
                }

                return;
        }

        if (now >= brain.NextLook)
        {
            brain.NextLook = now + 0.25f;
            Vector3 eye = brain.Object.transform.position + Vector3.up * 0.8f;
            foreach (var pair in crew)
            {
                Vector3 chest = pair.Value.transform.position + Vector3.up * 1.2f;
                if (Vector3.Distance(eye, chest) < 18f && Reachable(brain, pair.Value.transform.position) && Clear(eye, chest))
                {
                    brain.Mode = 1;
                    brain.Target = pair.Key;
                    brain.ModeUntil = now + 3.2f;
                    return;
                }
            }
        }

        Hound(brain, crew, noises, now);
    }

    private void Leech(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now)
    {
        Vector3 position = brain.Object.transform.position;
        switch (brain.Mode)
        {
            case 1:
                brain.Flags |= CreatureFlags.Ceiling;
                brain.State = MonsterState.Wander;
                brain.Hover = brain.Ceiling;
                Hold(brain);
                if (brain.Hurt)
                {
                    Flee(brain, position, now, 6f);
                    return;
                }

                float floorY = Ground(brain);
                foreach (var pair in crew)
                {
                    Vector3 head = pair.Value.transform.position;
                    if (Vector3.Distance(Flatten(head), Flatten(position)) < 1.3f && Mathf.Abs(head.y - floorY) < 1.5f && Reachable(brain, head))
                    {
                        brain.Mode = 2;
                        brain.Latch = pair.Key;
                        brain.NextBite = now + 0.8f;
                        brain.ModeUntil = now + 40f;
                        return;
                    }
                }

                return;
            case 2:
                if (brain.Hurt || now > brain.ModeUntil || !crew.TryGetValue(brain.Latch, out PlayerNetworkController victim) || !victim ||
                    Sheltered(victim.transform.position))
                {
                    Vector3 from = crew.TryGetValue(brain.Latch, out PlayerNetworkController last) && last ? last.transform.position : position;
                    brain.Latch = -1;
                    Flee(brain, from, now, 8f);
                    return;
                }

                brain.Flags |= CreatureFlags.Latched;
                brain.State = MonsterState.Chase;
                brain.Hover = 1.45f;
                Move(brain, victim.transform.position);
                Hold(brain);
                if (now >= brain.NextBite)
                {
                    brain.NextBite = now + 1f;
                    GameAccess.Hurt(victim, 7f);
                }

                return;
            case 3:
                brain.State = MonsterState.Wander;
                Speed(brain, 6f);
                Aim(brain, brain.Lure.transform);
                if (now > brain.ModeUntil)
                {
                    brain.Mode = 0;
                }

                return;
        }

        brain.State = MonsterState.Wander;
        if (brain.Mode == 4)
        {
            brain.Lure.transform.position = brain.Spot;
            Aim(brain, brain.Lure.transform);
            Speed(brain, 3.2f);
            if (Vector3.Distance(Flatten(position), Flatten(brain.Spot)) < 1.2f && CeilingAt(brain, position, out float reached))
            {
                brain.Mode = 1;
                brain.Ceiling = reached;
                brain.Home = position;
            }
            else if (now > brain.ModeUntil)
            {
                brain.Mode = 0;
            }

            return;
        }

        Roam(brain, now, 2.6f);
        if (now < brain.NextThink)
        {
            return;
        }

        brain.NextThink = now + 0.8f;
        if (!Sheltered(position) && CeilingAt(brain, position, out float height))
        {
            brain.Mode = 1;
            brain.Ceiling = height;
            brain.Home = position;
            return;
        }

        for (int attempt = 0; attempt < 6; attempt++)
        {
            Vector3 probe = LethalMap.NearPoint(position, 15f, _random);
            if (!Sheltered(probe) && CeilingAt(brain, probe, out _))
            {
                brain.Mode = 4;
                brain.Spot = probe;
                brain.ModeUntil = now + 15f;
                return;
            }
        }
    }

    private bool CeilingAt(Brain brain, Vector3 point, out float height)
    {
        height = 0f;
        float ground = Mathf.Approximately(point.x, brain.Object.transform.position.x) && Mathf.Approximately(point.z, brain.Object.transform.position.z)
            ? Ground(brain)
            : point.y;
        var start = new Vector3(point.x, ground + 0.3f, point.z);
        float best = float.MaxValue;
        foreach (RaycastHit hit in Physics.RaycastAll(start, Vector3.up, 6f, -1, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider && !hit.collider.GetComponentInParent<Bot>() && !hit.collider.GetComponentInParent<PlayerNetworkController>() && hit.distance < best)
            {
                best = hit.distance;
            }
        }

        float above = best + 0.3f;
        if (best == float.MaxValue || above < 2.2f || above > 5.4f)
        {
            return false;
        }

        height = above - 0.35f;
        return true;
    }

    private void Rattler(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now)
    {
        switch (brain.Mode)
        {
            case 1:
                brain.Flags |= CreatureFlags.Winding;
                brain.State = MonsterState.Investigate;
                Hold(brain);
                if (now > brain.ModeUntil)
                {
                    brain.Mode = 2;
                    brain.Calm = 0f;
                }

                return;
            case 2:
                brain.Flags |= CreatureFlags.Hunting;
                PlayerNetworkController prey = Nearest(brain, crew, 999f);
                if (prey)
                {
                    brain.Calm = 0f;
                    brain.State = MonsterState.Chase;
                    Pursue(brain, prey);
                    Speed(brain, 9.5f);
                    return;
                }

                brain.Calm += Time.deltaTime;
                brain.State = MonsterState.Wander;
                Roam(brain, now, 3f);
                if (brain.Calm > 12f)
                {
                    brain.Mode = 0;
                    brain.Charge = 0f;
                    brain.Threshold = 45f + (float)_random.NextDouble() * 55f;
                }

                return;
        }

        brain.State = MonsterState.Wander;
        PlayerNetworkController near = Nearest(brain, crew, 60f);
        if (!near)
        {
            Roam(brain, now, 2f);
            return;
        }

        Vector3 position = brain.Object.transform.position;
        float distance = Vector3.Distance(position, near.transform.position);
        if (distance < 40f)
        {
            brain.Charge += Time.deltaTime;
        }

        if (brain.Charge > brain.Threshold)
        {
            brain.Mode = 1;
            brain.ModeUntil = now + 9f;
            return;
        }

        Vector3 keep = near.transform.position + Flatten(position - near.transform.position).normalized * 7f;
        brain.Lure.transform.position = LethalMap.Snap(keep, 3f, out Vector3 snapped) ? snapped : position;
        Aim(brain, brain.Lure.transform);
        Speed(brain, distance > 12f ? 3.2f : 1.6f);
    }

    private void Sentinel(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now)
    {
        if (brain.Hurt && brain.Mode != 2)
        {
            PlayerNetworkController near = Nearest(brain, crew, 30f);
            if (near)
            {
                brain.Mode = 2;
                brain.Target = crew.First(pair => pair.Value == near).Key;
                brain.ModeUntil = now + 8f;
            }
        }

        switch (brain.Mode)
        {
            case 1:
                brain.Flags |= CreatureFlags.Scanning;
                brain.State = MonsterState.Investigate;
                Hold(brain);
                Vector3 eye = brain.Object.transform.position + Vector3.up * 1.6f;
                foreach (var pair in crew)
                {
                    Vector3 chest = pair.Value.transform.position + Vector3.up * 1.2f;
                    Vector3 to = chest - eye;
                    if (!brain.Watched.TryGetValue(pair.Key, out Vector3 start) || to.magnitude > 22f ||
                        Vector3.Angle(Flatten(brain.Object.transform.forward), Flatten(to)) > 75f || !Reachable(brain, pair.Value.transform.position))
                    {
                        continue;
                    }

                    if (Vector3.Distance(Flatten(start), Flatten(pair.Value.transform.position)) > 0.3f && Clear(eye, chest))
                    {
                        brain.Mode = 2;
                        brain.Target = pair.Key;
                        brain.ModeUntil = now + 6f;
                        return;
                    }
                }

                if (now > brain.ModeUntil)
                {
                    brain.Mode = 0;
                    brain.NextThink = now + 6f + (float)_random.NextDouble() * 4f;
                }

                return;
            case 2:
                if (now < brain.ModeUntil && crew.TryGetValue(brain.Target, out PlayerNetworkController foe) && foe && Reachable(brain, foe.transform.position))
                {
                    brain.State = MonsterState.Chase;
                    Pursue(brain, foe);
                    Speed(brain, 2.6f);
                    return;
                }

                Scan(brain, crew, now);
                return;
        }

        brain.State = MonsterState.Wander;
        Roam(brain, now, 2.2f);
        if (now >= brain.NextThink)
        {
            Scan(brain, crew, now);
        }
    }

    private void Scan(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now)
    {
        brain.Mode = 1;
        brain.ModeUntil = now + 3f;
        brain.Target = -1;
        brain.Watched.Clear();
        foreach (var pair in crew)
        {
            brain.Watched[pair.Key] = pair.Value.transform.position;
        }
    }

    private void Provoke(Brain brain, int player, float seconds)
    {
        Drop(brain);
        brain.Mode = 2;
        brain.Target = player;
        brain.ModeUntil = Time.time + seconds;
    }

    private void Drop(Brain brain)
    {
        if (brain.Carrying < 0 || _game == null)
        {
            return;
        }

        Vector3 at = brain.Object ? brain.Object.transform.position : brain.Home;
        LethalMap.Snap(at, 2f, out at);
        _game.Release(brain.Carrier, at.x, at.y + 0.05f, at.z);
        brain.Carrying = -1;
        LootChanged = true;
    }

    private void Flee(Brain brain, Vector3 from, float now, float seconds)
    {
        Vector3 position = brain.Object.transform.position;
        Vector3 away = Flatten(position - from);
        if (away.sqrMagnitude < 0.01f)
        {
            away = new Vector3((float)_random.NextDouble() - 0.5f, 0f, (float)_random.NextDouble() - 0.5f);
        }

        Vector3 point = position + away.normalized * 14f;
        brain.Lure.transform.position = LethalMap.Snap(point, 6f, out Vector3 snapped) ? snapped : LethalMap.NearPoint(position, 14f, _random);
        brain.Mode = brain.Kind == CreatureKind.Leech ? 3 : 1;
        brain.ModeUntil = now + seconds;
        Aim(brain, brain.Lure.transform);
    }

    private PlayerNetworkController Keep(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float range)
    {
        if (crew.TryGetValue(brain.Target, out PlayerNetworkController kept) && kept &&
            Vector3.Distance(kept.transform.position, brain.Object.transform.position) < range * 1.3f && Reachable(brain, kept.transform.position))
        {
            return kept;
        }

        PlayerNetworkController near = Nearest(brain, crew, range);
        brain.Target = near ? crew.First(pair => pair.Value == near).Key : -1;
        return near;
    }

    private PlayerNetworkController Nearest(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float range)
    {
        Vector3 position = brain.Object.transform.position;
        PlayerNetworkController best = null;
        float bestDistance = range < 900f && _weather == Weather.Foggy ? range * 0.5f : range;
        foreach (PlayerNetworkController avatar in crew.Values)
        {
            float distance = Vector3.Distance(avatar.transform.position, position);
            if (distance < bestDistance && Reachable(brain, avatar.transform.position))
            {
                bestDistance = distance;
                best = avatar;
            }
        }

        return best;
    }

    private bool Spotted(Brain brain, IReadOnlyDictionary<int, PlayerNetworkController> crew, float now, float cone, float range, PlayerNetworkController only)
    {
        if (now < brain.NextLook)
        {
            return brain.Seen;
        }

        brain.NextLook = now + 0.12f;
        Vector3 body = brain.Object.transform.position + Vector3.up * 1.1f * brain.Object.transform.localScale.y;
        brain.Seen = false;
        foreach (PlayerNetworkController avatar in crew.Values)
        {
            if (only && avatar != only)
            {
                continue;
            }

            Vector3 eye = avatar.transform.position + Vector3.up * 1.55f;
            Vector3 to = body - eye;
            if (to.magnitude < range && Vector3.Angle(Flatten(avatar.transform.forward), Flatten(to)) < cone && Clear(eye, body))
            {
                brain.Seen = true;
                break;
            }
        }

        return brain.Seen;
    }

    private static bool Clear(Vector3 from, Vector3 to)
    {
        Vector3 direction = to - from;
        foreach (RaycastHit hit in Physics.RaycastAll(from, direction.normalized, direction.magnitude, -1, QueryTriggerInteraction.Ignore))
        {
            Collider collider = hit.collider;
            if (collider && !collider.GetComponentInParent<PlayerNetworkController>() && !collider.GetComponentInParent<Bot>())
            {
                return false;
            }
        }

        return true;
    }

    private void Roam(Brain brain, float now, float speed)
    {
        if (now > brain.Until)
        {
            brain.Until = now + 8f + (float)_random.NextDouble() * 9f;
            brain.Lure.transform.position = LethalMap.NearPoint(brain.Object.transform.position, 20f, _random);
        }

        Aim(brain, brain.Lure.transform);
        Speed(brain, speed);
    }

    private void Pursue(Brain brain, PlayerNetworkController target)
    {
        if (Sheltered(target.transform.position) && !brain.Aboard)
        {
            Vector3 approach = ShipLocal(brain.Object.transform.position);
            if (!ShipPlan.NearDoor(approach))
            {
                brain.Lure.transform.position = ShipWorld(ShipPlan.Doorstep);
                Aim(brain, brain.Lure.transform);
                return;
            }
        }

        Transform tag = target.transform.Find("TeamTag");
        Aim(brain, tag ? tag : target.transform);
    }

    private void Hold(Brain brain, float speed = 0f)
    {
        brain.Lure.transform.position = brain.Object.transform.position;
        Aim(brain, brain.Lure.transform);
        Speed(brain, speed);
        UnityEngine.AI.NavMeshAgent agent = Agent(brain);
        if (speed <= 0f && agent && agent.enabled && agent.isOnNavMesh)
        {
            agent.velocity = Vector3.zero;
        }
    }

    private static void Speed(Brain brain, float speed)
    {
        if (Mathf.Abs(brain.Bot.CDOHNFIBOLJ - speed) > 0.01f)
        {
            brain.Bot.CDOHNFIBOLJ = speed;
        }
    }

    private Vector3 ShipLocal(Vector3 world) => Quaternion.Inverse(Quaternion.Euler(0f, _ship.Value.Yaw, 0f)) * (world - _ship.Value.Ground);

    private Vector3 ShipWorld(Vector3 local) => _ship.Value.Ground + Quaternion.Euler(0f, _ship.Value.Yaw, 0f) * local;

    private bool Sheltered(Vector3 player)
    {
        if (_ship == null)
        {
            return false;
        }

        Vector3 local = ShipLocal(player);
        return ShipPlan.InBayFloor(local) && local.y > 0.2f;
    }

    private void Fence(Brain brain)
    {
        Transform body = brain.Object.transform;
        if (_ship == null)
        {
            brain.Aboard = false;
            Lift(brain, 0f);
            return;
        }

        Vector3 local = ShipLocal(Ground(brain) * Vector3.up + new Vector3(body.position.x, 0f, body.position.z));
        if (local.y < -1.5f)
        {
            brain.Aboard = false;
            Lift(brain, 0f);
            return;
        }

        bool hull = ShipPlan.InHull(local);
        if (!hull)
        {
            brain.Aboard = false;
            Lift(brain, ShipPlan.DeckHeight(local));
            return;
        }

        if (!brain.Aboard && _ship.Value.Door && ShipPlan.AtDoorway(local))
        {
            brain.Aboard = true;
        }

        if (brain.Aboard)
        {
            bool open = _ship.Value.Door;
            bool gate = open && Mathf.Abs(local.x) < ShipPlan.GateHalf - 0.25f && local.z > 2.6f;
            if (!ShipPlan.InBayFloor(local) && !gate)
            {
                Move(brain, ShipWorld(ShipPlan.IntoBay(local)));
            }

            Transform target = brain.Bot.MCFAJLDIIJA;
            bool inside = target && target != brain.Lure.transform && ShipPlan.InBayFloor(ShipLocal(target.position));
            if (open && !inside)
            {
                brain.Lure.transform.position = ShipWorld(local.z < 2.9f ? new Vector3(0f, ShipPlan.Floor, 3.3f) : ShipPlan.Doorstep + Vector3.forward * 2.5f);
                Aim(brain, brain.Lure.transform);
            }

            Lift(brain, ShipPlan.Floor);
            return;
        }

        Move(brain, ShipWorld(ShipPlan.OutOfHull(local)));
    }

    private void Steer(Brain brain)
    {
        if (_ship == null || brain.Aboard || !brain.Lure || brain.Bot.MCFAJLDIIJA != brain.Lure.transform)
        {
            return;
        }

        Vector3 goal = ShipLocal(brain.Lure.transform.position);
        if (ShipPlan.InHull(goal))
        {
            brain.Lure.transform.position = ShipWorld(_ship.Value.Door ? ShipPlan.Doorstep : ShipPlan.OutOfHull(goal));
        }
    }

    private static UnityEngine.AI.NavMeshAgent Agent(Brain brain)
    {
        if (!brain.Agent)
        {
            brain.Agent = brain.Bot.OCKCDNKJDAA ? brain.Bot.OCKCDNKJDAA
                : brain.Object.GetComponentInChildren(Il2CppInterop.Runtime.Il2CppType.Of<UnityEngine.AI.NavMeshAgent>(), true)?.TryCast<UnityEngine.AI.NavMeshAgent>();
        }

        return brain.Agent;
    }

    // Nearest spot around a point where a creature can stand: level floor, clear of walls, with headroom.
    private Vector3? Free(Vector3 around)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector3 candidate = LethalMap.NearPoint(around, 3f + attempt, _random);
            if (candidate != around && !NearShip(candidate) && LethalMap.Standable(candidate))
            {
                return candidate;
            }
        }

        return _haunts.Where(point => (point - around).sqrMagnitude > 4f)
            .OrderBy(point => (point - around).sqrMagnitude)
            .Take(24)
            .Where(point => !NearShip(point) && LethalMap.Clear(point) && LethalMap.Standable(point))
            .Cast<Vector3?>()
            .FirstOrDefault();
    }

    private bool NearShip(Vector3 point)
    {
        if (_ship == null)
        {
            return false;
        }

        Vector3 local = ShipLocal(point);
        return Mathf.Abs(local.x) < 7.5f && local.z is > -8f and < 9.5f;
    }

        // A creature that wants to walk but has not moved for several seconds is wedged in level geometry (it spawned
    // in a stair or a prop moved onto it). It is moved to the nearest free spot instead of standing there forever.
    private void Unstick(Brain brain, float now)
    {
        if (!brain.Object || brain.Aboard || brain.Latch >= 0 || brain.Carrying >= 0)
        {
            brain.StuckAt = -1f;
            return;
        }

        UnityEngine.AI.NavMeshAgent agent = Agent(brain);
        Vector3 position = brain.Object.transform.position;
        bool walking = agent && agent.enabled && agent.isOnNavMesh && !agent.isStopped && agent.hasPath && agent.remainingDistance > 1.5f;
        if (!walking || brain.StuckAt < 0f || (position - brain.StuckFrom).sqrMagnitude > 0.16f)
        {
            brain.StuckFrom = position;
            brain.StuckAt = walking ? now : -1f;
            return;
        }

        if (now - brain.StuckAt < StuckTime)
        {
            return;
        }

        brain.StuckAt = -1f;
        if (Free(position) is { } free)
        {
            Move(brain, free);
            brain.Lure.transform.position = free;
            MelonLoader.MelonLogger.Msg($"Lethal Custard: freed a stuck {brain.Kind} at {position}.");
        }
    }

    private static void Move(Brain brain, Vector3 point)
    {
        UnityEngine.AI.NavMeshAgent agent = Agent(brain);
        if (agent && agent.enabled && agent.isOnNavMesh)
        {
            agent.Warp(point);
        }
        else
        {
            brain.Object.transform.position = point;
        }
    }

    private static void Lift(Brain brain, float floor)
    {
        UnityEngine.AI.NavMeshAgent agent = Agent(brain);
        if (!agent)
        {
            return;
        }

        if (brain.BaseOffset < 0f)
        {
            brain.BaseOffset = agent.baseOffset;
        }

        float scale = Mathf.Max(0.05f, brain.Object.transform.lossyScale.y);
        float offset = brain.BaseOffset + (floor + brain.Hover) / scale;
        if (Mathf.Abs(brain.Offset - offset) < 0.001f)
        {
            return;
        }

        brain.Offset = offset;
        agent.baseOffset = offset;
    }

    private float Ground(Brain brain)
    {
        UnityEngine.AI.NavMeshAgent agent = Agent(brain);
        float scale = brain.Object.transform.lossyScale.y;
        return brain.Object.transform.position.y - (agent ? agent.baseOffset : 0f) * scale;
    }

    private bool Reachable(Brain brain, Vector3 player) => !Sheltered(player) || brain.Aboard || _ship.Value.Door;

    private static Vector3 Flatten(Vector3 value) => new(value.x, 0f, value.z);

    private static void Pace(Brain brain)
    {
        float speed = brain.State switch
        {
            MonsterState.Chase => Mathf.Max(brain.BaseSpeed * 2.4f, 7.4f),
            MonsterState.Investigate => Mathf.Max(brain.BaseSpeed * 1.6f, 4.6f),
            _ => Mathf.Clamp(brain.BaseSpeed * 0.8f, 1.6f, 2.6f)
        };
        Speed(brain, speed);
    }

    private void Chase(Brain brain, int player, PlayerNetworkController avatar, float now)
    {
        brain.State = MonsterState.Chase;
        brain.Target = player;
        brain.LostAt = now;
        brain.SeenAt = now;
        brain.LastSeen = avatar.transform.position;
    }

    private void Investigate(Brain brain, Vector3 point, float now)
    {
        brain.State = MonsterState.Investigate;
        brain.Target = -1;
        brain.Until = now + 10f;
        brain.Lure.transform.position = LethalMap.NearPoint(point, 2f, _random);
    }

    private void Wander(Brain brain, float now)
    {
        brain.State = MonsterState.Wander;
        brain.Target = -1;
        brain.Until = now + 8f + (float)_random.NextDouble() * 9f;
        brain.Lure.transform.position = LethalMap.NearPoint(brain.Object.transform.position, 20f, _random);
    }

    private static void Aim(Brain brain, Transform target)
    {
        if (brain.Bot.MCFAJLDIIJA != target)
        {
            brain.Bot.MCFAJLDIIJA = target;
        }
    }

    private int Target(float minute)
    {
        int target = DayClock.Target(minute, _weather, _eclipseCap);
        return _weather == Weather.Eclipsed ? target : (int)MathF.Round(target * _mapScale);
    }

    private bool Stray(Brain brain, IReadOnlyList<Vector3> players, float now)
    {
        if (!brain.Object || players.Count == 0 || brain.Target >= 0 || brain.Aboard || brain.Carrying >= 0 || brain.Latch >= 0 ||
            players.Any(player => Vector3.Distance(player, brain.Object.transform.position) < StrayRange))
        {
            brain.StrayAt = -1f;
            return false;
        }

        if (brain.StrayAt < 0f)
        {
            brain.StrayAt = now;
        }

        return now - brain.StrayAt > StrayTime;
    }

    private Vector3? NearCrew(IReadOnlyList<Vector3> players)
    {
        if (players.Count == 0 || _haunts.Count == 0)
        {
            return null;
        }

        Vector3 anchor = players[_random.Next(players.Count)];
        List<Vector3> ring = _haunts.Where(point =>
        {
            float distance = Vector3.Distance(point, anchor);
            return distance >= SpawnNear && distance <= SpawnFar;
        }).ToList();
        return ring.Count > 0 ? ring[_random.Next(ring.Count)] : null;
    }

    private void Spawn(IReadOnlyList<Vector3> players, bool nearCrew = true)
    {
        Vector3 point = Vector3.zero;
        Vector3? fallback = null;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            Vector3? near = nearCrew && attempt < 16 ? NearCrew(players) : null;
            point = near ?? (_haunts.Count > 0 && attempt < 32
                ? _haunts[_random.Next(_haunts.Count)]
                : LethalMap.FarPoint(_safe, 35f, _random));
            if (!players.All(player => Vector3.Distance(player, point) > 26f) || Vector3.Distance(point, _safe) <= 30f)
            {
                continue;
            }

            fallback ??= point;
            if (LethalMap.Clear(point) && LethalMap.Standable(point))
            {
                fallback = null;
                break;
            }
        }

        if (fallback is { } distant)
        {
            point = Free(distant) ?? distant;
        }

        DayStage stage = _weather == Weather.Eclipsed ? DayStage.Night : DayClock.Stage(_minute);
        Create(Creatures.Roll(_random, _brains.Select(brain => brain.Kind).ToList(), stage), point);
    }

    private Brain Create(CreatureKind kind, Vector3 point)
    {
        CreatureSpec spec = Creatures.Spec(kind);
        NetworkObject spawned = NetworkSpawner.Spawn(spec.Prefab, point, Quaternion.Euler(0f, (float)_random.NextDouble() * 360f, 0f));
        Bot bot = spawned ? spawned.GetComponent<Bot>() : null;
        if (!bot)
        {
            return null;
        }

        spawned.gameObject.tag = "monster";
        spawned.transform.localScale = spec.Scale;
        bot.EANILLJBEGJ = spec.Health;
        bot.MKIONEGFBAH = spec.Health;
        var brain = new Brain
        {
            Object = spawned,
            Bot = bot,
            Kind = kind,
            Lure = new GameObject("LethalLure"),
            BaseSpeed = Mathf.Clamp(bot.CDOHNFIBOLJ, 1.5f, 5f),
            Reach = bot.GCGCHJIBMIN,
            Health = spec.Health,
            Home = point,
            Carrier = -100 - ++_serial,
            Threshold = 45f + (float)_random.NextDouble() * 55f
        };
        Object.DontDestroyOnLoad(brain.Lure);
        brain.Lure.transform.position = point;
        Wander(brain, Time.time);
        _brains.Add(brain);
        _changed = true;
        return brain;
    }
}

internal static class NetworkSpawner
{
    internal static NetworkObject Spawn(string resource, Vector3 position, Quaternion rotation) =>
        MDNMJDICGBE.NKGHAKILAOB(resource, position, rotation, null);

    internal static void Despawn(GameObject target) => MDNMJDICGBE.NOILIFNDFFM(target);
}
