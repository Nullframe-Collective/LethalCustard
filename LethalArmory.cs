using Il2Cpp;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace LethalCustard;

internal static class LethalArmory
{
    private static readonly HashSet<string> Owned = new(StringComparer.Ordinal);
    private static float _nextApply;

    internal static bool Free { get; set; } = true;

    internal static bool Allows(string weapon) => Free || weapon != null && Owned.Contains(weapon);

    internal static bool HasAny => Free || Owned.Count > 0;

    internal static void Set(IEnumerable<string> storeIds)
    {
        Owned.Clear();
        foreach (string id in storeIds ?? Array.Empty<string>())
        {
            if (LethalStore.ById(id) is { Weapon: { Length: > 0 } weapon })
            {
                Owned.Add(weapon);
            }
        }
    }

    internal static void Reset()
    {
        Owned.Clear();
        Free = true;
    }

    internal static string Current(PlayerNetworkController avatar)
    {
        WeaponManager manager = Manager(avatar);
        return manager && manager.ODBECBKJFKJ ? manager.ODBECBKJFKJ.KDDKDLDJFNN : null;
    }

    internal static void Apply(PlayerNetworkController avatar)
    {
        if (Free || Owned.Count == 0 || Time.time < _nextApply)
        {
            return;
        }

        _nextApply = Time.time + 0.5f;
        WeaponManager manager = Manager(avatar);
        if (!manager || manager.CAFCHINFNNG == null)
        {
            return;
        }

        List<WeaponScript> scripts = manager.GetComponentsInChildren<WeaponScript>(true).ToArray()
            .Where(script => script && Owned.Contains(script.KDDKDLDJFNN))
            .GroupBy(script => script.KDDKDLDJFNN)
            .Select(group => group.First())
            .ToList();
        if (scripts.Count == 0)
        {
            return;
        }

        foreach (WeaponScript script in scripts.Where(script => !manager.CAFCHINFNNG.Contains(script)))
        {
            manager.CAFCHINFNNG.Add(script);
        }

        WeaponScript current = manager.ODBECBKJFKJ;
        if (!current || !Owned.Contains(current.KDDKDLDJFNN))
        {
            WeaponScript next = scripts[0];
            manager.MLOKLJJMBAM = manager.CAFCHINFNNG.IndexOf(next);
            manager.ODBECBKJFKJ = next;
            if (current)
            {
                manager.StartCoroutine(manager.CKHPPNDMDAH(current.gameObject, next.gameObject));
            }

            return;
        }

        for (int index = manager.CAFCHINFNNG.Count - 1; index >= 0; index--)
        {
            WeaponScript script = manager.CAFCHINFNNG[index];
            if (!script || !Owned.Contains(script.KDDKDLDJFNN))
            {
                manager.CAFCHINFNNG.RemoveAt(index);
            }
        }

        manager.MLOKLJJMBAM = Math.Max(0, manager.CAFCHINFNNG.IndexOf(current));
    }

    private static WeaponManager Manager(PlayerNetworkController avatar)
    {
        GameObject found = GameObject.Find("__Room/TrueCamera");
        WeaponManager manager = avatar ? avatar.GetComponentInChildren(Il2CppType.Of<WeaponManager>(), true)?.TryCast<WeaponManager>() : null;
        if (!manager && found)
        {
            manager = found.GetComponentInChildren(Il2CppType.Of<WeaponManager>(), true)?.TryCast<WeaponManager>();
        }

        return manager;
    }
}
