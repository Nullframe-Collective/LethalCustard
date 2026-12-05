using HarmonyLib;
using Il2Cpp;

namespace LethalCustard;

[HarmonyPatch(typeof(PlayerAnimation), "Update")]
internal static class AnimationGuard
{
    private static bool Prefix(PlayerAnimation __instance)
    {
        if (!__instance)
        {
            return false;
        }

        MecanimControl control = __instance.BIOGLFJLMGJ;
        return control && control.HDPANADHNEE != null && __instance.DBEBBKDJLHA;
    }
}
