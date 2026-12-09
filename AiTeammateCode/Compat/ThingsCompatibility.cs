using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace AiTeammate.AiTeammateCode.Compat;

internal static class ThingsCompatibility
{
    // Loading a save can replace ThingsJourneyActMap with a serializable map.
    public static bool HasJourneyBossRoutes(IRunState run) =>
        run.Map.SecondBossMapPoint is { } rail
        && rail.coord.row == run.Map.BossMapPoint.coord.row
        && rail.coord != run.Map.BossMapPoint.coord
        && run.Act.GetType().FullName == "STS2_Things.Acts.ThingsJourney";

    // These independent events wait for the owner's minigame result. A teammate has
    // no input peer. Use the event's own non-interactive option and settlement.
    public static int GetAutomaticEventOption(EventModel model, bool solo)
    {
        string? option = model.GetType().FullName switch
        {
            "STS2_Things.Events.ThingsBilgeMines" => "SKIM_EDGE",
            "STS2_Things.Events.ThingsMossRuneLoom" => "GATHER_SAP",
            "STS2_Things.Events.ThingsClamClaw" or "STS2_Things.Events.ThingsForestPlinko" => "LEAVE",
            // In multiplayer the host runs this shared minigame and settles every slot.
            "STS2_Things.Events.ThingsBronzeCauldron" when solo => "SHARE",
            _ => null
        };
        if (option == null) return -1;

        var suffix = ".pages.INITIAL.options." + option;
        for (int i = 0; i < model.CurrentOptions.Count; i++)
        {
            var candidate = model.CurrentOptions[i];
            if (!candidate.IsLocked && candidate.TextKey.EndsWith(suffix, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }
}
