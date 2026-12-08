using Il2Cpp;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Transporting.Relay;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalCustard;

internal static class GameAccess
{
    internal static NetworkManager Network => NetBootstrap.KDJGMPKBLCC?.BAGELCPFEGH;
    internal static RelayTransport Relay => NetBootstrap.KDJGMPKBLCC?.DMEPNGDPGAC;

    internal static int LocalId
    {
        get
        {
            var connection = Network ? Network.ClientManager.Connection : null;
            return connection != null && connection.IsAuthenticated ? connection.ClientId : -1;
        }
    }

    internal static string Name(PlayerNetworkController player) => player ? player.HMKEFOECPFH ?? "" : "";

    internal static PlayerDamage Damage(PlayerNetworkController player) => player ? player.PLJLMLNEJPH : null;

    internal static float Health(PlayerDamage damage) => damage ? damage.MKIONEGFBAH : 0f;

    internal static void Kill(PlayerNetworkController player)
    {
        PlayerDamage damage = Damage(player);
        if (damage && Health(damage) > 0f)
        {
            damage.ACGICCAKIJN(Mathf.Max(Health(damage), 100000f), null);
        }
    }

    internal static void Hurt(PlayerNetworkController player, float amount)
    {
        PlayerDamage damage = Damage(player);
        if (damage && Health(damage) > 0f && amount > 0f)
        {
            damage.ACGICCAKIJN(amount, null);
        }
    }

    internal static CharacterController Controller(FPScontroller controller) => controller ? controller.GDNFJHHELFD : null;

    private static PlayerNetworkController[] _players = Array.Empty<PlayerNetworkController>();
    private static int _playersFrame = -1;

    // Avatar lookups run for every player in host loops, the HUD (OnGUI fires several times a frame) and audio;
    // each used to search the whole scene. The list is gathered once per frame and reused.
    internal static IEnumerable<PlayerNetworkController> Players()
    {
        if (_playersFrame != Time.frameCount)
        {
            _playersFrame = Time.frameCount;
            _players = Object.FindObjectsOfType(Il2CppType.Of<PlayerNetworkController>())
                .Select(found => found.TryCast<PlayerNetworkController>())
                .Where(found => found && found.gameObject.activeInHierarchy)
                .ToArray();
        }

        return _players.Where(found => found);
    }

    internal static PlayerNetworkController Avatar(int clientId) =>
        Players().FirstOrDefault(player => player.OwnerId == clientId && Health(Damage(player)) > 0f);

    internal static PlayerNetworkController LocalAvatar() =>
        Players().FirstOrDefault(player => player.IsOwner && Health(Damage(player)) > 0f);
}
