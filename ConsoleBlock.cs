using HarmonyLib;
using Il2Cpp;

namespace LethalCustard;

[HarmonyPatch(typeof(Volume), nameof(Volume.Update))]
internal static class ConsoleBlock
{
    private static bool Prefix(Volume __instance)
    {
        if (LethalCustardMode.Current == null)
        {
            return true;
        }

        var panel = __instance.OAMGNACLAKF;
        if (panel && panel.gameObject.activeSelf)
        {
            panel.gameObject.SetActive(false);
        }

        var hint = __instance.transform.Find("Canvas/Hint");
        if (hint && hint.gameObject.activeSelf)
        {
            hint.gameObject.SetActive(false);
        }

        return false;
    }
}
