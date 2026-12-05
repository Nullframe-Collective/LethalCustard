using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace LethalCustard;

[HarmonyPatch(typeof(MultiplayerChat), nameof(MultiplayerChat.Update))]
internal static class ChatBlock
{
    internal static bool Blocking => LethalCustardMode.Current is { TerminalOpen: true };

    internal static void Close(MultiplayerChat chat)
    {
        if (!chat)
        {
            return;
        }

        chat.KEEECNNCEJJ = false;
        if (chat.AFPJEBCBBEF && chat.AFPJEBCBBEF.isFocused)
        {
            chat.AFPJEBCBBEF.DeactivateInputField();
        }
    }

    private static bool Prefix(MultiplayerChat __instance)
    {
        if (!Blocking)
        {
            return true;
        }

        Close(__instance);
        return false;
    }
}

[HarmonyPatch(typeof(MultiplayerChat), nameof(MultiplayerChat.OnGUI))]
internal static class ChatGuiBlock
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(MultiplayerChat __instance)
    {
        if (!ChatBlock.Blocking)
        {
            return;
        }

        ChatBlock.Close(__instance);
        Event current = Event.current;
        if (current != null && current.type is EventType.KeyDown or EventType.KeyUp)
        {
            current.Use();
        }
    }

    private static void Postfix(MultiplayerChat __instance)
    {
        if (ChatBlock.Blocking)
        {
            ChatBlock.Close(__instance);
        }
    }
}
