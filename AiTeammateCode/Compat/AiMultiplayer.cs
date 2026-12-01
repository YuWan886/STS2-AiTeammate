using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace AiTeammate.AiTeammateCode.Compat;

/// <summary>
/// The AI teammate has no network peer of its own, but every peer simulates it locally. That means
/// every state-changing AI decision must be made EXACTLY ONCE and then applied identically on every
/// peer — otherwise the deterministic simulation diverges and the game kicks the human players.
///
/// The host owns that role ("authority"). Singleplayer/replay own it trivially.
/// Clients ("followers") never call the LLM for the AI; they wait for the host's decision and apply it.
/// </summary>
internal static class AiMultiplayer
{
    /// <summary>True on the peer that owns the AI's decisions (host / singleplayer / replay).</summary>
    public static bool IsAuthority
    {
        get
        {
            var type = RunManager.Instance?.NetService?.Type;
            return type is null or NetGameType.None or NetGameType.Singleplayer or NetGameType.Replay
                or NetGameType.Host;
        }
    }

    // Clients and replays consume the host's GameActions, including the AI's two ready actions.
    public static bool DrivesCombat => RunManager.Instance?.NetService?.Type is not (NetGameType.Client or NetGameType.Replay);

    public static bool IsCombatHost => RunManager.Instance?.NetService?.Type == NetGameType.Host;

    /// <summary>True on a client that mirrors a host-driven AI teammate.</summary>
    public static bool IsFollower => !IsAuthority;

    /// <summary>True when the current run actually talks to other peers.</summary>
    public static bool IsNetworked
    {
        get
        {
            var net = RunManager.Instance?.NetService;
            return net != null && net.IsConnected
                && net.Type is NetGameType.Host or NetGameType.Client;
        }
    }

    // The host may manage the AI while the only human is a remote client.
    public static bool RequiresDecisionSync => IsNetworked;

    public static Player? AiPlayer => AiTeammateManager.Instance.AiPlayer;
}
