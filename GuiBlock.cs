using HarmonyLib;
using Il2Cpp;

namespace LethalCustard;

[HarmonyPatch]
internal static class GuiBlock
{
    [HarmonyPatch(typeof(DrawPlayerName), nameof(DrawPlayerName.OnGUI))]
    [HarmonyPrefix]
    private static bool Names() => LethalCustardMode.Current == null;

    [HarmonyPatch(typeof(AmmoDisplay), nameof(AmmoDisplay.OnGUI))]
    [HarmonyPrefix]
    private static bool Ammo() => LethalCustardMode.Current is null or { Weapons: true };

    [HarmonyPatch(typeof(WeaponCrosshair), nameof(WeaponCrosshair.OnGUI))]
    [HarmonyPrefix]
    private static bool Crosshair() => LethalCustardMode.Current is null or { Weapons: true };

    [HarmonyPatch(typeof(ThirdPersonControl), nameof(ThirdPersonControl.OnGUI))]
    [HarmonyPrefix]
    private static bool ThirdPerson() => LethalCustardMode.Current == null;
}
