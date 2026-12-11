using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace AiTeammate.AiTeammateCode.Compat;

#if STS2_API_0_115_OR_LATER
[HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.WaitForAllPlayersLeaving))]
#endif
internal static class MerchantExitCompat
{
#if STS2_API_0_115_OR_LATER
    private static readonly ConditionalWeakTable<MerchantRoom, Task> Shopping = new();
#endif

    internal static void StartShopping(MerchantRoom room, Func<Task> shop)
    {
#if STS2_API_0_115_OR_LATER
        Shopping.AddOrUpdate(room, shop());
#else
        MainThread.Post(() => _ = shop());
#endif
    }

    internal static Task PendingShopping(AbstractRoom? room)
    {
#if STS2_API_0_115_OR_LATER
        if (room is MerchantRoom merchant && Shopping.TryGetValue(merchant, out var purchases))
            return purchases;
#endif
        return Task.CompletedTask;
    }

#if STS2_API_0_115_OR_LATER
    [HarmonyPrefix]
    private static void Prefix(MerchantSynchronizer __instance, IRunState ____runState)
    {
        // Each peer waits for every connected seat. AI seats cannot send an exit message.
        foreach (var player in ____runState.Players)
            if (AiIdentity.IsAi(player))
                __instance.MarkPlayerLeaving(player.NetId);
    }
#endif
}
