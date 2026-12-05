namespace LethalCustard;

internal enum LootKind : byte
{
    Custard = 1,
    Battery,
    Toaster,
    Radio,
    Tape,
    Gear,
    Bell,
    Trophy
}

internal enum ExpeditionPhase : byte
{
    Waiting,
    Dropping,
    Running,
    Leaving,
    Over
}

internal enum ExpeditionResult : byte
{
    None,
    Success,
    QuotaMissed,
    Wiped
}

internal readonly record struct LootSpec(LootKind Kind, string Name, int MinValue, int MaxValue, float Weight);

internal sealed class LootItem
{
    internal const int Nobody = -1;

    internal int Id { get; init; }
    internal LootKind Kind { get; init; }
    internal int Value { get; init; }
    internal float Weight { get; init; }
    internal int Carrier { get; set; } = Nobody;
    internal float X { get; set; }
    internal float Y { get; set; }
    internal float Z { get; set; }
    internal bool Banked { get; set; }
}

internal sealed class Crew
{
    internal int Id { get; init; }
    internal string Name { get; init; } = "";
    internal bool Alive { get; set; } = true;
    internal bool Aboard { get; set; }
    internal bool Extracted { get; set; }
    internal int Banked { get; set; }
}

internal sealed record ExpeditionRules(int Quota = 300, float Minutes = 12f, int MaxCarry = 4, int Crew = 4)
{
    internal const float BaseNoise = 9f;
    internal const float NoisePerKilogram = 0.45f;
    internal const float SlowPerKilogram = 0.014f;
    internal const float MinSpeed = 0.55f;
}

internal static class Loot
{
    internal static readonly LootSpec[] Specs =
    {
        new(LootKind.Custard, "Custard", 8, 14, 1f),
        new(LootKind.Battery, "Car battery", 18, 30, 9f),
        new(LootKind.Toaster, "Toaster", 12, 24, 4f),
        new(LootKind.Radio, "Old radio", 20, 36, 5f),
        new(LootKind.Tape, "VHS tape", 6, 12, 0.5f),
        new(LootKind.Gear, "Brass gear", 14, 26, 6f),
        new(LootKind.Bell, "Bike bell", 8, 16, 1.5f),
        new(LootKind.Trophy, "Golden trophy", 45, 70, 12f)
    };

    internal static LootSpec Spec(LootKind kind) => Specs.First(spec => spec.Kind == kind);

    internal static float SpeedFactor(float weight) =>
        Math.Clamp(1f - Math.Max(0f, weight) * ExpeditionRules.SlowPerKilogram, ExpeditionRules.MinSpeed, 1f);

    internal const float SprintSeconds = 6f;
    internal const float RecoverSeconds = 8f;
    internal const float RecoverThreshold = 0.4f;

    internal static float StaminaDrain(float weight) => (1f + Math.Max(0f, weight) / 20f) / SprintSeconds;

    internal static float NoiseRadius(float weight, bool sprinting, bool crouching)
    {
        float radius = ExpeditionRules.BaseNoise + Math.Max(0f, weight) * ExpeditionRules.NoisePerKilogram;
        if (sprinting)
        {
            radius *= 2.3f;
        }

        if (crouching)
        {
            radius *= 0.4f;
        }

        return radius;
    }
}

internal sealed class LethalGame
{
    private readonly Random _random;
    private readonly List<LootItem> _loot = new();
    private readonly List<Crew> _crew = new();
    private int _nextLoot = 1;

    internal LethalGame(ExpeditionRules rules, int seed)
    {
        Rules = rules;
        _random = new Random(seed);
    }

    internal ExpeditionRules Rules { get; private set; }
    internal ExpeditionPhase Phase { get; private set; } = ExpeditionPhase.Waiting;
    internal ExpeditionResult Result { get; private set; }
    internal float TimeLeft { get; private set; }
    internal int Banked => _crew.Sum(member => member.Banked);
    internal bool QuotaMet => Banked >= Rules.Quota;
    internal IReadOnlyList<LootItem> Items => _loot;
    internal IReadOnlyList<Crew> Members => _crew;

    internal Crew Member(int id) => _crew.FirstOrDefault(member => member.Id == id);

    internal IEnumerable<LootItem> Carried(int id) => _loot.Where(item => item.Carrier == id && !item.Banked);

    internal float Weight(int id) => Carried(id).Sum(item => item.Weight);

    internal void Start(IEnumerable<(int Id, string Name)> players, ExpeditionRules rules)
    {
        Rules = rules;
        _crew.Clear();
        _loot.Clear();
        _nextLoot = 1;
        foreach ((int id, string name) in players.Take(rules.Crew))
        {
            _crew.Add(new Crew { Id = id, Name = name });
        }

        Result = ExpeditionResult.None;
        TimeLeft = rules.Minutes * 60f;
        Phase = _crew.Count > 0 ? ExpeditionPhase.Running : ExpeditionPhase.Waiting;
    }

    internal LootItem Place(LootKind kind, float x, float y, float z, float scale = 1f)
    {
        LootSpec spec = Loot.Spec(kind);
        var item = new LootItem
        {
            Id = _nextLoot++,
            Kind = kind,
            Value = (int)MathF.Round(_random.Next(spec.MinValue, spec.MaxValue + 1) * scale),
            Weight = spec.Weight,
            X = x,
            Y = y,
            Z = z
        };
        _loot.Add(item);
        return item;
    }

