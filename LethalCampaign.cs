namespace LethalCustard;

internal enum DayOutcome : byte
{
    Continue,
    QuotaMet,
    Fired
}

internal sealed class LethalCampaign
{
    internal const int DaysPerQuota = 3;

    private readonly int _startQuota;
    private readonly int _startCredits;

    internal LethalCampaign(int quota, int credits = 60)
    {
        _startQuota = Math.Max(1, quota);
        _startCredits = Math.Max(0, credits);
        Reset();
    }

    internal int Quota { get; private set; }
    internal int Progress { get; private set; }
    internal int Credits { get; private set; }
    internal int Day { get; private set; }
    internal int Cycle { get; private set; }
    internal int DaysLeft => DaysPerQuota - Day + 1;
    internal int Remaining => Math.Max(0, Quota - Progress);
    internal HashSet<string> Upgrades { get; } = new(StringComparer.Ordinal);
    internal Dictionary<int, HashSet<string>> Arsenal { get; } = new();

    internal void Reset()
    {
        Quota = _startQuota;
        Progress = 0;
        Credits = _startCredits;
        Day = 1;
        Cycle = 1;
        Upgrades.Clear();
        Arsenal.Clear();
    }

    internal DayOutcome EndDay(int banked)
    {
        banked = Math.Max(0, banked);
        Progress += banked;
        Credits += banked;
        if (Day < DaysPerQuota)
        {
            Day++;
            return DayOutcome.Continue;
        }

        if (Progress >= Quota)
        {
            Credits += (Progress - Quota) / 2;
            Quota = NextQuota(Quota, Cycle);
            Progress = 0;
            Day = 1;
            Cycle++;
            return DayOutcome.QuotaMet;
        }

        Reset();
        return DayOutcome.Fired;
    }

    internal static int NextQuota(int quota, int cycle) => (int)Math.Round(quota * 1.35 + 40 + cycle * 15);

    internal bool Owns(int player, StoreItem item) =>
        item.Upgrade ? Upgrades.Contains(item.Id) : Arsenal.TryGetValue(player, out HashSet<string> owned) && owned.Contains(item.Id);

    internal Purchase Buy(int player, StoreItem item, bool weaponsFree)
    {
        if (!item.Upgrade && !item.Gear && weaponsFree)
        {
            return Purchase.Free;
        }

        if (Owns(player, item))
        {
            return Purchase.Owned;
        }

        if (!Spend(item.Price))
        {
            return Purchase.NoCredits;
        }

        if (item.Upgrade)
        {
            Upgrades.Add(item.Id);
        }
        else
        {
            if (!Arsenal.TryGetValue(player, out HashSet<string> owned))
            {
                Arsenal[player] = owned = new HashSet<string>(StringComparer.Ordinal);
            }

            owned.Add(item.Id);
        }

        return Purchase.Bought;
    }

    internal bool Lose(int player) => Arsenal.Remove(player);

    internal bool Spend(int cost)
    {
        if (cost < 0 || cost > Credits)
        {
            return false;
        }

        Credits -= cost;
        return true;
    }
}
