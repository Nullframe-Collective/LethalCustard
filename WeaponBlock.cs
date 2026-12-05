using HarmonyLib;
using Il2Cpp;

namespace LethalCustard;

[HarmonyPatch(typeof(WeaponScript), nameof(WeaponScript.Update))]
internal static class WeaponBlock
{
    private static bool Prefix(WeaponScript __instance) =>
        LethalCustardMode.Current == null || LethalArmory.Allows(__instance ? __instance.KDDKDLDJFNN : null);
}
