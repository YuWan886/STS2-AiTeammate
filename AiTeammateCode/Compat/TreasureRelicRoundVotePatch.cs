#if STS2_API_0_114_OR_LATER
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using AiTeammate.AiTeammateCode.Patches;

namespace AiTeammate.AiTeammateCode.Compat;

/// <summary>
/// 0.114 turned a Blitz chest into two relic-picking rounds: `TreasureRoomRelicSynchronizer` now
/// counts rounds (`_rounds`/`_currentRound`), and once a round's relics are awarded it clears every
/// vote and waits for the next round's votes. The AI teammate has no hand in the relic screen, so
/// nothing would ever cast that second vote and the chest would stay open forever.
///
/// `NHandImageCollection.AfterNewRelicPickingRoundStarted` is raised at the tail of
/// `NTreasureRoomRelicCollection.AnimateRelicAwards`. That tail is not a safe place to vote: with a
/// one-player chest the whole animation runs without suspending, so the callback fires synchronously
/// from inside `AwardRelics` — before `OnPicked` increments `_currentRound` and resets the votes. The
/// vote is therefore posted to the next frame, by which time the round counter and the vote table are
/// the ones the new round expects.
///
/// The whole class is version-gated because the hook only exists from 0.114 on; the older variants
/// simply do not ship it (single-round chests need no second vote).
/// </summary>
[HarmonyPatch(typeof(NHandImageCollection), nameof(NHandImageCollection.AfterNewRelicPickingRoundStarted))]
internal static class TreasureRelicRoundVotePatch
{
    [HarmonyPostfix]
    public static void AfterRoundStarted() => MainThread.Post(TreasureRoomRelicAutoPickPatch.TryVoteNextRound);
}
#endif
