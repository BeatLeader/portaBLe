using Microsoft.EntityFrameworkCore;
using portaBLe.Refresh;
using System.Text.Json;
using static portaBLe.Balance.Reweighting.ReweightSettings;

namespace portaBLe.Balance.Reweighting;

// The only tool that changes ratings from scores. It scales each map's acc rating (and its SS / FS / SF ones) so the map is worth
// about as much to players (WorthMeasure) as other maps of its kind, without moving the balance between kinds of maps.
// docs/acc-reweighter.md explains the steps and the settings.
//
// The multipliers are stored in Leaderboard.AccReweight, and each run starts again from the ratings without them. The scores
// must be refreshed afterwards (RatingPipeline.Rescore).
public static class AccReweighter
{
    public const string FileName = "acc-reweight.json";

    public static async Task Run(AppContext dbContext, string webRootPath)
    {
        Console.WriteLine("Acc reweight: loading scores...");
        var context = new ReweightContext(await ScoreSet.Load(dbContext));
        var slopes = new SlopeCorrection(context);
        var starResponse = WorthResponse.ByStars(context);
        var result = new ReweightResult { GeneratedAt = DateTime.UtcNow, WorthMeasure = WorthMeasure.Label, Settings = ReweightSettings.All() };

        var (pass, strength) = ChooseStrength(context, slopes, starResponse.Relative, result);

        // The fit on every player, then the limiters. When the result fails the balance guard at the real stars: again at the lower
        // strengths of the last pass, until one passes.
        var start = new ReweightPoint { LogM = new double[context.MapCount], Balance = context.Start.Balance, GuardOk = true };
        var stored = start;
        var candidates = new Stack<double>(Strengths.Where(s => s < strength).OrderBy(s => s).Append(strength));
        ReweightTargets targets;
        Limited? worthLimited = null, topPlayLimited = null, topPlayShareLimited = null;
        do
        {
            var fit = new ReweightFit(context, slopes, starResponse.Relative, "all players");
            var fitted = Fit(context, slopes, fit, pass, candidates.Pop(), result);
            targets = fit.Targets;
            if (fitted == null) continue;

            // Scaled so they move worth at the real stars as they did in the fit
            var scaled = context.Center(fitted.LogM.Select((v, i) => v * starResponse.BaseOverReal[i]).ToArray(), context.Moves);
            worthLimited = ReweightLimiters.LimitWorth(context, fitted.With(scaled, fitted.Balance, fitted.GuardOk));
            topPlayLimited = ReweightLimiters.LimitTopPlays(context, worthLimited.Point);
            topPlayShareLimited = ReweightLimiters.LimitTopPlayShares(context, topPlayLimited.Point);
            var limited = topPlayShareLimited.Point;
            if (limited.GuardOk)
            {
                stored = limited;
                break;
            }
            result.Rejected.Add(ReweightStep.Of(limited));
            context.Log($"WARNING: strength {limited.Strength:0.00} fails the balance guard at the real stars ({string.Join(", ", BalanceGuard.Margins(context.Start.Balance, limited.Balance).Where(m => m.Left < 0).Select(m => m.Name))}), {(candidates.Count > 0 ? "trying a lower one" : "nothing changes")}");
        } while (candidates.Count > 0);

        bool changed = stored != start;
        if (changed) CheckMargins(context, stored, result);
        await Store(dbContext, context, stored.LogM);

        result.Stored = ReweightStep.Of(stored);
        result.WorthLimited = changed ? worthLimited!.Cut.Count(cut => cut) : 0;
        result.TopPlayLimited = changed ? topPlayLimited!.Cut.Count(cut => cut) : 0;
        result.TopPlayShareLimited = changed ? topPlayShareLimited!.Cut.Count(cut => cut) : 0;
        if (changed) result.Maps = ChangedMaps(context, stored, targets, worthLimited!, topPlayLimited!, topPlayShareLimited!);
        var path = Path.Combine(webRootPath, FileName);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(result));
        context.Log($"saved to {path}");
    }

    // The maps with a multiplier, the most nerfed first
    private static List<ReweightedMap> ChangedMaps(ReweightContext context, ReweightPoint stored, ReweightTargets targets,
        Limited worthLimited, Limited topPlayLimited, Limited topPlayShareLimited)
    {
        static double? Rounded(double? value) => value is double v ? Math.Round(v, 4) : null;

        var maps = new List<ReweightedMap>();
        for (int i = 0; i < context.MapCount; i++)
        {
            double multiplier = Math.Round(Math.Exp(stored.LogM[i]), 4);
            if (Math.Abs(multiplier - 1) <= 0.0005) continue;
            var leaderboard = context.Leaderboard(i);
            maps.Add(new ReweightedMap
            {
                Id = leaderboard.Id,
                Name = leaderboard.Name,
                Difficulty = leaderboard.DifficultyName,
                Mode = leaderboard.ModeName,
                Multiplier = multiplier,
                WorthBefore = Rounded(context.Start.Worth[i]),
                WorthAfter = Rounded(topPlayShareLimited.Worth[i]),
                KindWorth = Rounded(targets.KindWorth[i]),
                Target = Rounded(targets.Worth[i]),
                WorthLimited = worthLimited.Cut[i],
                TopPlayLimited = topPlayLimited.Cut[i],
                TopPlayShareLimited = topPlayShareLimited.Cut[i],
            });
        }
        return maps.OrderBy(map => map.Multiplier).ToList();
    }

    // The pass and strength whose multipliers, fitted on half the players, take the other half's worth closest to the targets: the
    // best average over the splits that passes the balance guard on all of them
    private static (int Pass, double Strength) ChooseStrength(ReweightContext context, SlopeCorrection slopes, double[] starResponse, ReweightResult result)
    {
        var splits = new List<List<ReweightPoint>>();
        for (int split = 0; split < HeldOutSplits; split++)
        {
            var random = new Random(6969 + split);
            var half = Enumerable.Range(0, context.Unweighted.PlayerCount).Select(_ => random.Next(2) == 0).ToArray();
            var fit = new ReweightFit(context, slopes, starResponse, $"held out {split + 1}/{HeldOutSplits}", half, half.Select(h => !h).ToArray());
            fit.Run(Passes);
            foreach (var point in fit.Points) point.Split = split;
            splits.Add(fit.Points);
        }
        result.HeldOut = splits.SelectMany(s => s).Select(ReweightStep.Of).ToList();

        // Every split tries the same passes and strengths, in the same order
        var summary = Enumerable.Range(0, splits[0].Count)
            .Select(k => splits.Select(s => s[k]).ToList())
            .Select(points => (points[0].Pass, points[0].Strength, HeldOut: points.Average(p => p.HeldOutSpread!.Value), GuardOk: points.All(p => p.GuardOk)))
            .ToList();
        var passing = summary.Where(k => k.Pass > 0 && k.GuardOk).ToList();
        var chosen = (passing.Count > 0 ? passing : summary).MinBy(k => k.HeldOut);
        context.Log($"held-out distance to the targets lowest at pass {chosen.Pass} strength {chosen.Strength:0.00} ({summary[0].HeldOut:0.0000} -> {chosen.HeldOut:0.0000}){(chosen.GuardOk ? "" : ", no point passes the guard")}");
        return (chosen.Pass, chosen.Strength);
    }

    // The fit on every player and its slope correction. Null: nothing better than the start passes the balance guard.
    private static ReweightPoint? Fit(ReweightContext context, SlopeCorrection slopes, ReweightFit fit, int passes, double strength, ReweightResult result)
    {
        var end = fit.Run(passes, passes > 0 ? strength : null);
        result.Fit = fit.Points.Select(ReweightStep.Of).ToList();
        var fitted = end.GuardOk ? end : fit.Points.Where(p => p.GuardOk).MinBy(p => p.Balance.WorthSpread)!;
        if (fitted.Pass == 0)
        {
            context.Log($"WARNING: no point of the fit passes the balance guard, nothing changes");
            return null;
        }
        context.Log($"keeping pass {fitted.Pass} strength {fitted.Strength:0.00}: {fitted.MapsChanged} maps changed, mean change {fitted.MeanChange * 100:0.0}%");
        var tried = new List<ReweightPoint>();
        var corrected = slopes.Search(fitted, tried);
        result.SlopeCorrections.AddRange(tried.Select(ReweightStep.Of));
        return corrected;
    }

    private static void CheckMargins(ReweightContext context, ReweightPoint stored, ReweightResult result)
    {
        var margins = BalanceGuard.Margins(context.Start.Balance, stored.Balance);
        result.GuardMargins = margins.ToDictionary(m => m.Name, m => Math.Round(m.Left, 5));
        context.Log($"balance guard margins at the real stars: {string.Join(", ", margins.Select(m => FormattableString.Invariant($"{m.Name} {m.Left:0.0000}")))}");
        var close = margins.Where(m => m.Left < GuardMarginWarning * m.Tolerance).Select(m => m.Name).ToList();
        if (close.Count > 0) context.Log($"WARNING: close to failing the balance guard ({string.Join(", ", close)}): a small change to the balance may reject or weaken the reweight");
    }

    // The multipliers, and the acc ratings and stars they give
    private static async Task Store(AppContext dbContext, ReweightContext context, double[] logM)
    {
        var index = Enumerable.Range(0, context.MapCount).ToDictionary(i => context.Leaderboard(i).Id);
        foreach (var lb in await dbContext.Leaderboards.Include(l => l.ModifiersRating).ToListAsync())
        {
            if (!index.TryGetValue(lb.Id, out int i)) continue;
            var acc = context.AccRatings(i, logM[i]);
            lb.AccReweight = (float)Math.Exp(logM[i]);
            lb.AccRating = acc.Nomod;
            if (lb.ModifiersRating != null) (lb.ModifiersRating.SSAccRating, lb.ModifiersRating.FSAccRating, lb.ModifiersRating.SFAccRating) = (acc.SS, acc.FS, acc.SF);
            RatingMath.SetStars(lb);
        }
        await dbContext.SaveChangesAsync();
    }
}
