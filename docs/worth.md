# Worth and the balance tools

## Worth

`Balance/WorthMeasure.cs`, `Balance/PlayerAdjustedFit.cs`. How much a map pays the same players compared with their other maps, relative to
maps of the same stars. 0 is average, +0.2 is 20% more.

    log pp = skill(player, half year) + generosity(map) + distance(map stars - player level)

- **Skill** is per half year, because players improve and recent maps would look generous.
- **Distance** removes how far under their level a map is for its players.
- **Level** is the 5th hardest map among a player's 50 best scores: one lucky pass doesn't raise it, and top players still reach the hardest
  maps.
- Maps more than 0.45 stars above the player's level don't count. There's no limit below: one hides the high paying scores on easy maps.
- **Quantile 0.75**, not the mean: each player's better efforts are what their pp is made of. The mean follows low effort scores too, which made
  long maps look generous though top players get no more from them.
- Generosity is then compared with maps of the same stars, and with maps first played around the same time. Older maps are grinded longer,
  which the ratings can't fix.

SS, FS and SF scores count for the map's speed modifier worth, at that modifier's stars. NF counts for none.

Measured before and dropped: Megametric75 (low acc survivors on hard maps skew it) and the average pp / top pp of players at the map's level
(hardly reacts to rating changes). `Leaderboard.Megametric*` are still stored for the site.

## Balance tuner

`balancetune <file.db>`. Suggests the constants that make worth independent of what each controls. It never writes to the database: for
every value tried, the stored ratings are transformed (`RatingsTransform`) and every score and player is scored again in memory.

| Constant | Where | Balanced on |
|---|---|---|
| `PassCalibration` | Analyzer `PassRating.Scale` | pass pp share |
| `TechWeight` | `PpFormula.TechWeight` | tech pp share |
| `OneSaberNerf` | Analyzer `PassRating.OneHandNerf` | OneSaber vs Standard maps of the same stars |
| `AccOffset` | `AccRating.Offset` | highest vs lowest predicted acc |
| `EbpmSlope` | `AccRating.HighEbpmSlope` | maps of 400+ peak ebpm vs others of the same stars |

`AccScale` isn't tuned: the three pp shares add up to 100%, so only two can be balanced, and scaling all three only changes the pp level.
A constant stays where it is when its target is already within 0.01, or barely reacts: the zero crossing is then decided by noise.

Hands ratios aren't stored, so `OneSaberNerf` is only simulated on OneSaber maps, though one-handed Standard maps follow it too.

### Acc shortfall check

Worth compares each map with maps of its stars, so it can't see what every map of a star range has in common: if the top of the star
range paid less than its stars, all of it would. The tuner also checks the acc rating's input against scores: each map's top 10 nomod
accuracies minus the effective acc its acc rating uses (`AccRating.EffectiveAcc`), in points, by stars, peak ebpm, pass and predicted acc.
Top players fall a little short everywhere (the acc offset absorbs it). A kind of map where they fall further short pays everyone less than
its stars say. One where they beat the effective acc pays its top players more. Groups of 8 maps or more whose median is more than
`BalanceMetrics.ShortfallTolerance` (0.25) points off the median of all maps are listed in the console and in red on the Balance Tuning page.

It's a check, not a target: it only looks at the top 10, while worth looks at every player's better efforts. When the two disagree (the hard
map correction is balanced on worth, but the top 10 beat it on 11-13 star maps), it tells where to look. It doesn't settle it.
