using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using AiTeammate.AiTeammateCode.Compat;

namespace AiTeammate.AiTeammateCode.Decision;

internal static class AiMapVoter
{
    // Requests and the final enqueue run on the game thread. Keep the accepted request until
    // the map moves: another human can vote before the queued AI action has executed.
    private sealed record RequestState(ulong PlayerId, MapLocation Source, int Generation)
    {
        public MapCoord? HumanVote { get; set; }
    }

    private static readonly ConditionalWeakTable<MapSelectionSynchronizer, RequestState> Requests = new();

    public static void Request(Player aiPlayer, MapSelectionSynchronizer synchronizer, MapLocation source, MapCoord? fallback)
    {
        var run = RunManager.Instance;
        if (run?.NetService.Type is not (NetGameType.Host or NetGameType.Singleplayer)
            || !AiIdentity.IsAi(aiPlayer) || run.MapSelectionSynchronizer != synchronizer)
            return;

        try
        {
            var state = run.DebugOnlyGetState();
            var player = state?.GetPlayer(aiPlayer.NetId);
            if (state == null || player == null || state.MapLocation != source)
                return;

            int generation = synchronizer.MapGenerationCount;
            if (synchronizer.GetVote(player)?.mapGenerationCount == generation)
                return;

            if (Requests.TryGetValue(synchronizer, out var pending)
                && pending.Source == source && pending.Generation == generation && pending.PlayerId == player.NetId)
            {
                if (fallback.HasValue) pending.HumanVote = fallback;
                return;
            }

            var request = new RequestState(player.NetId, source, generation) { HumanVote = fallback };
            Requests.AddOrUpdate(synchronizer, request);
            _ = VoteAsync(player, synchronizer, request);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[MapVote] AI map vote request failed: {ex.Message}");
        }
    }

    private static async Task VoteAsync(Player player, MapSelectionSynchronizer synchronizer, RequestState request)
    {
        MapCoord? choice = null;
        string reason = "";
        try
        {
            // In 0.115 the last map vote starts merchant exit on every peer. Finish the host's
            // purchases and send the AI snapshot before this vote can trigger travel.
            var shopping = MerchantExitCompat.PendingShopping(player.RunState.CurrentRoom);
            if (!shopping.IsCompletedSuccessfully)
            {
                await shopping;
                if (RunManager.Instance.MapSelectionSynchronizer != synchronizer
                    || synchronizer.MapGenerationCount != request.Generation || player.RunState.MapLocation != request.Source)
                    return;
            }
            var points = ContextBuilder.GetTravelableMapPoints(player);
            if (points.Count == 1)
            {
                choice = points[0].coord;
                reason = "唯一可达节点";
            }
            else if (points.Count > 1)
            {
                using var cts = new CancellationTokenSource(DecisionService.OutOfCombatTimeoutMs);
                var descriptions = points.Select(ContextBuilder.DescribeMapPoint).ToList();
                var (index, why) = await AiTeammateManager.Instance.DecisionService
                    .DecideMapNavigationAsync(player, descriptions, cts.Token).WaitAsync(cts.Token);
                if (index >= 0 && index < points.Count)
                {
                    choice = points[index].coord;
                    reason = why;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[MapVote] AI map decision failed: {ex.Message}");
        }

        MainThread.Post(() => CastVote(synchronizer, request, choice, reason));
    }

    private static void CastVote(MapSelectionSynchronizer synchronizer, RequestState request, MapCoord? choice, string reason)
    {
        if (!Requests.TryGetValue(synchronizer, out var active) || !ReferenceEquals(active, request))
            return;

        bool enqueued = false;
        try
        {
            var run = RunManager.Instance;
            var state = run?.DebugOnlyGetState();
            if (state == null || run!.MapSelectionSynchronizer != synchronizer
                || synchronizer.MapGenerationCount != request.Generation || state.MapLocation != request.Source)
                return;

            var player = state.GetPlayer(request.PlayerId);
            if (player == null || synchronizer.GetVote(player)?.mapGenerationCount == request.Generation)
                return;

            var points = ContextBuilder.GetTravelableMapPoints(state);
            if (points.Count == 0) return;
            var destination = points.FirstOrDefault(p => p.coord == choice);
            if (destination == null)
            {
                destination = points.FirstOrDefault(p => p.coord == request.HumanVote) ?? points[0];
                reason = "使用当前可达的备选节点";
            }

            var vote = new MapVote { coord = destination.coord, mapGenerationCount = request.Generation };
            run.ActionQueueSynchronizer.RequestEnqueue(new VoteForMapCoordAction(player, request.Source, vote));
            enqueued = true;
            MainFile.Logger.Info($"[MapVote] AI voted {destination.coord} reason={reason}");
            AiTeammateManager.Instance.AiLog?.LogEvent("地图投票", $"{destination.coord} | {reason}");
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"[MapVote] AI vote failed: {ex.Message}");
        }
        finally
        {
            if (!enqueued) Requests.Remove(synchronizer);
        }
    }
}