    internal LootKind RandomKind()
    {
        int roll = _random.Next(100);
        return roll switch
        {
            < 45 => LootKind.Custard,
            < 55 => LootKind.Tape,
            < 64 => LootKind.Bell,
            < 73 => LootKind.Toaster,
            < 81 => LootKind.Radio,
            < 88 => LootKind.Gear,
            < 96 => LootKind.Battery,
            _ => LootKind.Trophy
        };
    }

    internal string Pick(int id, int itemId)
    {
        Crew member = Member(id);
        LootItem item = _loot.FirstOrDefault(found => found.Id == itemId);
        if (Phase != ExpeditionPhase.Running || member is not { Alive: true } || member.Aboard)
        {
            return "You cannot pick that up now.";
        }

        if (item == null || item.Banked || item.Carrier != LootItem.Nobody)
        {
            return "That is gone.";
        }

        if (Carried(id).Count() >= Rules.MaxCarry)
        {
            return "Your hands are full.";
        }

        item.Carrier = id;
        return null;
    }

    internal LootItem Drop(int id, float x, float y, float z)
    {
        LootItem item = Carried(id).LastOrDefault();
        if (item == null)
        {
            return null;
        }

        item.Carrier = LootItem.Nobody;
        item.X = x;
        item.Y = y;
        item.Z = z;
        return item;
    }

    internal int Bank(int id)
    {
        Crew member = Member(id);
        if (member is not { Alive: true } || Phase is not (ExpeditionPhase.Running or ExpeditionPhase.Leaving))
        {
            return 0;
        }

        int total = 0;
        foreach (LootItem item in Carried(id).ToList())
        {
            item.Banked = true;
            item.Carrier = LootItem.Nobody;
            total += item.Value;
        }

        member.Banked += total;
        return total;
    }

    internal List<LootItem> Kill(int id, float x, float y, float z)
    {
        Crew member = Member(id);
        if (member is not { Alive: true })
        {
            return new List<LootItem>();
        }

        member.Alive = false;
        member.Aboard = false;
        List<LootItem> dropped = DropAll(id, x, y, z);
        CheckWipe();
        return dropped;
    }

    internal bool Seize(int itemId, int carrier)
    {
        LootItem item = _loot.FirstOrDefault(found => found.Id == itemId);
        if (item == null || item.Banked || item.Carrier != LootItem.Nobody || carrier >= LootItem.Nobody)
        {
            return false;
        }

        item.Carrier = carrier;
        return true;
    }

    internal LootItem Release(int carrier, float x, float y, float z)
    {
        LootItem item = _loot.FirstOrDefault(found => found.Carrier == carrier);
        if (item == null || carrier >= LootItem.Nobody)
        {
            return null;
        }

        item.Carrier = LootItem.Nobody;
        item.X = x;
        item.Y = y;
        item.Z = z;
        return item;
    }

    internal List<LootItem> DropAll(int id, float x, float y, float z)
    {
        var dropped = new List<LootItem>();
        int index = 0;
        foreach (LootItem item in Carried(id).ToList())
        {
            item.Carrier = LootItem.Nobody;
            item.X = x + (index % 2) * 0.35f;
            item.Y = y;
            item.Z = z + (index / 2) * 0.35f;
            dropped.Add(item);
            index++;
        }

        return dropped;
    }

    internal bool Join(int id, string name)
    {
        if (Phase != ExpeditionPhase.Running || Member(id) != null || _crew.Count >= Rules.Crew)
        {
            return false;
        }

        _crew.Add(new Crew { Id = id, Name = name });
        return true;
    }

    internal void Remove(int id)
    {
        Crew member = Member(id);
        if (member == null)
        {
            return;
        }

        foreach (LootItem item in Carried(id).ToList())
        {
            item.Carrier = LootItem.Nobody;
        }

        _crew.Remove(member);
        CheckWipe();
    }

    internal void SetAboard(int id, bool aboard)
    {
        Crew member = Member(id);
        if (member is { Alive: true })
        {
            member.Aboard = aboard;
        }
    }

    internal bool CanLeave => Phase == ExpeditionPhase.Running && _crew.Any(member => member.Alive) &&
        _crew.Where(member => member.Alive).All(member => member.Aboard);

    internal void Leave()
    {
        if (Phase == ExpeditionPhase.Running)
        {
            Phase = ExpeditionPhase.Leaving;
        }
    }

    internal void Tick(float seconds)
    {
        if (Phase != ExpeditionPhase.Running)
        {
            return;
        }

        TimeLeft = Math.Max(0f, TimeLeft - Math.Max(0f, seconds));
        if (TimeLeft <= 0f)
        {
            Phase = ExpeditionPhase.Leaving;
        }
    }

    internal void Finish()
    {
        if (Phase is ExpeditionPhase.Over or ExpeditionPhase.Waiting)
        {
            return;
        }

        foreach (Crew member in _crew)
        {
            member.Extracted = member.Alive && member.Aboard;
            if (member.Alive && !member.Aboard)
            {
                member.Alive = false;
            }
        }

        Phase = ExpeditionPhase.Over;
        Result = !_crew.Any(member => member.Extracted)
            ? ExpeditionResult.Wiped
            : QuotaMet ? ExpeditionResult.Success : ExpeditionResult.QuotaMissed;
    }

    private void CheckWipe()
    {
        if (Phase is ExpeditionPhase.Running or ExpeditionPhase.Leaving && _crew.Count > 0 && _crew.All(member => !member.Alive))
        {
            Phase = ExpeditionPhase.Over;
            Result = ExpeditionResult.Wiped;
        }
    }
}
