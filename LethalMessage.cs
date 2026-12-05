using UnityEngine;

namespace LethalCustard;

internal sealed class LethalMessage
{
    public string Kind { get; set; } = "";
    public int Item { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Radius { get; set; }
    public string Text { get; set; }
    public ExpeditionSnapshot State { get; set; }

    internal static LethalMessage Noise(float x, float y, float z, float radius) =>
        new() { Kind = "noise", X = x, Y = y, Z = z, Radius = radius };

    internal static LethalMessage Pick(int item) => new() { Kind = "pick", Item = item };

    internal static LethalMessage Drop(float x, float y, float z) => new() { Kind = "drop", X = x, Y = y, Z = z };

    internal static LethalMessage Lever() => new() { Kind = "lever" };

    internal static LethalMessage Door(int want) => new() { Kind = "door", Item = want };

    internal static LethalMessage Use(string device) => new() { Kind = "use", Text = device };

    internal static LethalMessage Unlatch(int victim) => new() { Kind = "use", Text = "unlatch", Item = victim };

    internal static LethalMessage Teleport(Vector3 point) => new() { Kind = "tp", X = point.x, Y = point.y, Z = point.z };

    internal static LethalMessage Flash(Vector3 point, int color) => new() { Kind = "fx", X = point.x, Y = point.y, Z = point.z, Item = color };

    internal static LethalMessage Command(string text) => new() { Kind = "cmd", Text = text };

    internal static LethalMessage Terminal(string text) => new() { Kind = "term", Text = text };

    internal static LethalMessage Died(float x, float y, float z) => new() { Kind = "died", X = x, Y = y, Z = z };

    internal static LethalMessage Snapshot(ExpeditionSnapshot state) => new() { Kind = "state", State = state };
}

internal sealed class ExpeditionSnapshot
{
    public int Sequence { get; set; }
    public int Session { get; set; }
    public string Build { get; set; }
    public byte Phase { get; set; }
    public byte Result { get; set; }
    public float TimeLeft { get; set; }
    public float Countdown { get; set; }
    public bool DoorOpen { get; set; }
    public float DoorPower { get; set; } = 1f;
    public int Credits { get; set; }
    public int Day { get; set; }
    public int Days { get; set; }
    public int Progress { get; set; }
    public byte Outcome { get; set; }
    public string Moon { get; set; }
    public string Shift { get; set; }
    public string Time { get; set; }
    public List<string> Upgrades { get; set; } = new();
    public Dictionary<int, List<string>> Arsenal { get; set; } = new();
    public int Monitor { get; set; } = -1;
    public string MonitorName { get; set; }
    public bool MapView { get; set; }
    public int RunId { get; set; }
    public float NextRun { get; set; }
    public int Quota { get; set; }
    public int Banked { get; set; }
    public int MaxCarry { get; set; }
    public float HeliX { get; set; }
    public float HeliY { get; set; }
    public float HeliZ { get; set; }
    public float HeliYaw { get; set; }
    public byte ShipPhase { get; set; }
    public float ShipClock { get; set; }
    public int LootVersion { get; set; }
    public List<CrewState> Crew { get; set; } = new();
    public List<LootState> Loot { get; set; }
    public List<string> Events { get; set; } = new();
    public List<MonsterInfo> Monsters { get; set; } = new();
    public byte Weather { get; set; }
    public byte NextWeather { get; set; }
    public float Eject { get; set; } = -100f;
    public float Water { get; set; } = -10000f;
    public bool PowerOut { get; set; }
    public int Charged { get; set; } = -1;
    public List<float> Patches { get; set; } = new();
    public List<StrikeInfo> Strikes { get; set; } = new();
}

internal sealed class StrikeInfo
{
    public int Id { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public float At { get; set; }
}

internal sealed class MonsterInfo
{
    public int Id { get; set; }
    public byte State { get; set; }
    public byte Type { get; set; }
    public byte Flags { get; set; }
    public int Latch { get; set; } = -1;
    public int Carry { get; set; } = -1;
}

internal sealed class CrewState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public bool Alive { get; set; }
    public bool Aboard { get; set; }
    public bool Extracted { get; set; }
    public int Banked { get; set; }
    public float Sink { get; set; }
    public float Air { get; set; }
    public List<int> Carry { get; set; } = new();
}

internal sealed class LootState
{
    public int Id { get; set; }
    public byte Kind { get; set; }
    public int Value { get; set; }
    public float Weight { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public int Carrier { get; set; }
    public bool Banked { get; set; }
}
