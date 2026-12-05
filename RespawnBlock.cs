using HarmonyLib;
using Il2Cpp;

namespace LethalCustard;

[HarmonyPatch(typeof(RagdollController), "IBDOAFPNPGJ")]
internal static class RespawnBlock
{
    private static bool Prefix(RagdollController __instance) =>
        !__instance || !__instance.HEPBEAEONFH || LethalCustardMode.Current?.CanRespawn != false;
}
