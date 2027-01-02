# Acc reweighter

`Balance/Reweighting`. The only tool that changes ratings from scores. It scales each map's acc rating (and its SS / FS / SF ones) so
the map is worth about as much to players as other maps of its kind. What "worth" means: [worth.md](worth.md).

Run it with `accreweight rescore <file.db>`. It writes the multipliers to `Leaderboard.AccReweight` and a report to
`wwwroot/acc-reweight.json`. Each run starts again from the ratings without multipliers, and re-rating can keep them or clear them.

## Steps

1. **Targets** (`ReweightTargets`). Worth is fitted on what tells a map's kind: pass and tech pp shares, predicted acc, OneSaber and star
   range. The fit is what the kind is worth. Each map's target is `Applied` of the way from its worth to that. An imbalance between
   kinds of maps is left alone: that's for the pp formula and the balance tuner.
2. **Choosing how far to fit** (`AccReweighter.ChooseStrength`). The fit runs on half the players and is checked on the other half, over
   `HeldOutSplits` splits. This picks the pass and strength the data supports.
3. **Fit** (`ReweightFit`) on every player, up to that point. Maps keep their stars without multipliers, so worth follows the map's pp
   alone. At the real stars the balance is too non-linear to fit.
4. **Slope correction** (`SlopeCorrection`). Correcting single maps drifts the balance between kinds of maps by itself. One term per slope
   (pass share, tech share, predicted acc) on every map's multiplier takes it back.
5. **Limiters** (`ReweightLimiters`), at the real stars.
6. **Balance guard** (`BalanceGuard`). If the result made the balance worse than the tolerances allow, lower strengths are tried, then
   nothing changes.

The median map around each map's stars (`CenterBandwidth`) stays at x1. Median and not mean, because what only moves maps one way (low star
tolerance, limiters) shifts the mean, and removing that would move every map around those stars. Stars enter the kind fit and the slope
correction as a line through every whole star (`ReweightContext.StarFeatures`), not one step per star range.

## Settings

| Setting | Why |
|---|---|
| `Applied` 0.7 | The full correction was too strong for players. It's part of the targets: later passes undo the first one's drift, so scaling the finished fit instead would drift the balance more than the whole. |
| `CenterBandwidth` 0.5 | Stars around a map whose median is kept at x1. Wider than worth's reference (0.225), so what it takes out is what worth can't see anyway. |
| `Strengths` | Fixed steps oscillate, because worth responds non-linearly. About 1.3 closes a map's gap in one pass. |
| `MinNotes` 115 | Short maps have a low worth because players can't reach the steep top of their curve, not because of their acc rating. A buff would only raise what a 100% pays. |
| `MinWorthScores` 40 | Under it the gap is all noise. |
| `NoiseDeadZone`, `NoisePerScore` | A gap is shrunk by gap² / (gap² + (dead zone x noise)²), with noise = `NoisePerScore` / sqrt(scores). |
| `MaxChange`, `LargeGapMaxChange` | `MaxChange` alone held back the maps furthest off. Higher values make stars jump too far. |
| `LowStarTolerance`, `LowStarMaxChange` | A nerf cuts every score of a map alike, and pushed acc players' best low star plays off their profile's first page. |
| `GuardTolerance`, `GapTolerance` | About 4x the measurement noise of the noisiest slope and gap. |
| `WorthLimit` 0.025 | About the worth spread after a reweight. Without it, maps whose stars jump pass their neighbours. |
| `TopPlayMarginPp` 10 | Only what a buff adds is limited: many maps are far over their players' second best without one, and capping those failed the guard. |
| `TopPlayTopScores` 10 | A score far down a leaderboard being its player's best says the player hasn't played harder maps. |
| `TopPlayShareRatio` 3 | Catches maps that are many players' best play, which the worth measure misses. |

## Tried and dropped

- Judging strengths by the worth spread instead of the distance to the targets: pulls maps past the target of their kind.
- The slope correction at the real stars: restores the slopes, but moves maps by their kind rather than their gap.
- Aiming the fit at the start's slopes minus the real stars' drift, or freezing stars at the last fit's: the drift grows with the correction,
  or maps without a gap get moved.
- Centering star ranges on their mean: see above.
- Centering each star range on its median, and one indicator per range in the kind fit: a range moved as a block shows at its edges
  against worth's smooth reference, so the fit buffed the top of every range and nerfed the bottom (+-1.5%), and maps bunched at whole
  stars.
