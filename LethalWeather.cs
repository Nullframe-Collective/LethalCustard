namespace LethalCustard;

internal enum Weather : byte
{
    Clear,
    Rainy,
    Foggy,
    Flooded,
    Stormy,
    Eclipsed
}

internal enum DayStage : byte
{
    Morning,
    Afternoon,
    Evening,
    Night
}

internal static class DayClock
{
    internal const float DaySeconds = 700f;
    internal const int StartMinute = 7 * 60 + 40;
    internal const int EndMinute = 24 * 60;
    internal const int AfternoonMinute = 15 * 60;
    internal const int EveningMinute = 17 * 60 + 30;
    internal const int NightMinute = 22 * 60;
    internal const int WarningMinute = 23 * 60;
    internal const int FloodPeakMinute = 17 * 60;
    internal const float FloodPeak = 9.5f;
    internal const float FloatDraft = 0.3f;

    internal static float Minute(float elapsed) =>
        StartMinute + Math.Clamp(elapsed / DaySeconds, 0f, 1f) * (EndMinute - StartMinute);

    internal static float MinuteLeft(float timeLeft) => Minute(DaySeconds - timeLeft);

    internal static DayStage Stage(float minute) => minute switch
    {
        < AfternoonMinute => DayStage.Morning,
        < EveningMinute => DayStage.Afternoon,
        < NightMinute => DayStage.Evening,
        _ => DayStage.Night
    };

    internal static string Text(float minute)
    {
        int total = Math.Clamp((int)minute, 0, EndMinute);
        int hour = total / 60 % 24;
        int shown = hour % 12 == 0 ? 12 : hour % 12;
        return $"{shown}:{total % 60:00} {(hour < 12 ? "AM" : "PM")}";
    }

    internal const int MaxMonsters = 35;
    internal const int MaxEclipse = 50;

    internal static int Cap(Weather weather) => weather switch
    {
        Weather.Eclipsed => MaxEclipse,
        Weather.Flooded => 28,
        Weather.Rainy or Weather.Stormy => 32,
        _ => MaxMonsters
    };

    internal static int EclipseCap(Random random) => MaxMonsters + random.Next(MaxEclipse - MaxMonsters + 1);

    internal static int Target(float minute, Weather weather, int eclipseCap = MaxEclipse)
    {
        int cap = Cap(weather);
        if (weather == Weather.Eclipsed)
        {
            cap = Math.Clamp(eclipseCap, MaxMonsters, MaxEclipse);
            float rise = Math.Clamp((minute - StartMinute) / (NightMinute - StartMinute), 0f, 1f);
            return Math.Min(cap, 15 + (int)MathF.Round(rise * (cap - 15)));
        }

        float share = minute switch
        {
            < 10 * 60 => 0.2f,
            < 12 * 60 => 0.3f,
            < AfternoonMinute => 0.4f,
            < EveningMinute => 0.6f,
            < 20 * 60 => 0.8f,
            < NightMinute => 0.9f,
            _ => 1f
        };
        return Math.Clamp((int)MathF.Round(cap * share), 1, cap);
    }

    internal static float FloodLevel(float minute)
    {
        float rise = Math.Clamp((minute - StartMinute) / (FloodPeakMinute - StartMinute), 0f, 1f);
        return -2.2f + rise * (FloodPeak + 2.2f);
    }

    internal static Weather Roll(Random random)
    {
        int roll = random.Next(100);
        return roll switch
        {
            < 46 => Weather.Clear,
            < 58 => Weather.Rainy,
            < 70 => Weather.Foggy,
            < 80 => Weather.Flooded,
            < 92 => Weather.Stormy,
            _ => Weather.Eclipsed
        };
    }

    internal static string Name(Weather weather) => weather switch
    {
        Weather.Rainy => "RAINY",
        Weather.Foggy => "FOGGY",
        Weather.Flooded => "FLOODED",
        Weather.Stormy => "STORMY",
        Weather.Eclipsed => "ECLIPSED",
        _ => "CLEAR"
    };

    internal static bool Metal(LootKind kind) => kind is not (LootKind.Custard or LootKind.Tape);
}

internal sealed class Exposure
{
    internal const float SinkSeconds = 7f;
    internal const float DrownSeconds = 9f;
    internal const float TankSeconds = 45f;

    private float _sink;
    private float _air;

    internal float Sink => _sink;

    internal float Air => _air;

    internal bool Step(float seconds, bool inSand, bool underWater, float drownSeconds = DrownSeconds)
    {
        _sink = inSand ? Math.Min(1f, _sink + seconds / SinkSeconds) : Math.Max(0f, _sink - seconds / 1.5f);
        _air = underWater ? Math.Min(1f, _air + seconds / Math.Max(1f, drownSeconds)) : Math.Max(0f, _air - seconds / 2f);
        return _sink >= 1f || _air >= 1f;
    }

    internal void Reset()
    {
        _sink = 0f;
        _air = 0f;
    }
}
