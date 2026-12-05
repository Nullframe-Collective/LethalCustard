namespace LethalCustard;

internal readonly record struct StoreItem(string Id, string Name, int Price, string Weapon)
{
    internal bool Upgrade => Weapon == null;

    internal bool Gear => Weapon == "";
}

internal enum Purchase : byte
{
    Bought,
    NoCredits,
    Owned,
    Free
}

internal static class LethalStore
{
    internal static readonly StoreItem[] Items =
    {
        new("knife", "Knife", 40, "Knife"),
        new("shotgun", "Shotgun", 160, "MCS870"),
        new("rifle", "Assault rifle", 260, "AKM Rifle"),
        new("launcher", "Grenade launcher", 420, "Grenade Launcher"),
        new("teleporter", "Teleporter", 375, null),
        new("inverse", "Inverse teleporter", 425, null),
        new("tanks", "Diving tanks", 150, "")
    };

    internal static StoreItem? Find(string text)
    {
        string query = (text ?? "").Trim();
        if (query.Length == 0)
        {
            return null;
        }

        foreach (StoreItem item in Items)
        {
            if (item.Id.Equals(query, StringComparison.OrdinalIgnoreCase) || item.Name.Equals(query, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        foreach (StoreItem item in Items)
        {
            if (query.Length >= 3 && (item.Id.StartsWith(query, StringComparison.OrdinalIgnoreCase) ||
                item.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase)))
            {
                return item;
            }
        }

        return null;
    }

    internal static StoreItem? ById(string id) => Items.Select(item => (StoreItem?)item).FirstOrDefault(item => item.Value.Id == id);
}
