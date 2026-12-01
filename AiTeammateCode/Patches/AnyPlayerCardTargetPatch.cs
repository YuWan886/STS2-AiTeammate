using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;

namespace AiTeammate.AiTeammateCode.Patches;

// Vanilla's card validator only handles AnyEnemy and AnyAlly for an explicit target.
// Modded AnyPlayer cards also need to pass the second validation inside PlayCardAction on every peer.
[HarmonyPatch(typeof(CardModel), nameof(CardModel.IsValidTarget))]
internal static class AnyPlayerCardTargetPatch
{
    [HarmonyPostfix, HarmonyPriority(Priority.First)]
    private static void Postfix(CardModel __instance, Creature? target, ref bool __result)
    {
        if (__instance.TargetType != TargetType.AnyPlayer || !__instance.IsMutable)
            return;

        var owner = __instance.Owner;
        if (owner == null || (!Compat.AiIdentity.IsAi(owner) && owner != AiTeammateManager.Instance.AiPlayer))
            return;

        __result = target is { IsPlayer: true, IsAlive: true } && owner.Creature.CombatState is { } state
            && state.Players.Any(p => p.Creature == target);
    }
}
