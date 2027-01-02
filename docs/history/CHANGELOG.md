# Changelog: portaBLeRebalancer

The `loloppe-rebalancer` branch of portaBLe, plus the rating changes in the RatingAPI and Analyzer submodules. The Acc AI
model comes from `beatsaber-replays-ai-2`.

The goal is ratings that never need scores at rating time. Scores, replays and fail attempts are used offline, to fit and
validate constants. The one exception is the acc reweighter (below), the only tool that changes ratings from scores.

## prod-base

Production's ratings (`8fdeafc`, the 2026-12-19 dump's, with RatingAPI `757d5d9`, Analyzer `e3b5ec5`, Parser `aa9a24d`) and
these from dev-cleanup, which don't change the ratings. The rating changes of the dev-cleanup sections below (Acc AI models,
corrections, curves, miss cost, OneSaber corrections, speed weighted tech, the rating cache) are not on this branch.

- The Balance Goals page and `goals`, computed in `rescore` too. The goals measure against the predicted acc (production has no
  miss cost) and read the slider share back from production's curve.
- The balance tuner's tech weight by rank band, and the acc shortfall check.
- `quick` rescores, `reaccai`, `accaieval` and `accaicheck` (the embedded model only: the `ACCAI_MODEL` override is in RatingAPI
  after production's).
- The acc reweighter centered on the maps around each map's stars instead of its star range.
- RatingAPI `757d5d9` (`prod-njs`, 2027-01-02): `089f26e` with Analyzer back to `e3b5ec5`, production's parity model trained with the
  NJS. `089f26e` pinned `47372b4`, whose parity model doesn't use the NJS, so prod-base didn't rate like production.
- Goal 2 weighted as in the player's total pp, with Good / Watch 0.25 / 0.15 fitted on Prod without the acc reweighter.
- Databases (on S3): Prod `db-20270102162630-7724`, the 2026-12-19 dump rerated with prod-base without the reweighter, and Prod (AR)
  `db-20270102162721-9890`, BeatLeader's own ratings. Checked on 12 maps against BeatLeader's live API: the same pass, tech and
  predicted acc, and acc (AR: exactly; Prod: without the reweighter's multipliers). `db-20261109002953-6383` / `-3939` (November's
  Dev Acc) have other pass and predicted acc ratings.
- Worth for the highest star maps (`Fit.CeilingPlayers` 100).
- Clicking a dot on the score graphs opens its leaderboard.
- `global.json` pins the .NET 9 SDK: .NET 11's Razor doesn't compile the Balance Goals page.

## Acc AI model_sleep_bl_new (dev-cleanup)

- The built-in Acc AI (`RatingAPI/model_sleep_bl.onnx`) is now `model_sleep_bl_new.onnx`. The previous one is
  `model_sleep_bl_win32_alibi_final_longmapfix.onnx`. `accaieval` against it (`exp-accai-old` / `exp-accai-new`), on the scores
  without misses of 3,868 maps: map error 7.19% -> 5.00% of the lost acc (paired [-2.43, -1.95], noise floor 1.25%), better on
  every kind of map, most on those whose top 50 get 99%+ (45 maps, 31.5% -> 19.6%) and under 150 notes (20.0% -> 14.0%). Tech
  (-0.35, [-0.87, +0.20]) and the 23 extreme maps are about the same. Both still expect more lost acc on the 99%+ maps than
  players have (bias +27% / +16%).
- `Tech.LinearWeight` 0.1 (new): linear swings (straight back along the previous swing, after a linear one) keep 10% of their
  wrist work. A stream holds the wrist at one angle, but its small strain (a vertical swing is 22.5 degrees off the neutral
  angle) times the speed weight made 76-81% of the tech of fast linear maps: Saw-Saw. ExpertPlus 3.36 -> 7.75 (extreme), 414
  PER SPEED 3.44 -> 7.29. Rerated (`exp-lin-w01`, tech level matched again: x 1.15, Tech.Scale 22 -> 25.3): Saw-Saw. 3.22 (speed), 414 PER SPEED 2.65,
  Childchewer 7.06 -> 4.56, Thunder 8.20 -> 9.39, QUEEN 7.61 -> 8.75; kinds' mean gap 1.32 -> 1.26, 6-13 star ceiling 1.33% ->
  1.32%, ranks 1000-20000 with a #1 under 4 stars 71 -> 67, Quiet Water 597. Worse: progression of the top 100 0.507 -> 0.476
  (mean 0.529 -> 0.522). Weights 0.5 / 0.25 / 0 left Saw-Saw at 5.38 / 4.06 / 2.69 (`exp-lin-w05`, `-w025`, `-w0`).
- Corrections checked again, each turned off on its own against a rerate with the current code (`exp-corr-base`, `exp-corr-*`,
  `sweep-tech/corr.sh`). Still needed: hard map, easy map, OneSaber, hit distance, high ebpm and hard swing (acc rating); slider
  tilt (20-40% slider maps +4.7% without it), easy top, easy lift, low note, very low note and short map (curves); pass acc, mid
  star top (6-13 star ceiling 3.71% without it), acc map top bonus, pass top, low star bonus and acc curve power (pp formula);
  speed blend, one hand nerf, linear pass bonus and sustained jumps (Godspeed Expert above its Expert+ again without it).
- Removed: the high pass acc correction (its 20 maps +0.8% -> -0.6%, kinds' mean gap 1.23 -> 1.12 without it), the high tech
  acc correction and the top multiplier's tech part (both already 0), and the tech pp top compression (`TechTopKnee` /
  `TechTopSlope`; tech pp is `TechWeight` x tech). All together (`exp-corr-final`): kinds' mean gap 1.23 -> 1.16, progression
  0.522 -> 0.532 (top 100 0.476 -> 0.508), 6-13 star ceiling 1.32% -> 1.36%, nearly unused maps 30 -> 26, Quiet Water 597.
  Worse: plays above 800pp 7 -> 9 (top play 827 -> 841), pass 14.5+ maps +0.8% -> -1.4% (20 maps), OneSaber in top 10s
  2,037 -> 2,399 (p99 1.078 -> 1.090).
- `Tech.Power` / `Tech.Pivot` (new, off): the tech as Pivot x (tech / Pivot)^Power. 0.8 around 6 (`exp-curve-p08`): median 3.94
  -> 4.28, top 23.7 -> 18.0, as the pass factor's ratings (4.28, 17.4); with the tech pp refitted to keep each map's tech pp
  (`exp-curve-p08pp`) kinds' mean gap 1.26 -> 1.14, without it 1.36 and progression 0.522 -> 0.511.
- `PassRating.OneHandNerf` and `LinearBonusSlope` are settings (`Pass.*`).
- Smoother pp curves (each map's pp by acc, scanned every 0.05% from 88% for slope breaks): no jumps before or after, but
  - slider tilt: `distance = SliderTiltRange x tanh(acc - predicted acc / SliderTiltRange)` instead of a clamp at +-1.5 points
    (the slope changed by up to x1.80 there on slider-heavy maps);
  - pass acc multiplier: its 0.8 floor rounded over `PassAccFloorWidth` 0.1 (x1.61 -> x1.07, at 88-94% on most maps);
  - curves stored every 0.1% below 95% instead of 0.5% (x1.57 -> x1.23; databases about 70 MB larger);
  - `CurveRow.IsDefault` checks C: the 95.5% row differs from the default only by C, so the 6 maps predicted under it got the
    base table with straight lines (steps of x1.4-1.6 at 99.25 / 99.5 / 99.75%; their stars move by 0.01);
  - easy lift from `EasyLiftBelow` 0.25 points under the predicted acc (x1.31 -> x1.07). Ranks 1000-20000 with a #1 under 4 stars
    66 -> 72; starting at the predicted acc with a wider range brought the 3-4.5 star dip back (p99 599 -> 576).
  Together (`exp-smooth-below0.0025`): kinds' mean gap 1.16 -> 1.03, progression 0.532 -> 0.533, 6-13 star ceiling 1.36% ->
  1.44%, 8 plays above 800pp (top 839), Quiet Water 597. Left: the top of the ~96% predicted maps bends at 99.5-99.7% (up to
  x1.65, where the shaped curve meets the base), far above any score on them.
- Most corrections removed, to start again from the bare formula and fix only what's shown to be wrong. Kept: the Analyzer's (one
  hand nerf, linear pass bonus, sustained jumps, linear tech weight), the slider tilt and the speed blend (its few notes part now
  has its own `SpeedBlend.FewNotesStart` 450). Removed: the effective acc corrections (hard map, easy map, OneSaber, hit
  distance, high ebpm) and the hard swing multiplier (acc rating = Scale / base curve(predicted acc + Offset)); the curve table
  (every map gets the base curve, with the slider tilt), easy top, easy lift, low note, very low note and short map nerfs; pass
  acc, pass top, acc curve power, mid star top, acc map top bonus, high star taper and low star bonus (pp = (pass + acc + tech pp)
  x PpMultiplier, stars = pp at 96% / StarDivisor). The tuner's `EbpmSlope` and the `ppshape` command went with them; the Curve
  Explorer only shows the base curve and slider tilt now. Against `exp-cache2` (the code before, `exp-nocorr`): the balance
  tuner's worth targets are all within 0.01 without retuning (pass slope +0.002, tech slope +0.006, predicted acc gap +0.004,
  400+ ebpm gap -0.005; only OneSaber is off, which the next Acc AI fixes), worth by kind of map within +-1.7%. Worse on the
  balance goals: kinds' mean gap 1.03 -> 2.43 (acc-heavy -4.2%, fast +3.6%), Quiet Water 597 -> 687, ranks 1000-20000 with a #1
  under 4 stars 72 -> 83, stars 6-10% lower. Plays above 800pp 8 -> 9.
- The Balance Goals' star ceiling (top 10 players' best 10 plays in each star range) grows with the number of maps in the range:
  cut to 60 random maps in every range (`sweep-tech/ceiling.py`), the code before went from 595pp at 3-4 stars to 708 at 12-13
  (+19%), where the full ranges looked flat (1.44% from 6 to 13). Its 400-600 map ranges get +80-100pp from their count alone, the
  80 maps of 12-13 stars +6. The corrections that flattened it paid the high star ranges, which have few maps, more per map.
- The Balance Goals page explains each goal in plain words and judges it Good / Watch / Off (docs/balance-goals.md, "Verdicts"),
  with a summary at the top, the two databases in their own columns, and the details (least used maps, rank ranges, worst maps)
  folded away.
- Balance Goals: goal 5, each map's curve (`Balance/CurveCheck.cs`, docs/balance-goals.md): the top 1000 players' top acc against
  the predicted acc (level), and worth by rank range (shape). The star ceiling also with 40 random maps per range. First results,
  `exp-cache2` / `exp-nocorr`: top players 0.5 / 1.1 points short of the prediction at 12-13 stars and on maps predicted under
  96%; slider-heavy maps (share 0.3+) pay ranks 1-1000 3.4% / 5.0% less than ranks 1001-20000 against maps of their stars, and
  maps under 150 notes 3.4% / 2.5% less; no kind of map or predicted acc range is off in shape. Ceilings at 40 maps rise with
  the stars, -13% at 4-5 to +8.5% at 12-13 against 6-13 (code before).
- `sweep-tech/simulate.py`: what top players' scores on the hardest maps should be from each one's own trend (75th percentile
  acc by predicted acc, a line, stable players only). Its error where the scores are mature (extrapolated half a point): -0.2 to
  -0.3 points. Under 96% predicted, players are 1.0 point under their trend (best scores -0.7 at 12-13 stars, -1.6 at 13-14), and
  their trends put the best scores 0.5-1.1 points above the prediction there. Not settled whether it's the scores or the maps:
  around 11 stars the gap doesn't close with map age, and under 96% there are too few maps to tell.
- Balance Goals, goal 7: the Acc AI's modifier predictions and the modifiers' share of the very top plays. "No corrections"
  (`db-20261228175819-8313`): the pp of modifier plays is computed right (their own ratings only), and they pay less than nomod on
  average (the top 1000's best FS / SF play 12-39% under the best nomod one on the same map), but the top players lose 2-4 times
  the acc the Acc AI predicts (median miss FS -0.7 to -2.4 points, SF -0.5 to -2.3, SS -1.4 to -2.2 where it predicts SS 0.3-0.4
  easier); part of it is that fewer players pick a modifier. Its modifier predictions are also noisier map to map (99th percentile
  of worth at 6-10 stars: FS +9.6%, SF +9.9%, nomod +7.1%), so the best players find the maps it rates too hard: Let Mom Sleep Hard
  SF 98.82% against 98.66% nomod, 865pp against 625. Above 780pp, 13 of 28 plays have a modifier (15% of the top 100 players'
  plays); SS is 5 of the best 30 for 0.8% of the plays. For the next Acc AI, no correction.
- `SpeedBlend`: the low-star blend (`MidStars`, `WidthBelow`, `WidthAbove`, `MinShare`, `MaxShare`) removed. The new Acc AI predicts
  SF only 0.18 points under nomod on maps under 4 stars (x1.07 stars), so it changed little: SF worth under 4 stars -9.3% -> -7.3%,
  4-6 stars -4.8% -> -2.1%, FS 4-6 stars -1.0% -> +0.1%. Let Mom Sleep SF 849 -> 865. The few-notes blend stays.
- Balance Goals: goal 8, pass and tech make up for the Acc AI (`CurveCheck.Compensations`). `exp-base2` (no corrections,
  TopScale 0.5, the SS fix, no low-star blend): against maps predicted within the same half point, the fastest 20% (pass rating)
  beat the prediction by +0.08 points against all maps, the slowest -0.13, the most technical -0.06, the highest peak ebpm +0.01:
  the new Acc AI doesn't predict fast or tech maps too easy for the top players. Worth within 2% for every group (pass top /
  bottom 20%: +1.5 / -1.9% for ranks 1-1000, +0.5 / -0.9% for 1001-20000).
- `Curve.TopScale` 0.5 by default (Quiet Water 100% 606pp). The Curve Explorer and the leaderboard page draw the scaled base curve.
- Balance Goals: goal 6 is a flat ceiling from 6 stars, with the ranges under 6 stars below it (stepping stones); 800pp is only
  shown for reference. Goal 7, speed modifiers (`Balance/SpeedCheck.cs`). `exp-top50ss` (no corrections, TopScale 0.5, the SS fix):
  FS and SF are within 3% of nomod from 6 stars (FS +0.7 to +2.9%, SF +0.7 to +2.7%), SS -0.5 to -1.1%; under 6 stars they pay less
  than nomod plays of the same stars: SF -9.3% under 4 (top 1000: -11.7%), -4.8% at 4-6; FS -6.6% under 4. Without the low-star
  blend (`Speed.MinShare` 1): SF -7.3% / -2.1%, FS -5.6% / +0.1%, so the blend isn't what makes them pay less: the Acc AI itself
  predicts SF only 0.18 points under nomod on maps under 4 stars (SF stars x1.07), and players lose more. Top 1000: their 5 best
  modifier plays pay 12-35% less than their 5 best nomod plays on the same maps; FS is 10% of their best 20 plays and 6.7% of all.
- `SpeedBlend`: the few-notes blend only for faster modifiers (FS, SF). It also pulled SS toward nomod, so SS plays on short
  maps, which are easier, were paid as nomod ones: Wheels on the Bus (68 notes) SS 828 -> 810pp; SS stars of maps under 450 notes
  4.27 -> 4.15 on average.
- `Curve.TopScale` (new, default 1): multiplies the base curve's rise above `Curve.TopFrom` (99.75%). Against `exp-nocorr`:
  0.75 / 0.5 bring Quiet Water 687 -> 647 / 606 and take RTX 20000 (836, 100% on 20 notes) and Naughty little demon (814,
  99.87% on 21 notes) out of the plays above 800 (9 -> 7); the elite scores, star ceilings and low-star #1s (83-85) don't move.
- Balance Goals: goal 6, the star scale (`Balance/EliteCheck.cs`): the elite score, the pp of a score keeping 0.62 of the
  predicted error (what the world's best plays keep on maps of every stars), by star range. The curve rewards the same
  outperformance the same way at 7 and 14 stars (x1.3 on the acc pp). "Fewer corrections" (`db-20261228193814-3018`): flat within
  3% from 8 to 13 stars, 13+ +9.8%: its acc ratings there are 11-13% above the formula's (the corrections still in it), and pass +
  tech grow to 136. Without the corrections (`exp-nocorr`): 8-13 stars within +2.2%, 13+ +3.9% (4 maps), so no 13+ correction is
  needed. Its plays above 800pp are speed modifiers (SF Let Mom Sleep 849, FS Come to Life 846, SS Wheels on the Bus 828; error
  ratios 0.45-0.55) and maps of 20-70 notes played near 100% (RTX 20000 SF 836 at 100%, Naughty little demon 814 at 99.87%).
- Balance Goals: simulated scores on the hardest maps (`Balance/ScoreSimulation.cs`, docs/balance-goals.md). By calendar quarter
  (`sweep-tech/simulate2.py`), the shortfall is mostly unpeaked scores: on maps predicted under 96%, scores in their first 3 months
  are 0.36-0.54 points under the player's trend, at 24+ months +0.07; on 96-96.5% maps the trend is off by -0.11. With the
  simulated scores (106-107 stable players, 42 maps), the level gap at 12-13 stars -0.47 / -1.11 -> -0.39 / -0.55, 13+ -0.88 -> -0.32,
  predicted under 96% -0.96 / -0.97 -> -0.36 / -0.37 (`exp-cache2` / `exp-nocorr`). 12-13 stars stays flagged. The star ceiling
  is unchanged (+8.5% at 12-13).
- Faster experiments: `rerate` keeps the Analyzer's and the Acc AI's results by map and modifier (`rating-cache/`, keyed by
  their builds, settings and model): 1:57 -> 0:03 when nothing they depend on changed, the same ratings, scores and balance goals.
  `quick` on the commands that rescore stores only stars, scores, players, worth and the balance goals (2:30 -> 0:45). A rerate
  to try a setting takes under a minute. `sweep-tech/report.py` prints every check of databases side by side.
- `accaieval` now checks the way the models are compared in training: nomod scores without misses, each less the average error
  of the same player's scores in that calendar quarter (at least 3), averaged per map (at least 8 scores), RMS over the maps,
  with each kind of map's noise floor. The top 50 it checked against before mixed in how strong each map's players are and when
  they played it: it had the new model worse on the 99%+ maps (+7.3), where this measure has it much better (-11.9).
- It predicts the ends lower than the previous one: 99-99.5% maps by up to 0.3 points, under 96.5% by up to 0.4. The settings
  fitted with the previous one paid too much there: mid rank players' best plays went back to 3 star Easy maps (ranks
  1000-20000 with a #1 under 4 stars 68 -> 96) and 13-15 star BE plays reached 858pp (14 plays above 800 against 4).
- `AccRating.EasyMap*` (new): the effective acc of the 98.8-99.62% predicted maps raised, by up to 0.17 points at 99.35%
  (slope 0.3), none at Quiet Water Easy (99.60%). `HardMapSlope` 0.6 -> 0.15.
- With speed weighted tech and the acc map top bonus, against Easy top v3 (plain / AR, `db-20261228055447-6002` /
  `db-20261228055526-2119`): kinds' mean gap 1.78 / 2.15 -> 1.28 / 1.36 (tech-heavy -2.9% / -3.2% -> -0.6% / -0.7%), 6-13 star
  ceiling 2.2% / 2.3% -> 1.3% / 2.1% off, nearly unused maps 35 / 21 -> 24 / 15, ranks 1000-20000 with a #1 under 4 stars
  68 / 86 -> 65 / 83, Quiet Water Easy 600 -> 597. Worse: plays above 800pp 3 / 4 -> 8 / 9 (top play 837 / 812 -> 823 / 832,
  13-15 star BE plays), progression above rank 20,000 0.477 / 0.436 -> 0.442 / 0.398, top 100 0.560 / 0.532 -> 0.494 / 0.470.
- `AccRating.OneSaberAcc` 0.007 (new): the effective acc of OneSaber maps raised by 0.7 points. The new Acc AI predicts them 0.43
  points lower (median of 74 maps), which fits their top 50, but those are weaker players: OneSaber plays paid well above the same
  players' Standard plays (in the top 20,000's top 10s 1,648 -> 7,364, Wheels on the Bus Easy OneSaber 653 -> 774). With it:
  OneSaber pp over the player's own 10th best median 0.771, 99th percentile 1.075 (previous Acc AI 0.775 / 1.064, Standard
  0.805 / 1.052), in top 10s 1,937, Wheels on the Bus Easy OneSaber 585. New Acc AI databases with it: `db-20261228063438-3849` /
  `db-20261228063530-7493` (AR), replacing `-6002` / `-2119`.
- Tried: hard map slope 0.3 (9 plays above 800pp, top 100 progression 0.503); the easy map correction without its end (Quiet
  Water Easy 555), from 98.5% (4-5 star ceiling -5.7% -> -7.9%).
- Acc reweighter: maps bunched at whole stars. On No corrections AR the multipliers were a sawtooth in each map's position
  inside its star range: x.0-x.1 maps nerfed (-1.5%, 71% nerfed), x.8-x.9 buffed (+1.5%, 72% buffed), the outer tenths +15% to
  +33% more maps (5.9 stars 59 -> 91, 8.0 53 -> 83), though worth before and the targets were flat by position. Each star
  range's median was put back at x1 after every step: a range moved as a block shows at its edges against worth's smooth
  reference, the next pass corrected the edges, and the centering made it a block again. Now the median of the maps within
  `CenterBandwidth` (0.5) stars of each map is x1 (`ReweightContext.Centers`), and the kind fit, the slope correction's terms
  and the star response probe use tents at every whole star (continuous) instead of one indicator per range
  (`StarFeatures`). On No corrections (No corrections AR, now `db-20261229143905-8876`): within +-0.4% by position, outer tenths as before (5.9 stars 54,
  8.0 55), worth spread 0.0209 -> 0.0205 with fewer maps changed (3,215 -> 2,803, mean change 2.3% -> 2.0%), pass 1 at 1.0
  chosen (was pass 2 at 0.1), every guard margin positive.
- Stars and pp back on the 2026-12-19 dump's level. Without the corrections, stars were 6-9% lower (12+ stars x0.905) and players'
  pp 5-7% lower, while the top play went 806 -> 864: the corrections had squeezed the very best plays (1,281 plays above 700pp,
  2 above 800). `PpFormula.StarDivisor` 52 -> 48.53 (median map x1.00 against the dump, 9+ stars x0.984), `PpMultiplier` 1.0219 ->
  1.0985, and a top knee (new, `TopKnee` 680, `TopSlope` 0.5, `TopWidth` 40): a play's pp above 680 counts half of its rise,
  bending smoothly over 640-720. `Curve.TopScale` 0.5 -> 0.25 keeps Quiet Water Easy at 598 (0.4: 630; 0.6 since the grind cut, below). Against No corrections
  AR (`exp-k680ts025`, recurved and rescored): players #10 / #100 / #1000 / #10000 20,250 / 18,060 / 14,824 / 8,714 (dump 20,419 /
  18,061 / 14,894 / 8,620), plays above 800pp 9 -> 1 (top 864 -> 804, Let Mom Sleep SF), above 700pp 616 -> 1,505; top 1000 nomod
  p99 3-4 stars 581 -> 625, 12-13 633 -> 677 (dump 625 / 686); kinds' mean gap 2.59 -> 1.72 (acc-heavy -4.5% -> -2.8%, fast +3.8%
  -> +1.8%), 6-13 star ceiling 8.45% -> 2.80% (12-13 -8.5% -> -2.5%, mostly from the stars: fewer maps had made the range look
  low). Worth by kind of map within 0.05. Worse: the #1 player 21,903 -> 21,486 (dump 21,929); ranks 10,000-20,000 1-1.6% above
  the dump. Tried: the multiplier alone (x1.07: 151 plays above 800pp), knee 660 / slope 0.6 (top 821, 1,232 above 700pp).
- Tiny maps, two parts of the curve by note count:
  - `Curve.FewNotesStretch` 1 (new), under the predicted acc: on maps with few notes, players' errors are closer together.
    Ranks 5001-20000's best plays lose 2.4x the predicted error on maps of 450+ notes and 1.6x on maps of 20-30 notes, where the
    top 1000 lose about 1x on both (`sweep-tech/errratio.py`), so mid ranks' #1 was a 20-note map (71 of the 106 ranks
    1000-20000 with a #1 under 4 stars). Under the predicted acc the curve is read at an acc whose error ratio r = (1 - acc) /
    (1 - predicted acc) is stretched: ln r x (1 + stretch x (1 - e^(-(ln r / 0.2)^2)) x e^(-(ln r / 0.98)^2)), fully at 20 notes
    (`FewNotesFull`), none from 60 (`FewNotesEnd`); flat at the predicted acc, and the stars (96%) don't move. A first version
    also stretched above the predicted acc, which paid the top more.
  - `Curve.GrindNotes` 150 (new), above the predicted acc: on short maps the best of many tries lands far above a player's usual
    acc. The top 5 scores keep 0.40 of the predicted error on maps under 25 notes, 0.54 at 25-35, 0.77-0.86 at 35-150 and 0.94
    on 450+ (maps under 6 stars, `sweep-tech/topexcess.py`), while typical players lose at least what's predicted
    (`sweep-tech/notebias.py`: x1.22 the error under 30 notes, so the Acc AI doesn't predict them too hard). The curve keeps
    sqrt(notes / 150) of its rise above the predicted acc, reached over `GrindSoften` 0.1 points. Maps the Acc AI predicts
    harder lose more, since they rise more above it. `TopScale` 0.25 -> 0.6 gives back part of Quiet Water.
  Against Level AR (`exp-gr150ts0.6`): Gas Mask Normal (46 notes) 649 -> 581, Naughty little demon Easy (21) 733 -> 606, RTX 20000
  Easy OneSaber (20) 762 -> 589 (prod 564 / 543 / 513), Quiet Water 598 -> 548, ranks 1000-20000 with a #1 under 4 stars 92 -> 83,
  top 1000 nomod p99 0-3 stars 599 -> 561; kinds' gap, 6+ star ceilings, worth and plays above 800pp the same. Tried: GrindNotes
  80 (603 / 633 / 628, Quiet Water 536; with TopScale 0.5: 616 / 648 / 628, 564), 300 (556-558, Quiet Water 506). Quiet Water at
  ~600 and these maps at 650 or less can't both hold: they reach its acc with 15-55% higher acc ratings. Left: the best nomod
  plays under 4 stars are on 88-281 note maps at 691-699pp (Illuyanka Easy, Coin Normal, PRAGMATISM Easy).
- `Acc.MissCost` 0.4 (new): the Acc AI predicts the acc of full combos, and on the hardest maps even the best players rarely full
  combo. The top 100's 5 best plays are 96-99% full combos up to 11 stars, 49% at 12-13 and 22% at 13+; misses cost them 0.59 /
  1.95 points on average there (`sweep-tech/misses.py`), so their best plays kept 1.11 / 1.29 of the predicted error against
  0.90-0.94 on 6-12 star maps (`eliteratio.py`), and Bytesy's (#3) top 20 was all 9-11 star maps. Their full combos are as
  predicted (x1.01 against their own level at 12-13 stars, `starbias.py`). The acc rating reads the predicted acc less a miss cost:
  MissCost points at 12.5 stars (the stars without it), x e^1.18 per star (the better half of the top 100's scores lose 0.01 /
  0.02 / 0.05 / 0.16 / 0.52 points to misses at 9-10 / 10-11 / 11-12 / 12-13 / 13+ stars), at most 1.5 points. It replaces the hard
  map slope with a cause. Rebuilt with the reweighter (Level AR, against the defaults before): Superluminal Absolutely 12.78 -> 13.49
  stars, 711 -> 732; ANOMALY 690 -> 710; The Purple Dimension 14.54 -> 15.91 stars (the cap), 694 -> 724; top 100's best-5 pp at 11 /
  12 / 13+ stars 670 / 644 / 641 -> 675 / 670 / 679; top 100 progression 0.479 -> 0.609 (dump 0.607), mean 0.524 -> 0.564; 13-14 star
  ceiling -5.9% -> -2.7%; plays above 800pp 1 -> 2 (top 811). Worse: 6-13 star ceiling 2.86% -> 3.41% (6-7 stars, from the higher
  ranges raising the mean), acc-heavy best 10 -2.7% -> -3.3%, players #100 18,065 -> 18,455 (dump 18,061). Full combos get the
  allowance too: at the error ratio the top 100 reach elsewhere (0.90), a 13-star map pays 714 and a 14-star one 736 against 683 at
  11 stars (703 / 709 / 679 without it). Tried: 0.16 (top 100 progression 0.564, 13-14 star ceiling -3.7%).
- `Curve.AccMapTilt` (tried, removed): acc-heavy maps' best scores keep 2.9% more of the predicted error than maps of the same
  stars (`sweep-tech/accheavy.py`), while players' error against their own level is as predicted and the ratings pay them as
  maps of their stars. A curve tilt above the predicted acc by how far a map's pass + tech share is under the usual share at its
  stars (0.1-0.35): acc-heavy best 10 -2.79% -> -2.34%, 100th unchanged (-3.59%: none of its plays is above the predicted
  acc), plays above 800pp 1 -> 7 (Wheels on the Bus SS 844, Konpeito Extremists Easy 830: maps with almost no pass or tech).
  The share predicts the compression on average, not map by map. Left to the Acc AI (also predicting the top players' acc).
- Removed corrections checked again on the current code (`sweep-tech/corr-review-*.txt`, each-off databases against it): the
  issues of the hard map slope, high ebpm, hard swing, hit distance (worth -0.75%), mid star top, curve table, high star taper,
  acc curve power, pass top, pass acc, easy top, easy lift, low star bonus, low note and short map nerfs are gone with the star
  divisor, the top knee and TopScale. Still there: mid ranks' #1s on easy maps (above), acc-heavy maps (-2.8% best 10, -3.6%
  100th; the ratings pay them as maps of their stars, elite score within 0.2%) and OneSaber (next Acc AI).

### Slider tilt anchor (2026-12-30)

Goal 5 flagged slider-heavy maps (share 0.2-0.3): the top players were paid less than lower ranks (shape -2.7%), because they
finish just under the predicted acc (0.1 point further under than on other maps), where the tilt lowered the curve.
`Curve.SliderTiltAnchor` 0.01 pivots the tilt 1 point under the predicted acc. Tried on Level AR, acc reweighted again:

| Tilt / anchor | Shape | Top 100 | 101-1000 | 1001-5000 | 5001-20000 |
|---|---|---|---|---|---|
| 0.2 / 0 (before) | -2.7% | -3.8% | -2.8% | -1.4% | +0.3% |
| 0.4 / 0 | -0.7% | -3.1% | -4.1% | -3.9% | -2.3% |
| 0.4 above the predicted acc only | -4.2% | -4.4% | -2.3% | +0.2% | +1.9% |
| 0.2 / 0.5 | -2.1% | -3.1% | -2.7% | -1.7% | +0.1% |
| **0.2 / 1 (kept)** | **-1.2%** | **-2.5%** | **-1.9%** | **-1.7%** | **0.0%** |
| 0.4 / 1 | +3.0% | +0.9% | -0.3% | -2.8% | -2.2% |

Share 0.3+ improves too (sum of the four ranges' gaps 21.5 -> 13.3). Goal 5 is down to the maps under 150 notes, goal 8 Good.
What's left (slider maps about 2% under for ranks 1-5000) is the Acc AI predicting them a little too easy.

### Acc AI model_sleep_bl_os_speed (2026-12-30)

`model_sleep_bl.onnx` is now model_sleep_bl_os_speed: trained with OneSaber maps and speed modifiers too. On Level AR (Acc AI
run again, acc reweighted, rescored), `accaieval` (nomod FC scores less each player quarter's average; RMSE / bias, % of the lost
acc), every difference real except the 26 extreme maps:

| Maps | Old | New |
|---|---|---|
| All (3868) | 5.00 / -1.14 | 4.62 / -1.07 |
| Standard (3800) | 4.62 / -0.90 | 4.40 / -0.91 |
| OneSaber (68) | 15.24 / -14.49 | 11.63 / -9.87 |
| Tech (340) | 6.13 / -4.50 | 4.76 / -3.78 |
| Notes < 150 (111) | 14.04 / +5.95 | 12.59 / +4.79 |
| SS (59) | 13.56 / -7.91 | 10.41 / -5.74 |
| FS (1785) | 7.41 / -1.38 | 6.52 / -0.98 |
| SF (1354) | 7.38 / +0.96 | 5.46 / +0.60 |

`accaieval` now also reports by mode and, with the SS / FS / SF scores, each against the modifier's own predicted acc. Players
#100 / #1000 18,527 / 15,061 -> 18,451 / 15,018. The acc reweighter's OneSaber cut -2.4% -> -1.2%. OneSaber still predicted too
easy (bias -9.9); its 10 best plays at 6-10 stars 679 -> 653 (Standard 779). FS / SF among the 1000 best plays 101 / 71 -> 87 / 49
(about 80 each by their share). Goal 3 Off -> Watch, goal 8 Good -> Watch (pass bottom 20% at its limit), the rest the same.

### OneSaber correction (2026-12-30)

The Acc AI predicts OneSaber maps too hard even though trained on them: the same players lose 11% more acc on a OneSaber map
than on its Standard version (median of 51 maps), the model predicts 23%. Worst: Wheels on the Bus OneSaber Easy (68 notes),
5.30 stars against 4.04 for Standard Easy, its top play (99.32% SS, 713) the player's best. `Acc.OneSaberError` 0.85 multiplies
a OneSaber map's predicted lost acc (MapRater.Finish, every speed modifier); `Acc.OneSaberSlowerError` 0.85 more with SS:
players step to the side to hit the outer lanes at a slower speed (on Wheels the top 5 SS lose 37% less acc than the top 5
nomod, predicted 3%). Against the player's own 10th best, ranks 1-20000, median / 99th percentile:

| | Before | OneSaberError 0.85 | + SS 0.85 | Dump | Standard |
|---|---|---|---|---|---|
| OneSaber nomod | 0.870 / 1.145 | 0.806 / 1.076 | 0.807 / 1.078 | 0.809 / 1.079 | 0.838 / 1.068 |
| OneSaber SS | 0.925 / 1.167 | 0.879 / 1.130 | 0.799 / 1.037 | 0.876 / 1.120 | SS 0.864 / 1.070 |
| OneSaber plays in top 10s | 5977 | 2247 | 1983 | 2323 | |

0.7 went far under Standard (0.722). FS and SF need nothing more: against nomod they pay as on Standard (FS 0.98 / 0.99, SF 0.79 /
0.82). Wheels: 4.63 stars, top play 605 (99.11% nomod), the SS one 604. Tried and dropped:
- Easing to 0.95 from 8 to 12 stars: the median got closer to Standard (10-12 stars 0.944 -> 0.969 of it) but the top went over
  (99th percentile 1.118, Standard 1.074; OneSaber plays in top 10s 2674).
- A stronger grind cut under 100 notes, for Haachama Channel Normal (86 notes, 5.27 stars against 4.43 on the dump): x notes/100
  took it 726 -> 708 and Quiet Water Easy 551 -> 486. Its problem is the rating, not the curve.

### Easy lift, miss fade and low note nerf (2026-12-30)

Against the 2026-12-19 dump, the same scores (ranks 1-1000) paid by predicted acc, not stars: maps predicted 99-99.2 / 99.2-99.4%
with 150+ notes 0.95 / 0.90 of the dump at 0.7-3x the predicted error, elite scores (0.5-0.7x) on its level; the Acc AI expects
7-11% less lost acc than players have there (player-quarter adjusted). Maps under 150 notes predicted 98.5-99% paid 1.09-1.10.
The miss cost multiplied the acc rating of every score (x1.04 at 12.5-13 stars, x1.11 at 14+), so 13+ star maps (the dump's
stars) went from 4.4% to 7.0% of the top 20 of ranks 501-2000, who play them at 2.4x the predicted error, while the top 100's
share fell (15.8% -> 14.8%). All three are smooth (no slope break; `sweep-tech/_smooth2.py`: no curve stops rising, largest
slope change between neighbouring segments +0.068 in log over the base, at 0.40 there).
- `Curve.EasyLiftSlope` 0.35 (new): the curve x 1 + 0.35 x (predicted acc - 98.95%, in points), at most +20%, from 150 to 250
  notes, faded out above the predicted acc by a logistic in the log of the error ratio (half at 0.9x, width 0.35). Width 0.15
  bent the curve up to x1.8 its slope; under 150 notes it broke tiny maps' curves (against the grind cut) and brought back ranks
  1000-20000 with a #1 under 4 stars (69 -> 106).
- `Curve.MissFadeRatio` 2.2 (removed afterwards, see "Weaker miss cost"): the curve takes the miss cost's multiplier back from scores far under the predicted acc (half
  at 2.2x the predicted error, width 0.15). 1.8 took the top 100's 13+ share to 11.6%.
- `Acc.NoteNerf` 0.12 (new): the acc rating x 0.88 from 60 to 150 notes, eased in from 30 (tiny maps keep their curve) and out to
  250. 0.15: changes Hard's top play 711, short maps 0.94 of the dump.

Rerated and acc reweighted (`exp-lift-ar`) against OS Speed AI + OneSaber fix AR (`db-20261230040953-4967`), new / dump by
predicted acc for ranks 1-1000: 99-99.2% 0.951 -> 0.966, 99.2-99.4% 0.899 -> 0.921 (0.946 before the reweighter), short maps
98.5-99% 1.094 -> 0.986, 99-99.2% 1.028 -> 0.925. 13+ share of the top 20: ranks 101-500 11.3 -> 10.1% (dump 8.7), 501-2000 7.0
-> 4.35% (4.4), 2001-5000 3.37 -> 2.21% (2.6), top 100 14.8 -> 13.4% (15.8). Ranks 1000-20000 with a #1 under 4 stars 93 -> 83.
changes Hard (149 notes, 99.32% on 98.49% predicted, 0.45 of the error) 776 -> 728. 76561198038228156's top 3 (Black Emperor
Easy, This is SPARTA!!! Easy, Your Best Friend Normal, 47-101 notes) out of their top 4. Players #1 / #100 / #1000 21,736 /
18,448 / 14,991 -> 21,728 / 18,432 / 14,909; plays above 800pp 2 (top 812), Quiet Water 551. Worse: progression of the top 100
0.608 -> 0.594 (dump 0.607); maps predicted 99.4%+ with 150-185 notes (Burn Easy, let you Easy, under 3 stars) 0.82 -> 0.75 of
the dump. Tried: a few notes stretch to 150 / 250 notes (`Curve.FewNotesEnd`): Black Emperor 449 -> 444, it starts flat at the
predicted acc, where those scores are.

### Miss cost by length (tried, removed), and worth for the highest star maps (2026-12-30)

G4M3-0V3R ExpertPlus (15.51 stars, 1,451 notes, 132 s) paid the top players the most of any 13.5+ star map against their own
10th best (1.052), with the miss cost at x1.12 though 60% of its best scores are full combos (most 13.5+ maps: 7-40%). On 12+
star maps the full combo share follows length (duration -0.59, notes -0.55, pass -0.04), and the top 100's better scores lose
0.38 / 0.34 / 0.66 points to misses on 13+ maps of 124 / 178 / 291 s (`sweep-tech/_missfit.py`, fit x span^0.59). The acc
reweighter couldn't reach it: the worth fit counts a map only for players whose level is within 0.45 stars, so 6 of the 21 maps
of 14+ stars had no worth and kept x1.
- `Acc.MissSpanPower` 0.6: the miss cost x (note span / 172 s)^0.6, within 0.5-1.5, after its cap. Removed with the miss fade
  (below): the miss cost is an acc rating multiplier again, weaker.
- `Fit.CeilingPlayers` 100 (new): the worth fit reads a map's stars as at most the 100th highest player's level + Margin. 14+
  star maps without a worth 6 -> 1 (30 players: 3). At 100 / 300 players G4M3-0V3R's worth is -1.0% / 0.0%: against maps of its
  stars it isn't over, the whole band is.

Rerated and reweighted (`exp-span-ar`) against `exp-lift-ar`: G4M3-0V3R 15.51 -> 15.02 stars, reweight 1.000 -> 0.978, top play
812 -> 797, against own 10th best 1.052 -> 1.034. Long maps went up: UmbЯal 14.27 -> 15.05 stars, MELANCHOLY passing into MANIA
15.31 -> 15.63, Calamitous Demise 14.10 -> 14.48, Count down 321 15.70 -> 16.00, and are now the 13.5+ maps paying the most
against own 10th best (1.038-1.044). 13+ share of the top 20 (dump stars): top 100 13.4 -> 13.6%, ranks 501-2000 4.35 -> 4.23%.
Progression of the top 100 0.594 -> 0.583. Top play 812 -> 803. Tried: lowering only (`Acc.MissSpanMax` 1): G4M3-0V3R 15.30
stars, no worth still, top 805, top 100 progression 0.576.

### Weaker miss cost, and tech's speed power 2 -> 1.5 (2026-12-30)

- The miss fade and the length factor removed: the miss cost multiplies the acc rating as before, weaker. `Acc.MissCost` 0.4 ->
  0.25. Quick rerates (plain): 13+ star maps (the dump's stars) in the top 20 of the top 100 / ranks 501-2000 13.1 / 6.8% -> 10.6
  / 5.9% (0.3: 11.5 / 6.2%, 0.2: 10.1 / 5.6%; dump 15.8 / 4.4%); a weaker cost takes the most from the top 100. Top 100
  progression 0.612 -> 0.584. G4M3-0V3R ExpertPlus top play 812 -> 807.
- Tech (Analyzer): `Tech.SpeedPower` 2 -> 1.5, `Tech.Scale` 25.3 -> 18.1 (prod's median tech). Against prod, power 2 gave 0.72 of
  its tech under 2 notes per second and 1.16 over 8 (GET GET DOWN ExpertPlus 16.77 -> 9.94); 1.5 is flat from 3 to 8 notes per
  second (1.30 under 2, 1.13 over 8), rank correlation with prod 0.935 -> 0.954, GET GET DOWN 12.44. Power 1 / 0.5 gave slow maps
  2.2 / 3.8 times prod's tech and the top 100's progression 0.584 -> 0.512 / 0.472; a speed reference of 5 (0.522) or
  `Tech.Power` 0.9 (0.548) did worse than 1.5 (0.573).

Rerated and reweighted (`exp-tech15-ar`) against `exp-lift-ar`: tech 10th / median / 99th percentile 1.44 / 3.94 / 13.12 ->
2.11 / 4.30 / 12.93 (prod 1.93 / 4.28 / 11.51); kinds' best 10: tech-heavy -1.1 -> -1.7%, acc-heavy -2.7 -> -3.0%. 13+ share of
the top 20: top 100 13.4 -> 10.7%, ranks 501-2000 4.35 -> 5.62% (dump 15.8 / 4.4%). Top 100 progression 0.594 -> 0.550 (dump
0.607). G4M3-0V3R 15.51 -> 15.07 stars, top play 812 -> 799. Ranks 1000-20000 with a #1 under 4 stars 83 -> 77. Plays above
800pp 2 -> 1 (top 805). Players #1 / #100 / #1000 21,728 / 18,432 / 14,909 -> 21,625 / 18,263 / 14,880.

### Miss cost 0.15, and tech in prod's units (2026-12-30)

- `Acc.MissCost` 0.25 -> 0.15. Quick rerates (plain): 13+ star maps (the dump's stars) in the top 20 of ranks 101-500 / 501-2000 /
  2001-5000 9.5 / 5.4 / 2.7% -> 8.1 / 4.7 / 2.4% (dump 8.7 / 4.4 / 2.6%), of the top 100 9.9 -> 8.1% (dump 15.8%); top 100
  progression 0.573 -> 0.523 (0.1: 6.8%, 0.507). Goal 6's elite scores don't move: they're measured against the predicted acc less
  the miss cost.
- Tech in prod's units: the Analyzer's `Tech.Scale` 18.1 -> 13.92 with `PpFormula.TechWeight` 4.0961 -> 5.325, the same tech pp.
  The top tech map SONG REQUEST ExpertPlus 21.84 -> 16.8 (prod's top: stasis 17.36), the median 4.30 -> 3.31 (prod 4.28).

Rerated and reweighted (`exp-miss015-ar`) against `exp-tech15-ar`: 13+ share of the top 20, top 100 / 101-500 / 501-2000 /
2001-5000 10.7 / 10.0 / 5.6 / 2.8% -> 8.8 / 8.9 / 5.0 / 2.6%; G4M3-0V3R ExpertPlus 15.07 -> 14.60 stars, top play 799 -> 784; every
map of 14+ stars has a worth. Top 100 progression 0.550 -> 0.511 (dump 0.607). Players #1 / #100 / #1000 21,625 / 18,263 / 14,880
-> 21,549 / 18,181 / 14,834. Plays above 800pp 1 (top 805).

### Smooth curves on tiny maps (2026-12-30)

The curve of maps under 60 notes bent hard just under the predicted acc and flattened just over it (ANOTHER HIM Easy, 24 notes:
slope 6.6 at 99.4%, 1.5 at 99.7%): the few notes stretch built up over 0.2 of the log of the error ratio, then the grind cut
dropped the rise from the predicted acc on. It wasn't the low note nerf, a multiplier on the rating.

- The grind cut is a dip instead: `AccCurve.GrindDip` takes the same value off at 100% (1 - keep of the rise from the predicted
  acc), faded along the acc by a logistic in the log of the error ratio, half at the predicted acc (`Curve.GrindDipCentre` 0),
  over `Curve.GrindDipWidth` 0.8. `Curve.GrindSoften` removed.
- `Curve.FewNotesRamp` 0.5 (was a fixed 0.2): the stretch builds up further under the predicted acc.

ANOTHER HIM Easy: slopes 2-3.9 from 99% up, no step that doesn't rise; 100% the same, the predicted acc pays 12% less. Rerated
and reweighted (`exp-dip-ar`) against `exp-miss015-ar`: maps under 150 notes pay ranks 1-5000 2-4% less, others the same; ranks
1000-20000 with a #1 under 4 stars 77 -> 50; tiny maps' top plays Naughty little demon 618 -> 610, Quiet Water 551, ANOTHER HIM
549 -> 539. Players and the 13+ star share unchanged.

### Low note nerf faded by predicted acc, OneSaber SS and hard maps (2026-12-30)

Players with their tops on low star maps at very high acc lost 20-45% of their prod rank (Viking / Oblivy #117 / #89 -> #172 /
#129), all on maps under 250 notes predicted 99-99.5%, where the low note nerf hit though it was meant for 98.5-99%.
- `Acc.NoteNerfFadeFrom` 0.987 / `NoteNerfFadeTo` 0.990 (new): the low note nerf fades out from 98.7 to 99.0% predicted. Players
  with 80%+ of their top 50 under 4.5 stars, prod ranks 1-300 / 301-1500, rank x1.45 / 1.37 -> x1.00 / 1.18 of prod: Viking
  #104, Oblivy #92, PulseLane #174 -> #174, Oh_DeeR #674 -> #749. Cost: ranks 1-5000 with a #1 under 4 stars 33 -> 60, at 1.15x+
  their 10th best 7 -> 14 (prod 89 / 23), the largest 1.29 -> 1.23; ranks 1000-20000 with a #1 under 4 stars 50 -> 75. 98.9-99.2%:
  x1.27 for ranks 301-1500, 13. `Curve.EasyLiftRatio` 0.65 (the lift reaching scores at 0.8-0.9x the predicted error): x1.24, 15,
  dropped. Ranks 301-1500 still lose: they play at 0.8-0.9x the predicted error, where 99%+ maps pay ~5% less than the dump at
  every note count (the Acc AI's error there, see "Easy lift").
- `Acc.OneSaberSlowerError` 0.85 -> 0.90: OneSaber SS / nomod against the player's own 10th best was 0.95-0.96 from 6 stars up
  (Standard 0.98-1.00, the dump 1.05), what OneSaber-heavy players lost on; now 0.985-0.994, 0.93 under 6 stars. Wheels on the
  Bus OneSaber Easy's top SS 570 -> 573. 0.94: 1.01-1.02.
- `Acc.OneSaberErrorHard` 0.92 (new): the OneSaber correction eases from 0.85 to 0.92 from 97.1 to 96.3% predicted (the Acc AI's,
  about 8-12 stars). OneSaber worth 8-10 / 10-12 / 12+ stars -1.9 / -3.2 / -4.3 -> -1.4 / -2.0 / -4.2%; 10-12 stars' 99th
  percentile 1.077 -> 1.087 (Standard 1.073), OneSaber 8+ star plays above 650pp 1 -> 6. 0.97: 11. The median stays ~5% under
  Standard while the top is on it: top-end compression, as on acc-heavy maps.

Together (`exp-osss090-ar`): OneSaber plays in the top 20,000's top 10s 1750 -> 2018 (dump 2323), no new outlier under 4.5 stars
against the note nerf fade alone, Quiet Water 551, top play 804, players #100 / #1000 18,195 / 14,847. Checks:
`sweep-tech/lowacc_group2.py`, `outliers_new.py`, `os_check.py`, `os_ss.py`, `osbands.py`.
On S3 as Dev (`db-20261230231615-1384`, without the acc reweighter: players #100 / #1000 18,244 / 15,011) and Dev AR
(`db-20261230231701-4755`).

## Acc map top bonus (dev-cleanup)

- Acc-heavy maps paid 4% less at the top than maps of the same stars (Balance Goals specialists' ceiling, -2.8% before speed
  weighted tech, which took tech from these slower 6-7 star maps). `PpFormula.TopMultiplier`'s pass share part is now on: acc pp
  of the plays near or above the predicted acc x (1 + 2 x (9% - pass share)), at most +8% (`TopPassShareSlope` 2,
  `TopPassShareRange` 0.04). Only acc maps gain: `TopPassShareRangeAbove` (new) 0 leaves the pass maps' pp as it was.
- It fades in from 6 to 7.5 stars (`TopStarStart`, `TopStarFull`, new), the map's nomod stars even for speed modifiers.
- Against power 2 tech without it (`exp-p2base` / `exp-p2acc`): acc-heavy -4.0% -> -1.8% (100th -4.2% -> -2.1%), tech-heavy -1.8%
  -> -1.7%, kinds' mean gap 1.82 -> 1.22, 6-13 star ceiling 2.7% -> 2.1% off. Progression 0.561 -> 0.554 (top 100 0.594 -> 0.569,
  still above the pass factor tech's 0.559). Player pp within 0.1%. Plays above 750pp: 4-6 stars 1, 6-8 stars 21 -> 35 (max 797
  -> 803).
- Tried: two-sided (pass maps lose pp): top 100 progression 0.594 -> 0.38. No star fade or a fade from 5 stars: easy maps' plays
  above 750pp 1 -> 20-26. Uncapped (+12%): single plays up to 80pp higher (Rocket Cider Normal 739 -> 816). Speed modifiers at
  their own stars: Let Mom Sleep Hard SF 797 -> 842.

## Speed weighted tech (dev-cleanup)

- Each swing's tech is now weighted by its own speed, `(1 - e^(-swings per second / 8))^2`, instead of the whole map's pass
  factor (`Ratings.TechPassFactor`, removed). A slow map with high tech no longer rates above a fast one with the same tech,
  and a fast section without tech no longer raises the tech of the rest of the map. `TechRating.Scale` 6 -> 22 keeps the
  level of the 6+ star maps (89th percentile 7.04 -> 7.05). Settings `Tech.Scale`, `Tech.SpeedReference`, `Tech.SpeedPower`.
- The balance tuner no longer moves tech with pass (`RatingsTransform`).
- Sweep with the tech level matched each time (`sweep-tech/`, `exp-sw-*`): reference 5-24 at power 1, powers 0.5-3 at 8,
  power 2 at 5 and 16. Power 2 at 8 against the pass factor (`exp-st-base` / `exp-sw-default`): tech-heavy ceiling -3.0% ->
  -1.8% (100th -4.0% -> -2.3%) against maps of the same stars, kinds' mean gap 1.84 -> 1.82, progression 0.543 -> 0.561 (better
  at every rank but 20,000+, 0.476 -> 0.464), nearly unused maps 35 -> 30. Costs: acc-heavy -2.8% -> -4.0%, 6-13 star ceiling
  2.2% -> 2.7% off (11-13 stars +8pp), 4-5 stars -5.6% -> -6.5%. Powers 2.5 and 3 do more of both and pass the 3% star limit.
- Tech by stars: x0.68 under 6, x0.81 at 6-9, x1.12 above 9. Top plays: Meteoric Impact 671 -> 694, arm and a leg 585 -> 608,
  Ashed Wings 608 -> 629; GET GET DOWN 610 -> 590 (tech 16.8 -> 8.7), Safety! Hard 538 -> 525.
- An earlier test (`exp-speedtech2.5/4/8`) kept the scale at 6: tech fell up to 44%, which made it look worse than it is.

## Easy top v3: tiny maps harder than Quiet Water (dev-cleanup)

- The full easy top bonus of the tiny maps now needs a very high predicted acc too: full from 99.65%, falling to the other maps' 30%
  at 99.48% (`EasyTopTinyFullAcc`, `EasyTopTinyMinAcc`). It makes up for Quiet Water Easy's (99.66%) nerf. ANOTHER HIM, Start
  menu and Naughty little demon Easy (99.4-99.5%) got nearly all of it on higher acc ratings.
- Best plays: Start menu 644 -> 587, Naughty little demon 647 -> 586, ANOTHER HIM 623 -> 566, Sleeping With Roses 605 -> 562, Gas Mask
  627 -> 610. At 100% they pay 611-627, still above Quiet Water Easy (600, unchanged). SF there pays a bit less than nomod (551 against
  556 at 99.91%), as intended.
- `db-20261221030056-4280.db` / `db-20261221030141-6067.db` (AR) against `-7301` / `-7302`: 3+ stars, worth, player pp and the top play
  the same. Ranks 1000-20000 with a #1 under 4 stars 86 AR, 68 plain, both the same.

## Unused settings removed (dev-cleanup)

- Removed the settings that no longer did anything, with their code: `VeryLowStarCurvePower` / `Start` / `End` (1.0, as the low star
  power), `TechAccExponent` (0) and its formula sweep, `MidStarTopAccAbove` (0), `CurveSettings.MaxC` (no row reaches it) and
  `Farmability` (off since the longmapfix Acc AI). The Curve Explorer lost their fields.
- `accaieval` lost `@nofarm` and its "model only" section: the stored predicted acc is the model's own. On databases rated with
  Farmability (before longmapfix) it now compares their predicted acc as rated.
- Same results: a recurve gives identical curves, stars, scores and players, and `ppat` the same file.

## Easy top v2: 2.5-3 star spikes, 3-4 star dip (dev-cleanup)

- The easy top below made a few 2.5-3 star maps stand out (Magnetism 700, let you 690, Burn 682 pp). It makes up for the low note
  nerfs, which only the tiniest maps have in full: now full to 25 notes, falling to 30% of it from 60 (`EasyTopFullNotes`,
  `EasyTopOtherNotes`, `EasyTopOtherShare`). Best nomod play under 3 stars 700 -> 647, Quiet Water Easy 100% still 600.
- The dip at 3-4 stars came from `VeryLowStarCurvePower` 1.08 -> 1.0 (the low star fix): the 99th percentile nomod play of the top
  1000 at 3.25-4 stars went from 629-656 to 573-605 pp (prod 614-640), with 5+ stars nearly unchanged.
- **`CurveSettings.EasyLift` 0.06** (new): the curve up to 6% higher from the predicted acc to 0.25 points above it, for 99.1-99.4%
  predicted acc, fading out by 98.7% and 99.65%. It stops growing there: a lower `C` at 99.25% closed the dip too, but maps whose best
  score is far above the prediction became spikes (Can We Fix It 715 pp).
- 99th percentile by stars (AR), 2.5-3 / 3-3.25 / 3.25-3.5 / 3.5-3.75 / 3.75-4 / 4-4.5 / 4.5-5 / 5-5.5: 603 / 579 / 584 / 608 / 607 / 618 / 619 / 644
  -> 573 / 579 / 606 / 637 / 636 / 641 / 630 / 644.
- `db-20261221030000-7301.db` / `db-20261221030100-7302.db` (AR) against `-7201` / `-7202` (AR): ranks 1000-20000 with a #1 under 4 stars
  89 -> 86 AR (67 -> 68 plain), 700+ plays 1232 -> 1252, best play under 4 stars 700 -> 724 (Deja Vu, FS), P75 worth RMS 0.0169 AR and
  0.0290 plain, top play and `PpMultiplier` the same.

## Easy top: 99.5%+ on the easiest maps (dev-cleanup)

- After the low star fix, top players' best scores on the easiest maps paid little: Quiet Water Easy 100% 468 pp, and 99.8% only 27%
  over 99.3%. Ranks 2500+ almost never pass 99.5% on under 3.3 star maps (0-0.8% of their scores; ranks 1-500 7-16%), so
  that's where the curve can rise without bringing the mid rank outliers back.
- **`CurveSettings.EasyTop*`** (new): the curve x (1 + 0.282 x ((acc - 99.3%) / 0.7%)^1.5) above 99.3%, full from 99.5% predicted
  acc, none under 99%. Stars and acc ratings don't move. Quiet Water Easy: 99.3% 341 (same), 99.5% 378 -> 394, 99.7% 414 -> 465,
  99.8% 433 -> 506, 99.9% 451 -> 551, 100% 468 -> 600.
- Tried first: only a lower `C` in the 99.5% row of the table. It reaches 600 too, but lifts 99.3-99.5%: ranks 1000-20000 with a #1
  under 4 stars 82 -> ~108 (simulated, AR), against ~90.
- Recurve of `db-20261221001721-6898` (plain), then the acc reweighter, against `-6898` / `db-20261221001804-4011` (AR): ranks
  1000-20000 with a #1 under 4 stars 82 -> 89 AR (62 -> 67 plain; 194 before the low star fix), ranks 101-999 4 -> 10 AR. Scores 10%
  above level under 3.3 stars: ranks 2501-10000 0.23% both, ranks 1001-2500 0.04 -> 0.29%. Top 100's 99th percentile play under
  3.3 stars 546 -> 591. Best play under 4 stars 679 -> 700 (Magnetism 99.84%). P75 worth RMS 0.0169 AR and 0.0290 plain, both the same,
  and so are the median player and top play: `PpMultiplier` stays.

## Low star outliers for mid ranks (dev-cleanup)

- Under 3.3 stars, a few Easy maps grinded to 99%+ had become the best plays of players ranked 1000-20000, far above their
  others: 194 of them had a #1 under 4 stars (prod 124), 37 pp median gap to their #2 (Quiet Water Easy: 51 of them). The
  check: the share of scores more than 10% above the player's own 10th best. For ranks 2500-10000 under 3 stars it was
  1.14% (prod 0.41%, 4-10 stars 0.16%). Typical low star scores are fine (90th percentile 0.75-0.87 of the 10th best), so
  worth, which follows the same players' usual efforts, can't see it.
- Two groups. Under 30 notes (Quiet Water, RTX 20000, Naughty little demon, ANOTHER HIM): 10 -> 95 such players once Farmability
  was off, Quiet Water 2.08 -> 2.49 stars. 100-300 note ~3 star Easy maps (Burn, Magnetism, Crying for Rain): already in prod.
- **`VeryLowStarCurvePower` 1.08 -> 1.0.** About +9% at 99.3% on these maps, and worth was better without it (under 5 stars
  0.0316 -> 0.0290 AR).
- **Very low note nerf** (`CurveSettings.VeryLowNoteStart` 50, `VeryLowNoteRefMultiplier` 0.85 at 20 notes,
  `VeryLowNoteMinMultiplier` 0.8), on top of the low note nerf. Lowering the low note nerf itself to 0.8 fixed the tiny maps
  but lowered every map up to 450 notes (worth under 5 stars 0.0316 -> 0.0369). This one touches 15 maps. The acc reweighter
  leaves them alone (under 115 notes), so it doesn't undo it. x0.75 / 0.7 put them under prod (Quiet Water 100% 421 pp).
- **`PpMultiplier` 1.0219** (was 1.0246): median player 595.6 AR (599.1 plain).
- `db-20261221010000-7101.db` / `db-20261221010100-7102.db` (AR) against `db-20261220205413-1478` / `db-20261220205458-4292`
  (AR): ranks 1000-20000 with a #1 under 4 stars 194 -> 82 AR (165 -> 62 plain), their #1 to #2 gap median 22.4 -> 10.5 and
  p90 67 -> 42; the share of scores 10% above level under 3 stars 1.14 -> 0.24% (prod 0.41%). Quiet Water Easy 2.49 -> 2.17
  stars, best play 604 -> 470 (prod 497), the #1 of 51 -> 1. The top 100's best play under 4 stars 567 -> 501 (prod 523).
  P75 worth RMS 0.0175 -> 0.0169 AR (0.0295 -> 0.0290 plain), top play 814 -> 812, 800+ plays 4, 700+ 1366 -> 1230 (prod 1281).
  bobthezealot (76561198365210023): 671 / 603 -> 546 / 538.

## High ebpm correction, acc shortfall check (dev-cleanup)

- **Acc shortfall check** in `balancetune` (console and Balance Tuning page). Worth compares each map with maps of its stars, so it
  can't see what a whole star range shares. The new check compares each map's top 10 nomod accuracies with the effective acc its acc
  rating uses, by stars, peak ebpm, pass and predicted acc. It flags groups more than 0.25 points off the median of all maps.
- What it found: against the raw predicted acc, the top 10 fall short by -0.1 on 9-11 star maps, -0.9 on 13 star maps and -1.7 on
  14 star maps. The hard map correction covers most of it, and overshoots for the top 10 on 11-13 star / 96-96.5% maps (+0.25 to
  +0.54 points). It stays as it is, because it's balanced on worth (all players). Peak ebpm explains the rest best: 450+ ebpm maps
  were -4.1% worth (plain), and the top 10 were 1-2.7 points short on 500 ebpm streams.
- **`AccRating.HighEbpmSlope` 0.00331** (new, knee 350 peak ebpm, cap 1%): the effective acc is lowered by 0.33 points per 100 peak ebpm
  above 350, for nomod only. Tried on FS and SF too (with their own ebpm): their plays on 400+ ebpm maps then paid 0.986 of their
  players' own 10th best, against 0.977 for the same players' nomod plays there (0.978 / 0.980 nomod only), and 22% more of them
  reached players' top 50s (top play 814 -> 824, 750+ plays 131 -> 143). Their worth was already +0.02 to +0.03, partly from speed
  specialists (players who are better at speed maps than their overall pp says), but even compared with the same players' own plays,
  applying the correction to FS and SF overshot. It's the balance tuner's new `EbpmSlope` knob, which balances the worth of 400+ peak ebpm maps against others
  of their stars: -0.018 -> 0.000.
- `db-20261220205413-1478.db` / `db-20261220205458-4292.db` (AR) against `db-20261220182018-9428` / `db-20261220182104-4273` (AR): 450+ ebpm worth -0.041 -> -0.016
  (AR -0.013 -> +0.002), 400-450 -0.009 -> +0.005 (AR -0.003 -> +0.007), their top 50 get 0.945 -> 0.958 of their own 10th best (AR,
  450+). P75 worth RMS 0.0296 -> 0.0295 (AR 0.0175 both), top play 839 (AR 817 -> 814), 800+ plays 2 -> 3 (AR 4 -> 4), 700+ 1326 -> 1364
  (AR 1316 -> 1366), median player 595.8 -> 595.6 (AR, PpMultiplier kept). 2cf6391 (448 ebpm, 98.1% predicted): 8.51 -> 9.04 stars,
  top play 685 -> 717, 71st -> 23rd among its top 50 players' plays (AR).
- The top 100's median pp on 13+ star maps is still below 12-13 (604 -> 606 vs 618 -> 619): the ebpm correction doesn't touch the
  non-speed hard maps behind it.

## Acc AI longmapfix, Farmability off, rebalanced (dev-cleanup)

- New Acc AI by LightAi: `model_sleep_bl_win32_alibi_final_longmapfix` (96 notes in, 32 predicted, ALiBi attention, gamma
  deviance loss on 1 - acc). RatingAPI reproduces the training's validation predictions within 0.006% on average (558 maps;
  maps shorter than a window too), so no windowing or padding mismatch.
- `accaieval` now checks against each map's top 50 plays (the training target), in log(1 - acc) error by kind of map
  (true acc, doubles, length, type) with paired bootstraps, and without Farmability too. Model alone vs the previous
  model: true acc >= 99% 33.1 -> 25.1, under 150 notes 19.2 -> 15.7 (bias +7.2 -> +0.3), acc maps 18.3 -> 17.6, extreme
  maps 24.4 -> 23.0 (% of the lost acc); worse: speed maps +0.6, 1500+ notes +0.2. The average over all maps hides it
  (17.81 -> 17.75).
- **Farmability off** (`Farmability.Enabled`): the model is trained on top replays, which are already grinded best runs,
  so it counted grinding twice. As rated against the previous model: under 150 notes 24.4 -> 15.7, true acc >= 99% 29.0
  -> 25.1, all maps 18.31 -> 17.75.
- Grinding is left to the curve's nerfs, fitted on the worth by length: **`ShortStart` 300 s** (was 75),
  `ShortMinMultiplier` 0.93, **`LowNoteStart` 450 notes** (was 115), `LowNoteRefMultiplier` / `LowNoteMinMultiplier`
  0.93 (was 0.8031). Worth by length now within about 1% (40-100 s maps were +1.2..+2.0%, 300 s+ -1.3%), except maps under
  40 s / 115 notes (-1.9 / -2.2% AR, were -7.3 / -6.2%).
- **`HardMapSlope` 0.6** (was 1.24): the new model already predicts hard maps lower. Worth of the maps under the knee +0.11
  -> -0.02%, top play 876 -> 829 (plain).
- **`TechWeight` 4.0961** (was 5.7887), the balance tuner's: tech slope +0.015 -> 0.000. The other constants stay within
  tolerance (OneSaber gap +0.012 AR, +0.011 in prod).
- **`AccRating.Scale` 14.746** (was 14.8727): stars as before (mean 7.653, was 7.656). **`PpMultiplier` 1.0246** (was
  1.0128): median player 599.2 plain / 595.8 AR (prod 599.2 / 595.9).
- `db-20261220182018-9428.db` / `db-20261220182104-4273.db` (AR) against prod (`raw-baseline` / `db-20261219230715-2516`):
  P75 worth RMS 0.0330 -> 0.0296 (AR 0.0224 -> 0.0175; under 5 stars 0.0432 -> 0.0317, 11+ 0.0181 -> 0.0152); top play
  804 -> 839 (AR 806 -> 817), 800+ plays 2 (AR 4), 700+ 1297 -> 1326 (AR 1281 -> 1316).

## Parity model without NJS, notes grouped by time (dev-cleanup)

- The swings of a map no longer change with its NJS. `NoteGrouping` groups notes by the seconds between them (0.07 s along
  an arrow, 0.055 s after a dot, 0.02 s for anything else; it was 1.3 m of NJS x time), windows and stacks are told apart
  by their arrows, and the parity model was retrained without the NJS. Checked on 8,129 maps: the same swings at the map's
  NJS, 10 and 24. NJS above 24 still buffs pass and tech (`NjsBuff`).
- Accuracy on the 1,219 test maps: 809 wrong swing pairs (782 with the NJS), directions 5.6 degrees off (5.1). Against the
  replays of all maps: wrongly merged swings 3,459 -> 2,733, split ones 1,231 -> 1,103.
- Two dots, or a dot and an arrow, a knight's move apart are slanted windows (they were windows): 1,286 hits on 258 ranked
  maps, windows 10,511 -> 9,225, slanted 9,497 -> 10,783. Two different arrows stay windows. Only the statistics change.
- The cleaned parser is in too, with the `Refactor` fixes (wall durations).
- `db-20261212232418-3871.db` / `db-20261212232510-4471.db` (AR) against prod (4608 / 3944): pass median +0.1%, tech median the same (5-95%: -6% to
  +5%), stars within 0.5% on 98% of the maps, median player 596.4 -> 596.7 and 593.3 -> 593.5 (AR). 3-5 star maps' tech
  -3.5%, OneSaber's +3.6%.
- Balance as prod's, so no constant changed: P75 worth RMS 0.0321 (AR 0.0219) both, every slope of the balance tuner within
  its tolerance, #1-play outliers 212 -> 211 (AR 146 -> 143), 800+ plays 1, 700+ 1200 -> 1218 (AR 1183 -> 1207).
- Largest changes: G1ll35 E+ pass 10.25 -> 12.37 (12.0 -> 12.3 stars), Indoor Kei Nara Trackmaker 4.25 -> 5.80, Another
  Dimension 3.67 -> 4.69. Their fast dots were grouped into sliders because of a low NJS, and most players hit them as two
  swings.

## Hit distance correction halved

- Revalidated with reacc runs on Dev Acc (correction as it was / off / half): still needed, but it overshot. On the P75
  worth, 0.7 m+ maps were +0.8..+1.2% over others of their stars at every predicted acc (even 97.5%+, where only the
  0.2 easy share applies); without it, hard maps flip under (0.7-0.8 m -0.8%, 0.8 m+ -1.6%). Prompted by The Purple
  Dimension E+ (15.0 stars, 13.4 empirical), though hit distance is only ~0.2 stars of its gap (the rest: tech 7.8 on
  top of a low predicted acc).
- **`HIT_DISTANCE_SLOPE` 0.015** (was 0.030), **`HIT_DISTANCE_EASY_SHARE` 0** (was 0.2): every hit distance band
  within 0.3% (plain). `PpMultiplier` 1.0101 (was 1.0055): the median player kept (596.4).
- `exp-hdhalf.db` / `exp-hdhalf-ar.db` against Dev Acc / Dev Acc AR: AR P75 worth RMS 0.0195 -> 0.0185 (5-8* 0.0134 ->
  0.0120, 8-11* 0.0135 -> 0.0115, 11*+ 0.0145 -> 0.0120); 0.7 m+ bins +0.7..+1.1% -> -0.1..+0.5%; median player 591;
  top end 801 -> 806; 700pp+ 1168 -> 1192.

## Slider tilt 0.2 -> 0.3

- Revalidated with a rerate without it (`exp-notilt.db` / `exp-notilt-ar.db`, control `exp-tiltbase.db`): still
  needed. Same-player pay on 20-40% slider maps (AR) +2.6% without it, +1.0% at 0.2; worth P75 +0.029 / +0.010; P75
  worth RMS 0.0219 / 0.0196, and without it the reweighter lowers those maps' top (top 5 vs stars +0.6%, +2.8% at 0.2).
- Its first reason is gone (slider-heavy maps' top 5 sit at the prediction like others': -0.17 vs -0.15 points); what
  it cancels is that most players beat their usual acc vs the prediction by 0.3-0.6 points on them.
- **`SliderTilt` 0.3** (`exp-tilt3.db` / `exp-tilt3-ar.db`): same-player pay on 10-20% / 20-40% slider maps +0.7 /
  +1.0% -> +0.2 / +0.0% (AR; plain +1.1 / +1.9 -> +0.2 / +0.2), worth flat, top 5 vs stars +2.8 -> +3.7%, P75 worth RMS
  0.0195, median player 593 -> 591, top end 801, 700pp+ 1159 -> 1168. Cost: a play better than the player's usual
  pays 2.8-3.5% less on a slider-heavy map than on one without sliders (2.2-2.9% at 0.2).
- `rerate` takes curve settings (`Curve.SliderTilt=0`).

## Cleanup

- Removed what today's attempts left unused: `TopShapeFitter` and its `topshape` command, the ceiling raise v1's target
  knots / scale / `TargetAt`, and `PpFormula.OneSaberNerf` (the OneSaber nerf below the reference, 0 since its fit).
  Pp unchanged. The acc predictor / AI correction (a map-data correction of the Acc AI's predicted acc) was tried in
  analysis only (held-out: worse under 6 stars, per map often wrong at 8+) and dropped; it never had code here.

## Pass light bonus: tech fade (on)

- The pass light bonus fades out as tech rating rises from 5 to 8 (the tech top bonus's range), so pass-light acc maps get
  it and tech maps get the tech top bonus instead, with no double counting; stronger for the rest: x1.07 (+0.03 near the
  predicted acc), was x1.04 (+0.02). `PpMultiplier` 1.0045 (was 1.0064): the median player kept (593).
- `exp-tech2-ar.db` -> `exp-passlight2-ar.db`: tech 6.5+ minus tech < 5 maps' same-player pay at 7-12 stars about even
  (was +0.9..+1.2%); pass-heavy minus pass-light +2.1 / +2.1 / +0.6 / +1.0 -> +2.2 / +2.5 / +0.3 / +0.1 (top 100 /
  101-1000 / 1001-10000 / 10000+); pass-light 4-6 star maps -1.9 -> -0.8% (top 1000 -3.9 -> -2.6%), 10-12 stars -0.1 ->
  -0.7%; top end 804 -> 810 (800+ 2 -> 1); top 10 -0.04%, #1000 -0.4%; #1-play outliers 10 -> 12.
- Left: tech 6.5+ maps' Top 5 vs stars back to -1.6 to -4.4% (the pass light bonus had been closing it); changes Hard
  (4.94 stars, pass share 0.06) 786 -> 810, the top play, and 700+ plays under 5 stars 19 -> 21.
- Then (`exp-passlight3-ar.db`): `TechTopBonus` back to 0.04 (the overpay had been the pass light bonus's) and the pass
  light bonus faded in from 4 to 5.5 stars (was 3 -> 4); `PpMultiplier` 1.0055 (median player 593). Tech 6.5+ maps' Top
  5 vs stars -4.4 / -2.2 / -1.6 / -2.2 / -1.8 / -1.6 -> -3.1 / -1.5 / -0.8 / -1.9 / -0.7 / -1.1% (7-8 ... 12+ stars),
  their same-player pay still even; changes Hard 810 -> 790, 700+ plays under 5 stars 21 -> 15; top end 801 (800+ 2:
  Let Mom Sleep Hard SF, Dream of Winds E+); pass-light 4-6 star maps back to -1.7% (top 1000 -4.0%), the cost of the
  fade-in; pass-heavy minus pass-light +2.4 / +2.6 / +0.4 / +0.4; #1-play outliers 11; no new slope drop.

## Pass light bonus (on)

- Pass-light maps (less pass than typical for their stars) get up to x1.04 acc pp at every acc, plus up to +0.02 more
  near and above the predicted acc, faded in from 3 to 4 stars and out from 11 to 13: it cancels the Acc AI's wrong
  prediction on those maps, from map data only and outside stars (`PpFormula.PassLightMultiplier`, nomod speed only, not
  OneSaber; lightness against `PassShareByStars`, the typical pass share and its spread by stars).
- Why: same-player pay, pass share fifths per star band, pass-heavy minus pass-light +5.1 / +4.9 / +2.6 / +2.7 points for
  the top 100 / 101-1000 / 1001-10000 / 10000+. Every group has the same predicted acc (98.0%) and so the same curve, but
  players land 0.75% further under it on pass-light maps (top 1000 -2.27 vs -1.52%). Not the base curve, not the acc
  relative pass pp (flat pass pp, `exp-passflat-ar.db`: +4.2 / +4.7 / +3.5 / +3.8). A pass rating change can't fix both
  ends: a low acc play has more pass share than stars at 96%, a top play less.
- `PpMultiplier` 1.0064 (was 1.0128): the median player's pp kept (593).
- On `exp-lownote.db`, acc reweighter + ceiling raise + rescore (`exp-techtop-ar.db` -> `exp-passlight-ar.db`): heavy -
  light +1.6 / +2.1 / +0.6 / +1.0; pass-light alone -2.8 / -2.8 / -1.7 / -1.6 -> -0.6 / -0.9 / -0.3 / -0.6%; speed maps vs
  mid +1.1 / +1.2 / +0.3 / +0.8 -> +0.2 / +0.7 / -0.2 / +0.1; 4-6 stars still -1.9% (top 1000 -4.0%) on pass-light maps;
  top end 819 -> 813 (800+ 4 -> 2); top 10 -0.4%, #1000 -0.2%; #1-play outliers 10 -> 12; under 5 stars 700+ plays 19 ->
  19 (changes Hard, 4.94 stars, pass share 0.06, 753 -> 786); no new slope drop.
- Overlap: pass-light maps at 8+ stars are mostly tech maps, which also get the tech top bonus: tech 6.5+ maps went from
  even to slightly over (same-player pay +0.5..+0.7%, top 1000 +0.8..+1.3% at 8-12 stars; Top 5 vs stars about 0); the
  reweighter's tech share slope +0.0069 -> +0.0138, its pass share slope +0.0023 -> -0.0047.
- TechTopBonus then lowered 0.04 -> 0.02 (`exp-tech2-ar.db`): tech 6.5+ maps' same-player pay unchanged (+0.4..+0.7%,
  so that part comes from the pass light bonus), top 1000 +0.6..+1.1% (was +0.8..+1.3), Top 5 vs stars back to -0.5 to
  -2.0% (tech < 5 maps +0.5..+1.0); top end 804 (800+ 2), the median player 593 without a PpMultiplier change.

## Tech top bonus (on, 0.04)

- The Acc AI predicts too much acc on tech maps: players land 0.07 / 0.19 / 0.43% further under it than on their other
  maps of those stars at tech 5-6 / 6-7 / 7-9 (about linear from tech 5), where the curve is steepest, so the world's best
  plays (#1 to #10 alike) paid 2-5% under same-star maps (Top 5 vs stars, tech 6.5+ maps: -4.2 / -2.9 / -2.2 / -2.5 /
  -1.8 / -1.1% at 7-8 / 8-9 / 9-10 / 10-11 / 11-12 / 12+ stars, tech < 5 maps +0.6 to +2.4%), while players' pay against
  their own plays stayed about even.
- `PpFormula.TechTopMultiplier`: acc pp x (1 + 0.04 x ease(tech 5 -> 8) x fade(stars 11 -> 13) x ease(acc from predicted
  - 3% to predicted)), the mid star top bonus's shape (on up to 100%). Not in stars. A pure power of the curve (the top
  tilt's) was tried first: it closed a third as much for x1.08 at 100%, the top plays sitting just under the predicted acc.
- On `exp-lownote.db`, acc reweighter + ceiling raise + rescore, without / with it (`exp-techbase-ar.db` /
  `exp-techtop-ar.db`): tech 6.5+ maps' Top 5 vs stars -4.2 -> -2.5 (7-8), -2.9 -> -1.4, -2.2 -> -1.1, -2.5 -> -1.1,
  -1.8 -> -0.4, -1.1 -> -0.9 (12+), the gap to tech < 5 maps about halved; same-player pay and worth unchanged; maps'
  best play spread within their stars -0.2 to -0.4 points at 7-12 stars; the median player 593 unchanged, top 10 +0.3%,
  #100 +0.2%; plays 700+ 1198 -> 1295, 800+ 2 -> 4 (the top end 805 -> 819: Let Mom Sleep Hard, 6.53 stars, tech 6.7,
  790 -> 819; Come to Life Expert 8.28 stars 802); #1-play outliers (x3+) 12 -> 10; no new slope drop on the 1148 maps
  it touches. The ceiling raise raises fewer maps with it (1005 -> 958).
- `ceiling <db> [Setting=value ...]` takes the ceiling raise's settings (PeerMargin=0) and pp formula ones. PeerMargin 0
  (raising to the peers' median) didn't move tech maps' Top 5 vs stars: their peers rise with them.

## Ceiling raise v2: maps under their peers (on)

- `CeilingRaise.Run` (`ceiling <db>`; in the acc reweighter's step: `accreweight ... rescore`, the autoreweighted
  FullPipeline; no longer in `rerate` or the plain pipeline, since it reads scores): each Standard map's amazing-play acc
  is its best top-1000 nomod acc (corrected to the median map's number of contenders) blended with the map-data model's
  prediction (weight n / (n + 10)). Maps whose ceiling (pp there) is under their peers' (Standard maps within 0.5 stars,
  30+) median - 3% get a pure power of their acc curve from predicted acc - 2% up (no change under it), reaching the
  target at the ceiling's acc, a 100% play at most x1.2. Faded in by stars from 4.5 (none) to 5.5 (full): maps under ~5
  stars stay under ~700. Every other map is unchanged: it raises maps that are under, not a global buff.
- `TopTiltCap` 3: loose enough that the tanh bound stays a plain power (the raise only grows with acc, no slope drop).
- On `exp-lownote-ar.db` -> `exp-ceiling2-ar.db`: 1002 maps raised (acc pp at their ceiling x1.022 median, x1.088 at
  most); maps' best play spread within their stars 10.5 -> 9.8% (5-6), 9.7 -> 8.9% (6-7), 8.4 -> 7.7% (7-8), 7.1 ->
  6.4% (8-9) with the median +5 and the 90th percentile and max unchanged; maps with a 700+ best play 657 -> 677; the top
  end 802 -> 805 (800+ plays 1 -> 2); the median player 593 unchanged, top 10 +0.07%; under 5 stars 700+ plays 18 -> 19;
  #1-play outliers 12 -> 12; no new slope drop on the pp grids.
- Without the star fade, plays at 700+ under 5 stars went 18 -> 48 (Easy maps in the top 100's top 20 4.2 -> 7.5%).

## Empirical stars (Leaderboards page, Ratings view)

- `Leaderboard.EmpiricalDifficulty` / `EmpiricalStars` (`LeaderboardsRefresh.RefreshEmpiricalStars`, in Refresh and
  `balancemetrics`): a star-free yardstick from scores, a diagnostic. logit(acc) = skill - difficulty fitted at the 75th
  percentile (nomod, players with 50+ plays among the top 20000); empirical stars: the median stars of the 81 maps of
  most similar difficulty. Split-half reliability 0.998, correlation with stars 0.988.
- Ratings view: "Empirical ★" and "★ - empirical" (highlighted from +-0.5). Speed maps read +0.4 stars over (pass
  difficulty isn't in it, by design), low note maps -0.36. The maps under their peers by stars are the same by empirical
  stars (97% overlap): the ceiling raise's targets aren't from mis-starred maps.

## Ceiling raise from map data (v1, replaced by v2; its target knots and scale removed)

- `Refresh/Tools/CeilingRaise.cs` (generated from `balance-analysis/goals/ceiling_fit.py`), `ceilingfeatures` / `ceiling`
  commands: a ceiling model predicts from map data alone where an amazing play lands against the predicted acc (held-out
  R^2 0.48, stars only 0.16); maps whose ceiling (pp there, x1.10 to the specialists' level) is under a target by stars
  (at most 690 up to 4.5 stars, then 800 minus the model's uncertainty: 737 at 5.5, 758 at 7.5, 779 at 9.5, 788 from
  11.5) get a raise-only top tilt (the top tilt's machinery), replacing the mid star top bonus.
- **Was off** (`TopTiltCap` 0, mid star top bonus kept): on a real run the top end went 802 -> 985pp (2287 plays 800+), maps'
  top plays vs their stars spread 8.6 -> 14.9%, the top 10 +21% pp (the median player unchanged). The ceiling acc sat
  under real top plays (the x1.10 was applied in pp, not in acc), which got the tilt's x1.3 bound instead of the target,
  and the bound's saturation lowers the curve's slope there (a bump) on 2959 maps.

## Top tilt from specialists (tried, removed)

- `Refresh/Tools/TopShapeFitter.cs`, `PpFormula.TopTiltMultiplier`, `Leaderboard.TopTilt` / `TopTiltAnchor`, `topshape <db>`:
  per map, a smooth tilt of the acc curve's top (no change under the map's other players' median acc, a power of the
  curve over it, every play's change bounded by `TopTiltCap`), fitted on each kind of map's 40 best specialists so the map
  pays its best players like their other maps. Runs after the acc reweighter (`accreweight ... rescore`, FullPipeline).
- **Off** (`TopTiltCap` 0): on a real run the top 100's pay spread across maps went 5.47 -> 5.58%, maps' top plays vs
  their stars 8.58 -> 8.61%, the nomod top end 786 -> 817pp, and the specialists lost 150-226pp. The emulation's 36% of
  the held-out gap removed was mostly a bias (the panel's better plays sit over the other players on every map), and
  the per-map part reads a specialist's lucky plays as overpaying maps.
- `pp`, `ppshape` and `ppat` check the database schema first (they failed on databases without the newer columns).
- Removed 2026-11-06 (`TopShapeFitter.cs`, `topshape`): the tilt machinery (`TopTiltMultiplier`, `TopTilt` /
  `TopTiltAnchor`) stays for the ceiling raise, whose `CeilingRaise.Clear` now clears the tilts before the reweighter.

## Low note nerf off (Quiet Water Easy 100% = 600pp)

- **`CurveSettings.LowNoteRefMultiplier` / `LowNoteMinMultiplier` 0.8031 -> 1** (the length nerf and the low note speed
  blend stay). Nothing short of 1 reaches 600: the nerf scales the whole curve, so stars move with it (Quiet Water Easy
  2.08 -> 2.51) and the low star bonus falls. For the same reason it never changed what low note maps pay against maps of
  their stars (-8.6% for the same players, left as is: buffing it creates outliers where top players haven't played).
  - Checked for maps a top player hasn't played yet (`ppat`: every version's pp at given accs): at the predicted acc
    + 0.15 points (above 97% of the top 100's low note plays, whose median is -0.49) no low note version passes the best
    existing play of normal maps of its stars (max 642 -> 670pp); at + 0.30, 6 -> 29 do (mostly SS on 3-star Easy maps at
    99.7-99.9%, by ~10pp), 7 over 700pp.
  - Real recurve + acc reweighter: Quiet Water Easy 100% 497 -> 600pp, low note maps' best play 678 -> 693pp, their 600+
    plays 22 -> 56; RTX 20000 Easy (20 notes, 616-626pp at 99.6-100%) became the best play of 1.6-2.2% of its players
    (mostly ranked ~150-1000); the top 1000's average pp and the 700+ / 800+ counts unchanged.

## Acc reweighter 2.2x faster, same results

- The player-adjusted worth fit (`BalanceTuner.PlayerAdjustedItemValues`), ~93% of the reweighter's time, took each
  group's, map's and distance bin's 75th percentile by sorting its residuals on every one of its 30 iterations; it now
  selects the two values it needs (quickselect, linear). Same values: every reweight multiplier identical. Full
  reweighter 6:41 -> 2:58 (the re-score after it unchanged, ~1 min).
- Not done (would change results slightly): the fit hasn't converged at 30 iterations (the largest map term still moves
  ~0.025% per iteration), so stopping early or starting from the previous candidate's fit isn't free.

## Leaderboards page: column views and balance metrics

- **Views** (Overview / Ratings / Worth / Balance / Map) swap the metric columns after the map, difficulty, tags and stars,
  kept in the URL with the sort and filters. Overview has pass / acc / tech in one cell (each sortable); Worth draws Mean,
  Median, P75 and P90 on a -15% ... +15% strip next to the spread.
- **Emulated top play** (`EmulatedTopPp` / `EmulatedTopAcc`, with the map's best nomod play `TopPlayPp`; Overview and
  Balance views, and on each map's page): the pp a play at the predicted acc + how far above it the world's best land on
  maps of its stars would get (median of best acc - predicted acc over maps with 10+ top 100 plays, per star: +0.12-0.20
  points at 2.5-4.5 stars, +0.41-0.47 at 9.5-12.5, -0.10 at 14.5), at most 100%, no modifier. For maps nobody strong has
  played: median 654pp, highest 795 (The Purple Dimension), above the actual best on 68% of maps (+32-38pp at 4-8 stars,
  +4-15 at 12+); OneSaber maps have the most room (Ashed Wings E+ best 653, emulated 792).
  - **Best specialist top play** (`SpecialistTopPp` / `SpecialistTopAcc`, next to it): at the acc the best specialists of
    the map's kind reach (1-star band x pass / tech share terciles; of its 3 best players by their 5 best plays there, the
    highest median best acc - predicted acc over their 10 best plays, at least the typical offset). The typical one is a
    median: Bizzy825 beat it on 36% of their plays (up to +18.8%), Bytesy 21%; the specialist one 9% (at most +11.2%) and
    3% (+4.6%), oermergeesh never. Median 696pp, highest 853 (-Totsuka no Tsurugi- E+ and Godspeed Expert, whose best
    plays are 683 / 678: the Acc AI's wrong prediction there).
- **Balance metrics** (`LeaderboardsRefresh.RefreshBalanceMetrics`, in every refresh; `balancemetrics <db>` fills older
  databases in ~11 s), nomod, players with 50+ ranked plays, maps with 30+ of them: `Top20Share` / `Top50Share` (share of
  its players with it in their top 20 / 50), `Top5Relative` (its 5 best plays vs maps within 0.5 star with half to twice
  its plays), `PlayersRankRelative` (its players' median rank vs maps of its stars: top 20 shares and top 5 depend on who
  plays a map) and `AccVsPredicted` (each player's acc - predicted acc there minus on their other maps of those stars).

## OneSaber: half the pass per hand, acc pp buff instead of the one saber nerf

- **`ONE_SABER_NERF` removed** (Analyzer, was 0.343: OneSaber pass x0.657): each hand is half of the pass, pass x (1 +
  hands ratio) / 2, so OneSaber pass x0.5. Standard maps with one-handed parts move with it.
- **`PpFormula.OneSaberMultiplier`** (RatingAPI, not in stars): OneSaber acc pp x1.08 above a reference of predicted acc
  minus 2 x (1 - predicted acc) (eased over +-2%), faded in from 6 to 8 stars (`OneSaberBuff` / `ErrorOffset` / `Width` /
  `BuffStart` / `BuffFull`; `OneSaberNerf`, below the reference, is 0).
  - Measured per score against the player's own Standard plays at the same stars. With the old nerf, OneSaber paid
    ranks 1-100 / 101-500 / 501-2000 / 2001-5000 / 5001-15000 / 15001+ -4.0 / -4.6 / -1.1 / -0.1 / +1.3 / +3.1%; at 50%
    per hand -5.2 / -6.0 / -2.6 / -1.8 / -1.0 / 0.0%. The Acc AI overestimates OneSaber acc more on harder maps (players'
    median 1-2% under it on 3-4 star maps, 8-13% on 9-12 stars), so a nerf below the predicted acc itself hit the hard
    maps everyone plays far under it (0-5 / 10+ stars +7.6 / -9.3%). With the lowered reference, a buff above it alone
    evens the ranks out; the fit wanted no nerf below it. The fade keeps easy OneSaber maps (already +5%) from new top
    plays (Wheels on the Bus Easy 660 -> 699pp without it).
  - Emulated: ranks -0.7 / -2.0 / +0.7 / -0.4 / -0.7 / 0.0%, all OneSaber -1.7 -> -0.3%; top OneSaber plays per star
    band under Standard's 99.99th percentile (7-9 / 9-11 / 11+ stars 633 / 637 / 648 vs 708 / 723 / 757pp). Left: by
    map (0-5 stars +5%, 10+ -5%), for the acc reweighter.
  - Balance tuner: the one saber knob is gone; `RatingConstants.OneSaberNerf` 0.5 records what a database was rated with.
- **`OneSaberTopBuff` 0.1** (tried 0.3 first, below): OneSaber acc pp also x1.3 above the predicted acc itself (eased over +-2%), faded in from
  4 to 6 stars (`OneSaberTopStart` / `Full`). Judged on the project's goals instead of "pays like Standard of the same
  stars": OneSaber maps were in as many of their players' top 20 as Standard maps of their stars, but their top 5
  plays were 6.7% under (only 4 of the 63 top 100 players with a OneSaber play had one in their top 20; best one median
  590pp vs their #20 655). From a lower reference (predicted - 0.5 x its error) a OneSaber map became the best play of
  10-23% of its players (Standard's 99th percentile 2.8%). Without the fade, Wheels on the Bus Easy / Higher Ground
  Easy made 772 / 728pp.
  - Real rerate + acc reweighter, against Prod Autoreweighted: top 5 plays -6.7% -> -1.1% of Standard maps of the same
    stars (under 6 stars still -9.6%), top 20 shares the same (+0.4 points), no map worth nothing, best play shares at
    most 4.7% (unchanged), every star band's top OneSaber play under Standard's 99.99th, OneSaber 700+ plays 0 -> 1, no
    800. Top 100 players with their best OneSaber play in their top 20: 4 -> 9 (101-500: 27 -> 30), its median 590 ->
    602pp. Players with a OneSaber play: ranks 1-100 / 101-500 / 501-2000 +13.6 / +13.2 / +7.3pp on average, 2001-10000
    / 10001+ -3.9 / -9.7pp (their OneSaber plays were overpaid by the old nerf).
  - 0.3 overshot: top 5 and top 20 shares depend on who plays a map, and each top 100 player got 2.8% more from a
    OneSaber play than from their own Standard plays at those stars (5.3% near the predicted acc). 0.1, real rerate +
    acc reweighter: per player ranks 1-100 / 101-500 / 501-2000 / 2001-5000 / 5001-15000 / 15001+ +1.0 / -1.0 / +1.1 /
    -0.6 / -0.9 / -0.4% (Prod -4.3 / -3.9 / -0.2 / +0.7 / +1.3 / +2.4%), top 5 -6.7% -> -4.5%, top OneSaber play 690pp,
    no 700+. OneSaber maps are played by stronger players than Standard ones of their stars, so their low top 5 is real.

## Acc reweighter: low star maps reweighted too

- **`AccReweighter.MinStars` removed** (was 4.326: maps under it kept ×1), and with it the low-star top play nerfs
  (`MinStarsNerfs`), which only ran on those maps. Low star maps now go through the worth fit like the others;
  `LowStarTolerance` and `LowStarMaxChange` still soften their nerfs up to 4.33-5.23 stars.
  - Impact (Dev Acc Mid Star Top Bonus v3, against its autoreweighted DB): under 4.33 stars the multipliers' sd
    0.4-0.9% -> ~2% (3-4 stars mean +0.75%, x0.93-x1.12; Crying for Rain Easy, worth +21%, x0.999 -> x0.929). Above, 7+
    stars move by 0.36% sd (the largest buffs a little smaller), 9.5+ +0.05% on average. Plays over 600 / 650 / 700 /
    750pp 31,731 / 6,701 / 814 / 68 -> 31,781 / 6,728 / 813 / 67 (+6 over 700pp under 4.33 stars). Players with 5+ low
    star plays in their top 100: ranks 1001-10000's pp curves smoother for 66% of them, the others' about the same.

## Parity and swing directions from a model trained on replays

- **The Analyzer's parity is a model** (Analyzer `BeatmapScanner/Parity/MlParityModel.cs`), trained in `beatsaber-replays-ai-2`
  `paritymodel/` on the top 10 nomods replays of 8,142 Standard leaderboards (ranked and the Acc AI's unranked lists): the
  players' forehand / backhand at every cut (calibrated per replay and hand, left-handed replays mirrored back), their cut
  direction, and whether their saber reversed between two cuts. A bidirectional GRU over each hand's swings with a map
  style vector (3 models averaged) and gradient boosted trees give per swing scores and per swing pair scores of keeping
  the parity, decoded with Viterbi, so a hand's parity is consistent from start to end. Map data only at rating time.
  - Test split (1,219 maps, songs never trained or tuned on), against `ParityPredictor`: swing pair errors 1,966 -> 782
    (1,275 -> 310 where 90%+ of the players agree; half of the rest is where players split), 110 maps better / 17
    worse; palm-up sections 90.1% -> 94.9% of the swings right; down -> dot -> down errors 397 -> 93.
  - **Merged swings**: where the players hit two Analyzer swings with one (fast dot streams, 3,790 pairs; the Analyzer's
    grouping is otherwise 99.5% precise / 98.5% complete), the swings are joined before swing creation (56.5% found at
    97.3% precision) instead of being a reset.
  - **Swing directions**: every swing takes the model's direction (Analyzer `ModelDirections`; arrows kept within their
    cut tolerance, 0.05% clamped), 10.6 -> 5.1 degrees mean error against the players' cut directions. Single dots keep
    their per-position arc offset.
  - The Analyzer's default (`ParityModel.Current`; both hands are preprocessed first), with ONNX Runtime and the model
    files embedded in the Analyzer (`parity_nn.onnx` 14 MB, `parity_trees.gzbin` 2 MB). `ParityPredictor` stays as the
    fallback for hands too short for the model and for the training data export. 114 ms per map (a map's result is
    reused for its speed modifier ratings).
  - Tools in the Analyzer's Benchmark project: `paritymaps` (the model's map data, exported with `ParityPredictor`),
    `parityml-verify` (the C# port against Python: tree inputs bit-exact, the same parity on every reference swing),
    `paritybench`. portaBLe: `parity=dp` on `rerate` / `paritycheck` rates with the old predictor.
- Recalibrated for the model's directions (real cut directions turn about 16 degrees between swings on a plain down / up
  stream, find more linear swings and register some of a linear run's travel):
  - Rotation: small turns kept with almost no weight, rotation x (1 - e^(-(rotation / 30 degrees)^3)) (16 -> 2.3, 45 ->
    43.5, 90+ whole) (`SwingMovement`).
  - `LINEAR_PASS_SLOPE` 0.375 -> 0.15 (worth slope by linear share +0.054 -> -0.021), `ONE_SABER_NERF` 0.474 -> 0.343.
- Analyzer (Loloppe): angle strain without its soft cap, tech averaged over the hardest half of the swings (was 75%).

## Raw ratings: no power to look like prod's

- **Tech** = `BALANCED_TECH_SCALER` x swing tech x pass factor, without the power 0.8015 and the top compression above 15;
  **acc** = `ACC_SCALE` / curve, without the power 0.8222; **stars** = pp of a 96% score / 83.6925, without
  1.1653 x ()^1.17507. Acc and tech pp are linear in them (`PpFormula.AccRatingPower` / `TechRatingPower` removed).
  - Scales: `ACC_SCALE` 13.5382 -> 14.8727 and `AccWeight` 21.584 -> 34.519 (the same median acc rating and acc pp),
    `BALANCED_TECH_SCALER` 27.08 -> 43.948 and `TechWeight` 0.0979 -> 0.13657 (the same tech pp), then
    `BALANCED_TECH_SCALER` 10 with `TechWeight` 0.587 (balance tuner: tech share slope 0).
  - Star thresholds converted, new = (old / 1.1653)^(1 / 1.17507) (7 stars -> 4.6, 4 -> 2.86); widths by the local
    slope: curve power ramps, the mid star top bonus, the speed blend (midpoint 6 -> 4.03, width 1.25 -> 0.72), the acc
    reweighter's low star bounds and bandwidths, the balance tuner's worth kernel, in-range margin and distance bins, song
    recommendation windows. Low star bonus refit on the new stars: 0.01948 x (5.504 - stars)^1.98. The balance tuner and
    leaderboard refresh use half-star bands.
  - Multipliers on the acc rating move pp by themselves now, not to the power 1.2163: the hard swing correction (slope
    0.02 -> 0.0243, cap 0.12 -> 0.148) and the acc reweighter's bounds (`MaxChange` 0.11 -> 0.1322, `LargeGapMaxChange`
    0.16 -> 0.1911, `LowStarMaxChange` 0.10 -> 0.1203) keep their pp. Score modifiers multiply the raw ratings (a +4%
    modifier: +4% acc / tech pp instead of +4.9%).
  - `TechTopKnee` 9 -> 9.7 on the linear tech at the 43.948 scale (median about 9.4, p99 about 39), 2.207 at the 10 scale
    (the same maps compressed): tech share slope -0.010 at 8, +0.0085 at 11.1, +0.037 without the compression (43.948
    scale).
- Rerated Dev Acc copy (not uploaded), with the parity model, its directions and the Analyzer
  changes above: balance tuner worth spread 0.03153 (tech slope +0.0015, pass +0.0047, OneSaber +0.0001), against
  0.03137 with the parity model and the Analyzer's old directions. Pass unchanged (median 4.54), acc median 8.73.
- **`StarDivisor` 83.6925 -> 54**: stars about prod's numbers again (7 prod stars -> 7.1 instead of 4.6). Every star
  threshold above x 83.6925 / 54 = 1.54986: curve power ramps (very low 3.35-5.17, low 6.89-9.33), the mid star top bonus
  (6.25-7.13-7.99-9.24), the speed blend (midpoint 6.25, width 1.108), the acc reweighter's low star bounds (4.43-5.35,
  `MinStars` 4.43) and bandwidths (0.867), the balance tuner's worth kernel (0.217), in-range margin and distance bins
  (0.433), the worth rank neighbourhood (0.433), song recommendation windows. Low star bonus 0.008181 x (8.5304 -
  stars)^1.98 (the same bonus). The balance tuner and leaderboard refresh are back to 1-star bands (13+); the tuner's
  700pp+ count is under 9 stars.

## Tech top compression from the 89th percentile, no very high pass buff

- `TechTopKnee` 2.207 -> 4.5 and `TechWeight` 0.587 -> 0.47: the knee sat at the median tech, so half the maps were
  compressed and the highest tech ones underpaid (P75 worth, top 10% of tech -0.6 to -0.8%, players ranked ~10000 -1.6 to
  -2.7%). Now -0.4 to +0.5% (top 100 about 0), the 75-90th percentile +0.8%, under the median -0.5%; worth RMS 0.0308 ->
  0.0312. Knee 3.5 left the top under, 6 overpaid it.
- `HIGH_PASS_BUFF` 0.001 -> 0 (off): pass 13.5+ maps about +0.6% -> +0.2% over others of their stars.
- Tried with `reacc` on copies of the 83.69-star rerate (`StarDivisor` 83.6925). The balance tuner then suggested
  `TechWeight` 0.361 (tech share slope +0.016 -> 0, worth spread 0.03191 -> 0.03190); a real `reacc` with it left the top
  3% of tech -1.0 to -1.5% and 700pp+ scores 620 -> 491, so 0.47 stays.
- Uploaded (rerated with `StarDivisor` 54): "Dev Acc ML Parity" db-20261102035049-4276.db and "Dev Acc ML Parity
  Autoreweighted" db-20261102035820-7858.db (acc reweighter worth spread 0.0319 -> 0.0218).

## Low star speed blend again, from an 80% to a 20% nerf

- `RatingsController.BlendLowStarSpeeds` back (reverting `adc76fb`), with the share of a speed modifier's difference from
  nomod kept going from 20% on the lowest maps to 80% on the hardest (was 0% to 100%): `LowStarSpeedMinShare` 0.2 +
  0.6 x the sigmoid (midpoint and width on the new stars, above).

## Tech from rotation^1.5 and a soft capped angle strain

- **Swing tech = soft capped angle strain + 4.649 × rotation^1.5** (Analyzer `AngleStrain` `STRAIN_SOFT_CAP` 1.5,
  `AnalyzeMap` `ROTATION_TECH_SCALE` / `ROTATION_TECH_POWER`; was strain + rotation). Strain is 1.5 × tanh(strain / 1.5):
  ordinary swings unchanged (45 degrees off natural 0.25 → 0.24), the extreme ones held under 1.5 (160 degrees 3.16 →
  1.46). Large turns count more than small ones (on average twice the plain rotation). The pass rating's stress keeps the
  plain strain (`SwingData.AngleStrainTech` is tech's). `BALANCED_TECH_SCALER` 20.611 → 14.707 keeps the tech scale (p50
  3.84, p90 7.36, p99 12.43).
  - Why: the top of the tech ratings went to extreme wrist angles over turns (Sanity Krush ExpertPlus, 77% of its tech
    from inverted forehands 160 degrees off). Now stasis ExpertPlus leads (17.41, then Sanity Krush 16.69, I Love It,
    Sacrifice of Fools, Konpeito Extremists); FAR OUT, #1f1e33, PISSCORD and Official move into the top 10, D/N/A,
    Medicine Expert and Gravisphere Crisis down. Tried first: a lower strain weight (Sanity Krush first down to 0.3),
    soft caps alone (it stays first), tech over fewer swings, linear strain (low star maps' tech up).
- Refit for it (P75 worth): `PpFormula.TechTopKnee` 12 → 9 and `TechAccExponent` 3.27 → 3.2 (tech 9-14 maps 1.2-2.2% over
  without; tech share slope +0.009 → +0.002), `PpMultiplier` 1.0199 → 1.0299 (players' pp back: #1000 15074, 15093
  before), `HIGH_PASS_BUFF` 0.0025 → 0.001 (pass 14.5+ maps +1.8-1.9% over after the tech refit, now +0.9-1.1%).
- Dev Acc: P75 worth RMS 0.0292 → 0.0295 (5-8 stars 0.0228, 8-11 0.0267, 11+ 0.0284), the cost of the new order; with
  the acc reweighter 0.0211 → 0.0213. Uploaded as `db-20261030224654-3714.db` and `db-20261030224738-6540.db`
  (autoreweighted).

## Worth from the 75th percentile

- **`BalanceTuner.PlayerAdjustedQuantile` 0 → 0.75**: worth fits each player's level, each map's pay and the distance
  term to the 75th percentile of the scores' residuals instead of their mean, so it follows each player's better efforts
  on the map, which is what their pp is made of. `Leaderboard.Worth`, the SS / FS / SF worths, worth by player rank, the
  balance tuner and the acc reweighter all use it; `WorthMean` keeps the mean. The balance tuner's and acc reweighter's
  outputs record the measure as "PlayerAdjusted P75".
  - Why: the mean also follows the low effort tail. It tilted worth by note count (maps with twice the notes +0.015 at
    8-11 stars, +0.018 at 5-8 stars), while at P75 the tilt is gone from 5 stars (+0.000 / +0.004 / −0.006 by band).
    Turning the Acc AI's farmability scaling off flattened the mean but overcorrected P75 and inflated pp (about +3.8%).
  - Rerated Dev Acc copy (`worth`, no re-score): every map's worth now equals its P75 column.
  - Databases refreshed before this keep the mean in `Worth` until `RefreshWorth` / `RefreshEverything` runs on them.
- **Acc reweighter retuned for it:** `NoisePerScore` 0.28 → 0.10, the P75 worth's measured noise per score (new
  `worthnoise` command, `BalanceTuner.WorthNoise`: each map's worth from two random halves of the players; 0.102, the
  mean's 0.126). `WorthLimit` 0.03 → 0.025, `LargeGapFrom` / `LargeGapFull` 0.04 / 0.08 → 0.033 / 0.066 and
  `ResponseNoise` 0.02 → 0.016: × 0.82, the P75 worth's spread against the mean's.
  - Why: 0.28 was 2.2× even the mean's measured noise, and with P75 it held back gaps of 4.5× the noise: the reweighter
    moved maps less than on the mean (mean multiplier 1.2% against 1.6%).
  - Dev Acc rerated, then reweighted (P75 worth RMS, unreweighted 0.0304): old settings 0.0236, only the × 0.82 scaling
    0.0232, `NoisePerScore` 0.15 0.0225, 0.10 0.0222 (5-8 stars 0.0137 → 0.0107, 8-11 0.0158 → 0.0136, 11+ 0.0165 →
    0.0132); held-out spread unchanged (0.0092-0.0094), 2173 maps changed (1488), mean multiplier 1.7%. The guard
    tolerances scaled the same way changed nothing.

## Corrections checked again on the P75 worth

Each correction's variable against the P75 worth of the rerated Dev Acc (new parity, before the acc reweighter), every
change tried alone first (`reacc`, new: acc ratings from the stored predicted acc with any `AccRating` correction constant
or pp formula setting, then re-score), then together. The low star corrections were left as they were.

- **`PpFormula.TechAccExponent` 3.5 → 3.27**: tech 9-13 maps were 1.3-1.6% over the others of their stars, tech / stars
  0.75-1.2 at 10+ stars 1.3-1.9% over; now 0.8-0.9%. The balance tuner kept `TechWeight` (tech share slope +0.006, within
  its tolerance); 0.131 would have done the same as 3.27, with a slightly higher spread. Tech isn't rescaled: its
  distribution didn't move (p90 7.25 → 7.32), only the maps that lost false resets went up (top 18.0 → 20.6).
- **`HIGH_PASS_BUFF` 0.0055 → 0.0025**: pass 14+ maps were 1.4-2.3% over; now 0.6-1.3%.
- **`HIT_DISTANCE_EASY_SHARE` 0.2** (new; was 0): a fifth of the hit distance correction stays above 97.5% predicted acc.
  Easy maps over 0.7 m were 1.1% under; now 0.2%.
- **`HARD_SWING_KNEE` 2 → 1**: the maps just past the knee were still 0.3-0.7% under; now about 0. A slope of 0.03 instead
  left them under. With the lower tech exponent the 700pp+ scores spread over more maps (447 → 484, at most 26 → 15).
- Together: P75 worth RMS 0.0304 → 0.0292 (5-8 stars 0.0232 → 0.0225, 8-11 0.0268 → 0.0258, 11+ 0.0300 → 0.0280), players'
  pp about the same (#1 −0.4%, #1000 −0.5%), 700pp+ scores 878 → 866.
- Tried for the highest tech maps (Sanity Krush ExpertPlus: 77% of its tech is angle strain, from inverted forehands
  160 degrees off their natural direction), neither kept:
  - Arrows at the angle players cut them (offsets fitted on the replays: players cut 10-25 degrees towards the parity's
    natural direction): tech p90 7.32 → 6.64, the tech 9-12 overpay mostly
    gone, but the P75 worth RMS 0.0293 at best (`TechAccExponent` 3.4) against 0.0292; in rotation too, 0.0295.
  - A softer strain past a knee (90-120 degrees, x0.25-0.5 above): top tech
    15.7-16.2, RMS 0.0294. Neither changed what those maps pay (Sanity Krush stays at 12.8 stars, P75 +0.045-0.048):
    tech pp above 12 counts a third, and their stars come from the acc rating.
  - Also tried and dropped: angle strain linear in the angle (strain became 83% of tech everywhere, low star maps'
    tech up), a lower strain weight (Sanity Krush stays first above 0.3), repositioning in tech, parity comfort scaled by
    the gap between swings (Wommotion read right, but more swings wrong elsewhere).
- Checked and kept: the slider tilt (flat at every slider share), the hard map correction (`HARD_MAP_SLOPE` 1.6 only moved
  96-96.75% from −0.0076 to −0.0063 and added 158 700pp+ scores), the pass pp compression. Not settled: hit distance
  0.62-0.7 m under 97% predicted acc stays 0.8% under whatever the correction's strength (its shape, not tried). The mid
  star top bonus can't be checked on worth (worth is against maps of the same stars).
- **`ONE_SABER_NERF` 0.39 → 0.474** (Analyzer): the balance tuner's suggestion on the P75 worth (OneSaber gap +0.010 →
  0). The nerf applies to every map by how one-handed its pass is, so it also lowers the pass of 2138 Standard maps with
  one-handed parts (up to −12pp on a score); the P75 worth spread of Standard maps is unchanged (0.0292).
  Its `RatedWith` defaults now match the Analyzer (were pass 0.7721 / one saber 0.44, the Analyzer's 0.7115 / 0.39), and
  the new `balancetune` command runs it on any database.
- **Tech rating top compression, display only** (`Ratings.TechRatingKnee` 15, `TechRatingSlope` 0.53, Analyzer): above 15
  each point of the tech rating counts 0.53, so the top stays near 18 (Sanity Krush ExpertPlus 20.64 → 18.0, SONG
  REQUEST 19.74 → 17.5) after the parity rework lifted the maps it had read with false resets. `PpFormula.TechPp` undoes
  it before its own compression (`Ratings.UncompressTech`), and `PpCalculator.ScorePp` scales the uncompressed rating by
  the modifiers' multiplier (NA's −0.3), so tech pp and stars are unchanged: a rerate without it gives
  the same pp on every score (at most 0.0001pp apart, players 0.002pp). Databases rated before it
  need a rerate (their stored tech isn't compressed, and the pp formula would now uncompress it).

## Acc reweighter: maps with a thin worth kept at ×1

- **`AccReweighter.MinWorthScores` 40**: maps whose worth before the reweight rests on fewer in-range scores
  (`BalanceTuner.WorthEvidence`) keep ×1, like those under `MinNotes` (and `MinStars`, since removed). Their scores still count.
  - Why: the noise dead zone already shrinks their own gap to almost nothing, so they were moved only by the slope
    correction terms and the star range centering. A map just over the worth measure's 20 score minimum also loses its
    worth once its stars or its players' levels move, so the Leaderboards page showed a multiplier on a map without a
    worth: The Purple Dimension ExpertPlus (16 stars, 461 scores, about 20 in range) ×1.0087, worth before +0.007,
    target +0.007, worth after none.
  - Dev, 28 Oct (estimated on the stored worth): 14 of 3955 maps with a worth, which had moved 0.7% on average (5.2%
    at most).

## Song recommendations: easier maps by default, Easier maps slider

- **Easier weight 50 → 100** (`RecommendationOptions.EasierWeight`): most suggestions are now under the player's level
  (median −0.34 stars against +0.20), and they find as many of the maps that went on to enter players' top 50
  (`songreceval`, 200 players, samples 7 / 11: +0.4 [−0.8, +1.6] / −0.7 [−2.0, +0.6] points). Before the star window,
  Easier 100 found fewer (−1.9).
  - Other ways under the level cost more: level offset −0.5 / −1: −1.3 / −3.4 points (median −0.14 / −0.50); a window
    reaching only 0.75 / 0.5 / 0 stars above the level: −1.0 / −2.2 / −6.1 (median −0.11 / −0.24 / −0.56).
- **Neutral players** (`RecommendationOptions.NeutralPlayers` = 3, `SongScorer`): each candidate's Style is pulled
  toward the pool's mean as if 3 more linked players had it there, (style × n + mean × 3) / (n + 3), n its distinct
  linked players. One peer sharing many seeds with the player linked each of their top plays from every shared seed,
  outliers outside the player's skillset included, above maps several peers agree on; such a map now keeps a quarter
  of its pull. A safeguard: as many of the maps that enter players' top 50 found (`songreceval neutral`, 200 players,
  samples 7 / 11, k 1 / 2 / 3 / 5 / 8: +0.2 / +0.1 / +0.1 / −0.1 / −0.4 and −0.1 / −0.1 / 0 / 0 / −0.2 points, every
  interval across 0), the suggestions' median 0.03 stars nearer the level.
- **Easier maps slider** on the page, 0 to 100 (100 by default): 0 for suggestions at the level or a little above.
- **SmartSongSuggest's link distance removed** (`LinkedPlayerFinder`, `RecommendationOptions.LinkKeepPercent`): its
  pruning was already off (keep 1), as the peers are the scorers nearest the player's pp. Also tried and not kept
  (`RecommendationEvaluation`): peers ranked by that distance (|(peer pp / player pp)^e − 1|, e 1 / 2.5 / 5: within
  ±0.2 points), and a Skillset factor favoring maps of the pass/acc/tech balance of the player's best plays (+0.2 /
  +0.3 points at weight 25, less above, and suggestions pulled under the level).

## Linear maps: pass buff

- **Pass × (1 + 0.375 × (linear share − 0.3))** above a 0.3 linear share (Analyzer `AnalyzeMap.LINEAR_PASS_KNEE` /
  `LINEAR_PASS_SLOPE`, after the tech, which doesn't change): ×1.08 at 0.5, ×1.12 at 0.62.
  - Why: linear maps went from overweighted in prod to underweighted in Dev. Player-adjusted worth of speed / midspeed
    maps of 8+ stars by linear share 0-0.15 / 0.15-0.25 / 0.25-0.35 / 0.35-0.45 / 0.45+: +0.000, +0.006, +0.003,
    −0.006, −0.024 (prod +0.022 at 0.45+), in every pass and tech range; DA'AT Expert −0.067. Linear swings get almost no
    stress: repositioning only counts movement across the swing, and they have no rotation or angle strain, though the
    arm travels the whole height along the swing every time.
  - Tried and not kept: the hand's path instead of the distance between entries (pass +22% on every map, nothing left
    for linear maps once the median was back); the travel along the swing as stress on linear swings, with or without a
    ramp over the run (the most linear maps fixed only by overpaying the 0.25-0.45 ones, whose hardest windows are
    linear too, and a wider worth spread).
  - Impact (Dev, 26 Oct, no acc reweight): by linear share +0.000 → −0.001, +0.006 → +0.005, +0.003 → +0.003, −0.006 →
    −0.001, −0.024 → −0.003; worth slope on linear share above 0.3 −0.092 → −0.005; pass 13+ maps −0.021 → +0.003;
    worth spread 0.0377 → 0.0376; tech-share gap −0.001 → −0.004; DA'AT Expert −0.067 → −0.018 (the rest: players
    score 1.15 points under the Acc AI's prediction there). Speed modifiers' worth unchanged. Pass median +0.3%.

## Low note and length nerf on the whole curve, stars on prod's median

- **Low note and length nerf, on the whole acc curve** (`CurveSettings.LowNoteMultiplier` = `LowNoteFactor` ×
  `ShortFactor`): each is 1 at most, so one of them nerfs a bit, both nerf more and nothing is buffed; a multiplier of the
  whole curve, so it stays smooth (the gain cut above the predicted acc bent it there). Notes: ×0.95 from 20 notes down,
  none from 115 (on ln). Length: ×0.90 from 12 s down, none from 75 s (on ln), in real time, so FS and SF are nerfed
  more (4% of ranked maps under 75 s nomod, 6% FS, 11% SF). The length bonus and the gain cut are gone. 100% on Quiet
  Water Easy (20 notes, 18 s): SS 609, nomod 604 (×0.876, was ×0.80), FS 598, SF 591 (×0.855, was ×0.74); RTX 20000
  Easy (20 notes, 111 s) 614 (×0.95, was ×1.055), so the longer map pays more. A 45 s map with 400 notes ×0.972 (was
  ×1), SF ×0.95. Dev, from a 5% length cap at 18 s: stars of the short maps ×0.994, the short low note ones ×0.982,
  the rest unchanged; top 1000 unchanged. The speed blend is unchanged.
- **Stars ×0.9606, prod's median** (`PpFormula.StarScale` 1.2131 → 1.1653): Dev's ranked stars had drifted above prod's
  (median 7.26 vs 6.97, p99 14.14 vs 13.19), now the same median (6.97; p99 13.59, p1 2.18 vs 1.39, not fitted). The star
  thresholds pp reads are ×0.9606 too (`LowStarCurveStart` / `End` 6.7242 / 9.606, `VeryLowStarCurveStart` / `End`
  2.8818 / 4.803, `LowStarBonusEnd` 8.6454) and `LowStarBonus` 0.006 → 0.0063371 (÷ 0.9606^1.36): every score's pp is
  unchanged.

## Song recommendations: 9x faster, same suggestions

A run took 3.3 s (median of 12 players over the ranks, `songrecbench`), 0.38 s now; `songreceval` 10 players 67 s → 4 s.
Every player's suggestions are the same (the benchmark's digests, songreceval's table).

- **About 1,000 queries became about 80** (`DbBeatLeaderClient`): the peers' top plays in one query
  (`IBeatLeaderClient.GetPlayersTopScoresAsync`), each seed leaderboard read once and kept for the run (the seed
  selection and the peer search asked for the same ones), the seed selection on the plays the pipeline already has.
- **Plain SQL, score columns only**: no EF query, change tracking or join of each score to its leaderboard and player;
  the songs come from a catalog of the file's leaderboards loaded once per database file (`LeaderboardCatalog`,
  reloaded when the file changes, warmed at startup for the main database).
- **Memory-mapped reads** (`PRAGMA mmap_size`): halved the queries' time.
- **Server**: a run stops when its request is aborted; at most half the cores' runs at once (the others wait);
  the last 32 runs are kept 10 minutes, so the playlist download after the page doesn't run it again.
- Tried and not kept: indexes on Scores (PlayerId, Pp) and (LeaderboardId, Pp). Those queries were 10-20x faster, but
  rewriting every score's pp took 43 s against 2 s (the rating pipeline does it on each refresh), and each index adds
  130 MB per database.

## Song recommendations: peers, easier maps, a level where players gain

Measured with the new `songreceval` (holdout: each sampled player's 40 most recent scores hidden, 200 players over
ranks 1-40000): of the maps that went on to enter the player's top 50, how many were suggested (gainRecall), the
difference with the current defaults player by player, 95% interval. Tuned on one sample of 200 players (seed 7),
checked on another (seed 11): the earlier algorithm 9.6%, the current defaults **26.4%**, the popular-maps baseline
13.7%.

- **Linked players are the seed's peers** (`LinkedPlayerFinder`, `IBeatLeaderClient.GetLeaderboardScoresNearPpAsync`):
  on each seed song, the 20 scorers whose pp is nearest the player's own (by pp ratio), instead of its 20 best scorers.
  - Why: the best scorers are far stronger than all but top players, so the suggestions were their top plays: median
    1.9 stars above the player's level (balance tuner's), 4.6 for players ranked 15000-40000. Peers +6.2 points
    [+4.6, +7.8]; ranked 2000-40000 1.8% → 12.1% with the change below. The top scorers are no longer an option.
- **Overweight removed** (`SongScorer`, the page's Overweight weight): SmartSongSuggest's second factor, the average rank
  of the candidate over its links. The port used each linked player's placement on its leaderboard; their position in
  their own top plays (SmartSongSuggest's meaning) did better (+1.7 [+0.2, +3.2]), but once Easier was on any weight on
  it found fewer (it favors harder maps), so the factor went.
- **Easier maps favored** (`ScoringWeights.Easier`, the page's "Easier maps weight"; `SongScorer`): a factor
  1 / (1 + e^(stars above the player's level / 1 star)) in the same 0.5-1.5 range as Style, neutral at the level.
- **Player level: the median stars of the 50 best plays** (`RecommendationPipeline.PlayerLevel`, with their speed
  modifiers; shown on the page, with each suggestion's stars against it). It was the balance tuner's level, the 5th
  hardest of them: the top of the player's range, a star or more above what they usually play (Loloppe 10.92 → 9.68).
  - Where players gain (holdout, 274 players): the maps that entered their top 50 were +0.11 stars from the median
    (median), −1.26 from the 5th hardest, and each player's median gain varied less between players (sd 0.75
    against 0.89). The 10th hardest −0.74 / 0.81, the mean +0.05 / 0.70 (within noise of the median, which a few lucky
    passes don't move).
- **Level offset** (`RecommendationOptions.LevelOffset`, the page's slider, −3 to +3 stars by 0.25): the suggestions
  aim at the player's level plus the offset. It moves the peers (the players about that much weaker or stronger: their
  pp on each seed is the player's times aimed level / level, pp growing about in proportion to stars), the Easier
  factor's center, and the new star window.
  - Moving only the Easier factor's center moved the suggestions' median 0.15 stars per star of offset; with the peers
    too 0.3-0.5. With the window 0.6-0.7 (offset −2 / −1 / +1 / +2: −1.44 / −0.71 / +0.58 / +1.24; 100 players).
- **Star window** (`RecommendationPipeline.StarWindow` 1.5): suggestions are maps within 1.5 stars of the aimed level
  (every candidate when none is). 79% of the maps that entered players' top 50 were within it of their level. At
  offset 0 it changes nothing measurable (−0.1 [−2.0, +1.7] points; 1 star −1.2 and less responsive offsets, 2 −0.3).
  The page shows the range.
- **Few or no ranked plays**: 57% of the players have 1-4 ranked plays. New players simulated (their first 1 / 3 / 5 /
  10 / 20 plays kept, 100 players each, share of their next 40 plays suggested): 6.3 / 6.2 / 7.8 / 8.9 / 8.6%, against
  7.8 / 6.7 / 7.3 / 7.7 / 8.0% for the most played maps around their level (better than the suggestions with 1 play,
  worse with 10). Under `RecommendationPipeline.FewPlays` 10 the page says the level and suggestions are rough. With
  none (or an unknown id) it says so instead of "No seed scores found". The seeds no longer leave out the weakest
  quarter of the plays (SmartSongSuggest's): that only did anything under 100 plays, where it found slightly fewer
  (3 plays: +0.7 [+0.1, +1.3] points without it).
- **Weights tuned** (`RecommendationOptions`): Style 100, Easier 50 (were Style 50, Overweight 50), the best of
  Style x Easier 0-100 by 25: the suggestions' median +0.3 stars from the level, where the gains are; without Easier
  +1.3. On the fresh sample Easier +2.6 [+1.0, +4.1] before the star window, +1.1 [−0.2, +2.4] with it (the window
  does part of its job). **Link keep
  % 1** (was 0.5): with peers the links are already close, so pruning threw evidence away (+1.7 [+0.5, +3.0]).
- **Top-K split and tuned**: it was both the peers linked per seed and the top plays taken per peer. Peers x plays
  10 / 20 / 40: more plays found more, more peers barely; plays 20 / 40 / 60 / 80 / 120: 0 / +2.0 [+0.8, +3.1] / +1.4 /
  +1.6 / +0.8 points. Now 20 peers per seed (`PeersPerSeed`) and 40 plays per peer (`PlaysPerPeer`). **Seed count**
  stays 50: 25 / 75 / 100 −1.4 [−2.6, −0.3] / −0.8 / −1.2 [−2.2, −0.1].
- **Nothing to tune on the page**: seed count, Top-K, Style and Easier weights and link keep % are fixed at these
  values (`RecommendationOptions`). The form is the player id, the level offset slider and Exclude already played.
- **Seeds panel**: after a run the page lists the seeds used (the player's plays, ticked) and the rest of their plays
  (collapsed, with a filter). They can untick seeds, tick other plays, add any ranked map (search by song, mapper,
  leaderboard id or BeatLeader link, `OnGetSearchLeaderboardsAsync`) and recommend again; reset goes back to the
  automatic seeds, and another player id starts from theirs (`RecommendationOptions.SeedLeaderboardIds`,
  `AddedSeedLeaderboardIds`). Seeds are never suggested back.
  - A map added without a score links the scorers whose overall pp is nearest the player's
    (`IBeatLeaderClient.GetLeaderboardScoresNearPlayerPpAsync`; the player's pp from their plays,
    `RecommendationPipeline.ProfilePp`). Weaker than their own score: every seed linked that way found 20.9% against
    26.1% (−5.2 [−6.8, −3.6] points; the most played maps at their level 13.1%).
- **Results**: cover, song (to its leaderboard page), mapper, speed modifier, difficulty, stars, stars against the aimed
  level, how many peers play it and their average pp on it. The score and factor columns are gone.
- **Tried and rejected** (same evaluation): one candidate per chart with its speed-modified plays merged −0.3
  [−1.0, +0.4], seeds ordered by leaderboard percentile instead of the top 100 +0.2 [−0.8, +1.1], Style and
  Overweight normalized by rank instead of min-max −12.3 [−14.5, −10.1] (Style then pulls the suggestions 1.3 stars
  under the player's level). Worth as a factor (Python prototype, 50 players) didn't help either.
- **Super Faster Song read** (`SpeedModifierExtensions.ParseSpeedModifier`): stored as `SF`, it was only read as `SFS`,
  so 106k SF scores were linked and shown as unmodified plays.
- **One row per chart**: a chart suggested with and without a speed modifier only keeps its best scored one
  (`RecommendationPipeline`). The self-link check compares leaderboards, so a seed played with another speed modifier
  by the linked player no longer comes back as a candidate. The Stars column shows the speed modifier's stars
  (`Song.ModifierStars`).
- **`RecommendationPipeline`**: the page's pipeline (seeds, candidates, already played, scoring) in `SongRec/Core`,
  shared with `songreceval` (`SongRec/Tools/RecommendationEvaluation.cs`).
- **Removed** `MapRecommendation/` (the earlier SmartSongSuggest port) and `SongRec/Export/HtmlReportWriter.cs`, neither
  used anywhere.

## Acc reweighter: low note maps kept at ×1

- **`AccReweighter.MinNotes` 115** (`CurveSettings.LowNoteStart`): maps with fewer color notes keep ×1. Their scores still
  count in every player's worth and the balance.
  - Why: their worth is low because players can't reach the steep top of their curve (Naughty little demon / Your Best
    Friend Normal, 43 / 47 notes: worth −0.13 / −0.17, best scores 98.6-99.3%), not because of their acc rating, so a
    buff only raised what a 100% pays: a 100% SF on Your Best Friend Normal 1165 → 1292 pp (the best score anywhere 816).
  - Dev, 24 Oct: 64 maps kept at 1; pass 1 strength 0.70 as before, top play limiter 249 maps (243), worth spread after
    the limiters 0.0252 → 0.0267 (the most negative maps aren't corrected any more), balance guard passed (pass share
    slope margin 0.0007 → 0.0008), top 1000 16306 → 16313.

## Map tags and inlines

- **New `Statistics.Inlines`** (Analyzer `AnalyzeMap.CountInlines`): a note close enough behind another note in the same
  column and row to be hidden by it, either color, at most `INLINE_MAX_GAP` 1/4 beat after it (the map's beats, so the
  speed modifier doesn't change it; under `INLINE_MIN_GAP` 0.001 beat, the same time, not counted). Vibro counts. In
  RatingAPI's `statistics`, and the new `Leaderboard.Inlines` (stored by `Overwrite`).
- **Tags** (`LeaderboardsRefresh.DetermineTags`, on every `RefreshEverything`; thresholds are the constants there):
  Linear and Fitbeat as before, new **Bomb Reset** (`BombResetsPerMinuteThreshold` 4 bomb resets per minute, 372 maps) and
  **Inline** (`InlinesPerMinuteThreshold` 8 inlines per minute, 111 maps), and the **map type** `Leaderboard.MapType` from
  RatingAPI's tagging model on the acc, tech and pass ratings (acc 1072, tech 718, midspeed 1849, speed 321). New columns
  `IsBombReset`, `IsInline`, `MapType`, `Inlines`.
- **`dotnet run -c Release -- mapstats <wwwroot/file.db>`** (`RatingsRefresh.RefreshMapStatistics`): the Analyzer's counts
  the tags use (inlines, bomb resets, walls, linear %) from the maps folder, then the tags, without rating the maps again.
- **Pages:** tag badges and a tag filter on Leaderboards (kept with a speed modifier), the tags, inlines and bomb resets on
  the Leaderboard page, Inlines, Inlines/min, Bomb resets/min and Tags in Leaderboard Stats (Map traits).

## Low note nerf: a cut of the gain above the predicted acc, by grind time, speed modifiers blended to nomod

- **The low note nerf cuts what grinding adds** (`CurveSettings.LowNoteGainCut` 0.4, `LowNoteGainFullBelow` 70,
  `LowNoteUniformShare` 0): above the map's predicted acc, 40% of what the curve gains over its value there is cut, under
  70 color notes, fading to none at 115 (on ln(notes)). Before, the whole curve was multiplied (×0.80 at 20 notes), which
  also cut the scores of players who don't grind. Maps predicted lower gain more from there to 100% and lose more of their
  100% (Your Best Friend Normal, 47 notes, 99.4%).
- **By grind time** (`LowNoteSpanStart` 18 s, `LowNoteSpanRef` 75 s, `LowNoteSpanWeight` 1, factor 0 to 1.5,
  `LowNoteSpanBonus` 0.2 up to +10%): the cut is times 1 − ln(span / 18 s) / ln(75 s / 18 s), the span being the first to the
  last color note in real time (song time / the speed modifier; new `LackMapCalculation.NoteSpan`, `Leaderboard.NoteSpan`,
  stored by `Overwrite`, `CurvesRefresh.Regenerate` and `RefreshNoteCounts`): all of it at 18 s, none at 75 s, up to 1.5× of
  it on shorter real times; past 75 s, the whole curve × 1 + 0.2 per unit of the factor under 0. A long map with few notes is
  as easy to play but takes longer to grind: RTX 20000 Easy (20 notes over 111 s) paid its top 10 456 pp at 99.4-99.7%,
  Quiet Water Easy (20 over 18 s) 509 at 99.9%.
- **Speed modifiers don't raise these maps' ratings** (`CurveSettings.LowNoteSpeedBlend`, in `RatingsController` and
  `RatingsRefresh.Refresh`): under 115 notes a speed modifier's pass, tech and acc ratings keep (notes / 115)² of their
  difference to nomod (Quiet Water's SF acc rating was 7.6% over nomod). Faster is a shorter grind, not a harder map, so
  with the span factor SS pays the most, then nomod, FS and SF.
- Dev, 24 Oct, a 100% nomod / SS / FS / SF: Quiet Water Easy 553 / 540 / 575 / 603 → 625 / 634 / 611 / 592, RTX 20000 Easy
  579 / 579 / 581 / 600 → 680 / 694 / 664 / 646; the 40-60 note maps 1000-1165 → 900-970 nomod, 770-860 SF. Their worth,
  the balance and the top 1000 unchanged.
- Tried first: pulling these maps' predicted acc towards a reference by note count. It made Quiet Water and RTX 20000 equal,
  but the Acc AI's predicted acc follows these maps' scores closely (correlation 0.89 with their top 10's accuracy, 0.90
  after notes and length), so it spread their worth (Naughty little demon Normal −0.135 → −0.201).
- Curve Explorer: the gain cut, the length and the length bonus.

## Hard swing correction

- **New `Ratings.HardSwingRatio`** (Analyzer `AnalyzeMap`): the mean swing difficulty of the hardest 10% of swings over
  the hardest 8 s stretch's average (both hands, song time; 0 on one hand maps). Above 1, the hardest swings are
  scattered over the map instead of in its hardest stretch. Stored in `Leaderboard.HardSwingRatio` by
  `RatingsRefresh.Overwrite` (new column), so `RatingsRefresh.Refresh`, the balance tuner and the acc reweighter rebuild
  the acc rating with it. Map data only: new maps get it when they're rated.
- **`AccRating.HardSwingMultiplier`:** the acc rating × 1 + 2% per point of (ratio − 1) × pass above 2, up to +12%
  (`HARD_SWING_KNEE` 2, `HARD_SWING_SLOPE` 0.02, `HARD_SWING_CAP` 0.12).
  - Why: maps with scattered hard swings were worth less than others of their stars at every pass (Dev, 24 Oct, no acc
    reweight; −4.8% for (ratio − 1) × pass above 4, +0.8% under 1), most on pass 11+ maps. The pass rating averages
    the hardest windows, so isolated hard swings count little, and the Acc AI predicts the accuracy of cut notes, so
    the misses and bad cuts on them don't count either: the top 300 players' accuracy against the prediction (after
    their own level) was 0.8-1.2% lower on the spikiest pass 11+ maps.
  - A multiplier rather than a lower effective acc: the same acc pp change at every predicted acc (the curve is much
    steeper on easy maps, which is why the hit distance correction is phased out above 97%).
  - Fitted on the worth by (ratio − 1) × pass in memory; 3% per point flattened it fully but put about twice the 30pp+
    top plays on the raised maps.
- **`ONE_SABER_NERF` 0.49 → 0.44:** the correction leaves one hand maps out and raised Standard maps, so OneSaber maps
  went from −0.003 to −0.007 (balance tuner's zero crossing). **`PpMultiplier` 1.0332 → 1.0230** keeps the top 1000's
  average (16398).
- Re-rated (Overwrite, no acc reweight, Dev, 24 Oct), against the same database before:

  | (ratio − 1) × pass | worth | top 1000 | other players |
  |---|---|---|---|
  | under 1 (1060 maps) | +0.008 → +0.006 | +0.006 → +0.005 | +0.008 → +0.007 |
  | 2-3 (877) | −0.006 → −0.005 | −0.001 → −0.001 | −0.006 → −0.006 |
  | 3-4 (270) | −0.020 → −0.007 | −0.010 → +0.001 | −0.022 → −0.009 |
  | 4+ (83) | −0.048 → −0.017 | −0.026 → −0.002 | −0.055 → −0.023 |

  Worth spread 0.0389 → 0.0377, tech share slope −0.0052 → −0.0032 (gap −0.0043 → −0.0030), OneSaber gap −0.003 →
  +0.000, the other slopes and gaps within 0.0007; maps beyond ±5% 619 → 568 (above +5% 268 → 241). 355 maps raised 2%+
  (up to ×1.093, − Divine Light of Myriad − ExpertPlus −0.079 → −0.001, 12.93 → 14.26 stars). Players with a top play
  30pp+ over their second best 2361 → 2350; the raised maps' top plays 1585 → 3242 (30pp+ 149 → 359).
  - Medicine Expert (+0.004 → +0.083) and Muzik Overload ExpertPlus (+0.003 → +0.057) went over.
- Left: most pass 11+ maps far under (worth −3% to −25%: 40 maps, −0.072 → −0.065) stay under. Their worth is the
  same from the top 1000 and from other players (correlation 0.88 on pass 11+ maps), and follows their own accuracy
  shortfall against the Acc AI, which none of the Analyzer's features predicts (a ridge fit on ~35 of them,
  cross-validated: R² 0.15, −0.06% of their −0.84%). That needs the Acc AI's prediction itself (its targets leave
  misses out).

## Acc reweighter: top play limiter

- **`TopPlayMarginPp` 10** (`TopPlayPlayers` 1, `TopPlayMinScores` 30, `TopPlayRounds` 6): after the worth limiter, at the
  real stars, a buffed map's score may pay at most 10pp more than the higher of its pp without reweighting and the
  player's best play on another map. The buff is cut back until no player (with 30+ scores) is past that; it never goes
  under ×1.
  - Why: with ×1.13, Chrome Vox ExpertPlus became some players' top play by ~50pp over their second best.
  - Only what the buff adds is limited. Most top plays far over the player's second best are so without reweighting (309
    buffed maps had one 30pp+ over, 30 of them from the buff); stopping every buff on a map that's already a top play by
    1% cut about 1100 of the 2300 buffed maps and failed the balance guard at every strength.
  - Dev, 24 Oct (with the hard swing correction): 233 buffed maps added more than 10pp, the most Break Expert +78pp (×1.130,
    19 players) and Chrome Vox ExpertPlus +60pp (×1.092, 33 players); 243 maps cut (Chrome Vox ExpertPlus ×1.015,
    Extratongue ExpertPlus ×1.053), worth spread 0.0232 → 0.0253, balance guard passed (pass share slope margin 0.0007).
  - `acc-reweight.json`: `MapsTopPlayLimited`, `TopPlayLimited` per map, the settings.

## Pass pp top compression: knee 10.4 → 13

- **`PassTopKnee` 10.4 → 13** (`PassTopSlope` 0.5, `PpFormula.PassPp`): the knee came from Megametric75, which inflated high
  pass maps' survivors; with the PlayerAdjusted worth those maps paid less than others of their stars. Without the
  compression (tried first) the highest pass maps became many players' top play by a wide margin, so it starts at 13.
  - Dev, 24 Oct, no acc reweight. Per map, for reference, pass 9-10.4 maps are 10.2 players' top play, 1.0 of them by 30pp+
    over the player's second best play:

    | | pass 10.4-13 | pass 13-15 | pass 15+ |
    |---|---|---|---|
    | knee 10.4 (before) | −0.009 | −0.031 (7.9 top plays per map, 0.7 by 30pp+) | −0.030 (6.3, 1.2) |
    | off | −0.004 | −0.011 (11.4, 1.3) | +0.002 (13.1, 3.3) |
    | **knee 13** | −0.004 | −0.015 (11.0, 1.1) | −0.016 (8.0, 1.8) |

  - Without it, The Purple Dimension went from 15 to 41 players' top play and Godspeed E+ from 31 to 58. Knee 12 cut
    pass 15+ little more (1.6 by 30pp+) for pass 13-15 −0.022; knee 14 / 15 let pass 15+ back toward off.
  - Pass share slope +0.0038 → +0.0047, tech share slope −0.0029 → −0.0046, worth spread 0.0392 → 0.0389.
    `PpMultiplier` 1.0369 → 1.0332 keeps the top 1000's average.
  - Left: the 30pp+ top plays on pass 15+ maps are mostly players ranked about 1000-3000 (median 1438; 10 of their 157
    top plays are top 100's), while most of their players get less than on other maps: their pp is uneven between
    players, so no single pass pp value fits both. Pass 10.4+ maps with low tech (< 4.5) still pay less (−0.016 vs
    +0.003).

## Tech pp top compression

- **`TechTopKnee` 12, `TechTopSlope` 0.33** (`PpFormula.TechPp`): above tech 12, each point counts a third for tech pp,
  as `PassTopKnee` does for pass. Sanity Krush ExpertPlus (tech 16.8, the highest tech pp share, 26%) was the biggest
  ExpertPlus outlier after the acc reweighter (worth +0.176 → +0.083 at ×0.903).
  - Why: tech share was worth nothing up to 12 stars (worth per sd of tech share −0.005 to +0.002) but +0.011 at
    12-13.5 and +0.017 above, so the global tech share slope (−0.0017) didn't show it and neither did the reweighter's
    targets (its kinds are linear in tech share). The 14 tech 13+ maps averaged +0.051, the tech 11-13 maps −0.009.
    Sanity Krush's acc rating wasn't the problem: its top scores sit as close to the predicted acc as other maps'.
  - Without the reweighter (Dev, 22 Oct): tech 13+ +0.051 → +0.023, Sanity Krush +0.176 → +0.106 (14.40 → 13.50
    stars), tech 11-13 unchanged, tech share slope −0.0017 → −0.0028, the other slopes and gaps within 0.0003, top 1000
    16409 → 16385. Knee 11 / 10 took the tech 11-13 maps to −0.014 / −0.019; slope 0.25 / 0.2 gained little (+0.020 /
    +0.018).
  - With the reweighter (same point, pass 2 strength 1.3 after the fallback from 1.6): Sanity Krush +0.083 → +0.020
    (×0.903 → ×0.929, 12.53 stars), SONG REQUEST +0.041 → −0.014, tech 13+ +0.032 → +0.015, other maps unchanged on
    average; worth spread 0.0231 → 0.0229, maps beyond ±0.05 79 → 73, tech share slope +0.0035 → +0.0021 (guard margin
    0.0022 → 0.0047); the pass share slope's margin is still about 0 (0.0001 → 0.0000).
- `TechTopKnee` / `TechTopSlope` in the balance tuner's pp formula sweep.
- `dotnet run -c Release -- rescore`: `RefreshEverything` alone on `wwwroot/Database.db`.

### Reset maps: tried and rejected

Speedcore Paradise ExpertPlus (880 resets on 1026 notes, 6.2 per second) and keep out! ExpertPlus (2.75 per second) were
the lowest ExpertPlus maps (worth −0.250 / −0.246 without the reweighter, −0.17 / −0.16 at its ×1.130 cap). They're miss
traps, not misrated for acc: against each player's own maps of similar predicted acc, FC scores were at −0.05% / +1.1%
and the others at −11.1% / −8.5% (FC rate 35% / 50% for the top 100, 0-1% from rank 5000). At 5★+, maps with 0.15+
resets per second were −0.025 on average.

- **Acc correction from resets per second** (`AccRating.EffectiveAcc`, like the hit distance one): six knees / slopes /
  caps took Speedcore Paradise to −0.19 at best while the reset maps under 5★ went from −0.013 to +0.010 to +0.044 and the
  tech share slope from −0.0028 to up to +0.0028. Raising the acc rating pays the FC scores, which weren't short.
- **Resets counting more for pass** (Analyzer `SwingCreation`, every map rated again at all four speeds; Dev with the tech
  knee, no reweighter): a reset's frequency multiplier 2 → 2.25 / 2.5 / 2.75 / 3 / 3.5 took Speedcore Paradise −0.250 →
  −0.192 / −0.150 / −0.102 / −0.056 / +0.010, but the worth spread only moved 0.0455 → 0.0452, maps beyond ±0.05 stayed
  918-932 (928), the reset maps' rms 0.0582 → 0.0565 at best, and reset maps above +0.05 went 36 → 37-59 (My Album Is Out
  On Dangerous Records Expert −0.009 → +0.017 to +0.214, Pink Soldiers Expert +0.017 → +0.033 to +0.102). keep out!, Get
  Get Down and Boku no Pico (pass 3-8) barely moved: pass pp is small there. Extra weight for fast resets (gap under
  0.35-0.75 s) took dense fast reset maps to pass 25-38 (Speedcore Paradise 15-20★, My Album +0.14 to +0.29).
- Neither resets per second nor their speed separates the miss traps from similar maps players don't miss on (My Album:
  2.9 resets per second at 0.2-0.3 s, −0.009). Only scores do: the acc reweighter keeps them.

## Reweighter target metric, star response and noise dead zone; low note nerf, very low star curve power, SC

### Acc reweighter

Players found small gaps moved for nothing and the maps furthest off not moved enough. Both were real: the strengths
were judged by the worth spread around 0, not by each map's distance to its own target, so strength 2.0 took maps 0.83×
the way to their target at 0-5 stars and 2.14× at 11+ (152 maps past 0, 118 of them 11+ stars); and every map moved by
the same share of its gap, so gaps within the noise moved about 2%.

- **Target metric** (`TargetMetric`): each pass's strength and phase 1's held-out choice are judged by each map's
  distance to its own target (rms of worth − target), instead of the worth spread without the part of its gap a map
  keeps. That left the kind's worth in, so the choice pulled every map towards 0, past the target of maps whose kind is
  worth more or less than average (89 of the 118 11+ star maps that went past 0 had their kind's worth on the other side).
- **Star response** (`StarResponse`, `StarResponseProbe` 0.03, `StarResponseBandwidth` 1): before the fit, a random
  ±0.03 log multiplier probe measures how much each map's worth moves with its multiplier, over its acc share, at the
  base and at the real stars, smoothed over stars. Pass 1's step is divided by the base stars' response (relative to the
  median map's), and the multipliers to store are scaled by base over real (0.5× to 2×).
  - Why: at the base stars the response is about flat (1.07-1.17× the acc share from 1 to 14 stars), at the real stars
    0.47-0.50 up to 5 stars, 0.62 at 7, 0.87 at 9, 1.02-1.22 from 11 (a map's stars move with its acc rating). The fit
    moved low and mid star maps half as far as it meant to. The per-map `Responses` only count from pass 2.
- **Noise dead zone** (`NoiseDeadZone` 2, `NoisePerScore` 0.28): each map's gap to its kind's worth (log) is shrunk by
  gap² / (gap² + (2 × noise)²), noise = 0.28 / √(scores its worth rests on), instead of the step's n / (n + 40)
  (`EvidenceScores`, now only used with `NoiseDeadZone` 0). n / (n + 40) moved every map with 800 scores 95% of the way:
  1354 maps within ±0.01 to ±0.03 moved about 2% each. With 1, 443 of them still moved over 2%; with 2, 204.
  - 0.28: what `EvidenceScores` 40 implies with the start's spread (0.0445 × √40); the median map's noise measured with
    every player and with half of them was 0.010, 0.28 / √880 is 0.0094.
- **`Applied` 0.5 → 0.7:** with the target metric and 0.5, maps went 0.48-0.68× of the way to their kind's worth, those
  beyond ±0.1 closed 28% of their worth and 449 maps stayed beyond ±0.05.
- **`MaxChange` 0.15 → 0.11:** the same bounds as before with `Applied` 0.7, ×0.922-×1.085 (0.15 gave ×0.892-×1.121, and
  took Break Expert 12.09 → 14.92 stars).
- **Large gaps** (`LargeGapMaxChange` 0.16, `LargeGapFrom` 0.04, `LargeGapFull` 0.08): a map whose gap (after the dead
  zone) is beyond 0.04 may go past `MaxChange`'s bounds, up to ×0.885-×1.130 from 0.08, in proportion in between. With
  `MaxChange`'s bounds only, maps beyond ±0.1 closed 40-50% of their gap, the others about 68%. 0.22 (×0.840-×1.190)
  closed them 66% instead of 57%, but stars jumped up to +2.83 and 135 maps went past ×1.1 (111).
- `acc-reweight.json`: each map's `KindWorth` and `Target`, and the new settings.
- **Result (Dev, same data, against the previous defaults):** pass 2 at strength 1.3 kept (pass 1's held-out minimum is
  now at 0.7, inside the grid). Maps go 0.80-1.18× of the way to their target across star ranges (0.83-2.14×), 12 maps
  pushed past 0 by more than 0.01 (152), 8 of them 11+ stars (118); 204 maps within ±0.01 to ±0.03 moved over 2% (655);
  maps beyond ±0.1 closed 57% of their worth (44%); 79 maps beyond ±0.05 after (132, 926 without reweighting). Worth
  spread 0.0456 → 0.0231 (0.0226 before), held-out distance to the targets 0.0289 → 0.0183. Mean change 2.7% on 3027
  maps, ×0.885-×1.130 (39 at ×1.130, 9 at ×0.885), the largest star change +1.91 (+1.32). Pass share slope +0.0037 →
  +0.0076 (3% of its tolerance left, 2% before), acc share slope 23% left; both warn. The limiter cut 29 maps.
- **`dotnet run -c Release -- accreweight [Setting=value ...] [rescore]`:** the reweighter alone on `wwwroot/Database.db`
  with any of its settings (e.g. `NoiseDeadZone=1 StarResponse=false`), without the website or the downloads; `rescore`
  runs `RefreshEverything` after it.

### pp formula (RatingAPI submodule)

- **Very low star curve power** (`VeryLowStarCurvePower` 1.08, `VeryLowStarCurveStart` 3, `VeryLowStarCurveEnd` 5): the
  acc curve power is 1.08 up to 3 stars, then linearly to the low star power (1.0) at 5 stars. Stars don't move (read at
  96%); scores under 96% lose a little (90%: about −3% acc pp).
  - Why: the best plays under 4 stars topped out at 690-710 pp (#1 scores, best of the band) against 775-818 from 5 to 14
    stars. The per-map curve rows can't do this: they can only lower the curve, so they raise maps by cutting it at the
    predicted acc, which lifted the median score far more than the top ones (2-3 stars: median 172 → 531 pp, #1 +12%).
  - Impact (simulated on the ranked scores, with the acc reweighter): best #1 at 1, 2, 3, 4 stars 694, 711, 706, 766 →
    795, 808, 743, 783; top 10 of each map +11.6%, +8.2%, +4.7%, +1.2%; all scores' mean +3.8%, +1.7%, 0.0%, −0.3%;
    nothing from 5 stars.
- **SC (small cubes) −50% pp** (`ModifiersMap.SC` 0 → −0.5), as NF and OP.

### Per-map acc curves (RatingAPI submodule)

- **Low note nerf** (`CurveSettings.LowNoteStart` 115, `LowNoteRefNotes` 20, `LowNoteRefMultiplier` 0.8,
  `LowNoteMinMultiplier` 0.5): maps with few color notes are worth too much for how easily they're grinded to 100%. Their
  whole curve is multiplied by 1 − 0.2 × ln(115 / notes) / ln(115 / 20) under 115 notes: ×0.8 at 20 notes, ×0.72 at 10,
  ×0.64 at 5, never under ×0.5. So acc pp at every acc and stars go down; the acc rating, pass and tech pp don't.
  - Quiet Water Easy (20 notes): a 100% SF about 785 → 633 pp on Dev with the acc reweighter (×0.75 gave 589).
  - Not the old low-note nerf (removed earlier), which multiplied the acc rating by 0.6-1.0 under 200 notes.
- RatingAPI's response has `note_count` (`LackMapCalculation.NoteCount`, 0 = unknown, no nerf).

### Pages and tools

- **Leaderboards page:**
  - range filter on stars, pass, acc or tech rating (from / to, either side open);
  - speed modifier filter (SS, FS, SFS): shows, filters and sorts on that modifier's stars, ratings and worth, and leaves
    out maps without modifier ratings; links to the Leaderboard page keep the modifier;
  - Notes column (sortable).
- **`Leaderboard.NoteCount`:** color notes (no bombs, chains or arcs), stored by `RatingsRefresh.Overwrite` and
  `CurvesRefresh.Regenerate`, filled without re-rating by `CurvesRefresh.RefreshNoteCounts` (all databases:
  `RefreshNoteCountsForAllDatabases`). Shown on the Leaderboard page and in Leaderboard Statistics (Map traits).
  `CurvesRefresh.Regenerate` passes it to the curves, with the slider share.
- **Curve Explorer:** very low star power and low note nerf, each with its own switch and values; the low star power
  ramps to 1 when the acc curve power is off.
- **Old database links fall back to the default:** a `?db=` that isn't listed in `databases.json` or isn't on disk (files
  are renamed each time a database is replaced) shows the default database (or the saved one) and is taken out of the
  URL, instead of SQLite creating an empty file ("no such table", and the next startup took it for the downloaded
  database). Connections open in `ReadWrite` mode, never create. Database Comparison and Database Metrics too.
- **Top Scores cache checked before uploading** (`TopScoresCache.EnsureCurrentAsync`): built when it's missing or for
  another version of the database, which the server rejected and then rebuilt on the first visit after every deploy
  (Dev's was Database.db's from before the acc reweight).
- **`dotnet run -c Release -- upload <wwwroot/file.db>`** uploads one database (and its cache); **`-- cache
  <wwwroot/file.db> [upload]`** builds its cache when it doesn't match, and uploads it.
- New Dev and Dev Autoreweighted databases.

## Reweighter fallback and guard margins; the real stars' drift

### Acc reweighter

- **Fallback when the guard rejects** (`FallbackStrengths`): if the point to store fails the balance guard at the real
  stars, the fit runs again at the lower strengths of the last pass, highest first, and the first that passes is stored
  instead of nothing (`acc-reweight.json`: `Fallbacks`). A change to the balance now weakens the reweight instead of
  dropping it.
  - Tested on Dev with the pass share slope tolerance at 0.0037 (2.0 failed by 0.0001): 1.6, 1.3 and 1.0 failed (the pass
    share drift doesn't shrink with the strength), 0.7 was stored: worth spread 0.0333 (0.0211 at 2.0, 0.0443 without
    reweighting), mean change 1.2%.
- **Guard margins:** how far the stored point is from failing each part of the guard (`acc-reweight.json`:
  `GuardMargins`), with a warning when within `GuardMarginWarning` (25%) of a tolerance. On Dev the pass share slope has
  0.0002 of its 0.004 left, so it warns.
- **Where the drift comes from:** measured with real stars only or real star ranges only, all of it is the stars'
  (each map's reference, its players' levels and their distance to it); the star ranges move no slope.
- **Frozen stars** (`FrozenStarsRounds`, off): phase 2 and the slope correction again with each map's stars frozen at
  the last fit's real ones (the targets from the start's worth), kept when the real stars' slopes end closer.
  - Tried on Dev (2 rounds, the drift +0.0038 → −0.0021 → +0.0008): slopes within 0.0008 of the start's, least guard
    margin 79% of its tolerance (was 5%), worth spread 0.0211 → 0.0207. But by moving maps that had no gap: mean change
    3.3% → 5.1%, 614 maps at ×1.085 (170) and 283 at ×0.922 (53), low star maps worth ±0.015 before taken to the bounds
    (Teo Normal ×1.009 → ×1.085, Introduction Hard ×0.996 → ×0.923), 2cf6391 ×1.056 → ×1.085, Godspeed ExpertPlus worth
    +0.013 → +0.038. So it's off.
- **Drift compensation** (`DriftCompensationRounds`, off): phase 2 and the slope correction again at the base stars,
  aimed at the start's slopes minus the real stars' drift (+0.0038 pass share, +0.0023 tech, −0.0020 predicted acc on
  Dev), kept only when the real stars' slopes end closer to the start's.
  - Tried on Dev: the correction's terms grew ±0.0015 → +0.04 to +0.07, the worth spread at the base stars 0.0129 → 0.0495
    (0.0443 without reweighting) and the real stars' slopes overshot about 3× (pass share +0.0038 → −0.0079, tech
    +0.0023 → −0.0098 from the start's): the terms move maps' stars, so the drift grows with them. Not kept, so it's off.

## Worth without lower bound, reweighter slope correction and worth limiter, TechWeight 0.1612

### Worth (`BalanceTuner.WorthMeasures.PlayerAdjusted`)

- **No lower bound** (`PlayerAdjustedBelow` 2 → ∞): a player's scores on maps far under their level count too. Above the
  level stays bounded (`InRangeMargin`).
  - Why: a map more than 2 stars under a player's level counted none of their scores, so high paying scores on maps easy
    for the player went unseen (2cf6391, 9.8 stars: 497 of its 875 scores left out, most of the good ones, −25%).
  - Impact (Dev, Python approximation): 2.4× the scores, 3945 maps with a worth instead of 3506, worth spread 0.061 →
    0.047, 2cf6391 −17% → +4%, 3-5 star maps measured only by low level players −20 to −33% → about 0.
- **Distance term:** `log pp = skill + generosity + distance(map stars − player level)`, per `PlayerAdjustedDistanceBin`
  (0.5 stars), so a map's generosity doesn't depend on how far under its players it is. Maps 1.5-2.5 stars under a player
  paid them ~4% more than at their level, 8 under ~11% less (Dev).
- **Faster fit:** each group's and item's scores are bucketed once, and the alternating means run in parallel, with the
  same sums in the same order.

### pp formula (RatingAPI submodule)

- **`TechWeight` 0.124 → 0.1612, `PpMultiplier` 1.0597 → 1.0369** (balance tuner, with the new worth, without the acc
  reweighter): tech share slope −0.0148 → −0.0011, the most tech heavy 20% −1.0% → −0.3%, the top 1000's pp from tech
  7.0% → 9.6%. `PpMultiplier` keeps the top 1000's average.
- Each map's ratings are prepared once (stars, curve at 96%) for faster scoring.

### Acc reweighter

- **Slope correction** (`SlopeCorrection`): after phase 2, every map also gets a term for its pass share, tech share and
  predicted acc (relative to its star range, over its acc share), sized by a Newton search until those three slopes are
  back at the start's (within 0.0005).
  - Why: correcting single maps moves the slopes by itself, steadily with the strength of the first pass (pass share slope
    +0.006 → +0.011), and neither the targets nor the multipliers explained it. Correcting the pass share alone took the
    tech slope −0.0011 → +0.008, past the guard.
- **Guard `PlayerAdjustedGuardTolerance` / `GapTolerance` 0.0065 / 0.0125 → 0.004 / 0.0075:** with the new worth, the
  measure's noise is 0.0004 (pass slope) to 0.0020 (OneSaber gap), so the old tolerances held nothing back. 0.004 / 0.0075
  is about 4× the noisiest; 0.002 / 0.004 kept nothing.
- **Worth limiter** (`WorthLimit` 0.03, `WorthLimitRounds` 8, `WorthResponse` 0.6): the reweight may not make a map an
  outlier. A map's worth may not end above max(its worth without reweighting, +0.03), nor below min(it, −0.03).
  - Targets are clamped to that range before the passes, so a map already past it isn't pushed further. (On Dev it changed
    nothing: no map past ±0.03 had a target further out.)
  - Last, on the kept multipliers: a map past its limit by its own multiplier has it cut by the part of its worth change it
    overshot (in log). One whose multiplier is 1 or the other way, moved there by the maps around it (worth is relative),
    is moved against the overshoot (over `WorthResponse`, the median map's worth change per multiplier change). The other
    maps of its star range take back the mean, and it's measured again.
  - `acc-reweight.json` has each map's `WorthBefore`, `WorthAfter` and `Limited`, and `MapsLimited`.
  - Why: maps on target were buffed to the cap by the star range mean and the slope correction, and the most pass heavy
    13+ star maps went past their neighbours, their worth moving 1.3× their multiplier (the median map 0.6×): Godspeed
    ExpertPlus (pass 17) +0.010 → +0.107 at ×1.072, 13.72 → 14.86 stars. 66 maps already worth more than +0.03 were
    buffed. Cutting only a map's own multiplier left 98 maps past their limit, 53 of them moved by the maps around them
    (Calamitous Demise ExpertPlus, ×1.000: +0.054 → +0.071).
  - Impact (Dev, against the database without the reweighter): 303 maps past the limit after the slope correction, 334
    cut, 34 left past it by 0.0012 on average (at most 0.007), 8 of them by the maps around them. Godspeed ExpertPlus
    ×1.003, 13.77 stars, worth +0.029; Calamitous Demise ExpertPlus ×0.977, worth +0.033. Worth spread 0.0298 → 0.0277,
    mean change 3.1% → 3.0%.
- **Slope correction in every candidate:** the Jacobian of the three slopes on the correction's terms is measured once,
  at the start, and every candidate of every pass gets one Newton step of it before it's measured. The passes and phase 1
  choose among corrected points: corrected after phase 2 only, the correction raised the worth spread 0.0248 → 0.0298,
  which the choice didn't see. The search after phase 2 starts from the start's Jacobian.
- **Each map's own response** (`Responses`, `ResponseNoise` 0.02, `ResponseRange` 3): the direction divides by the acc
  share times how much more or less than other maps of that share the map's worth has moved with its multiplier so far,
  shrunk towards 1 when the map moved little. The limiter's opposite step uses it too (`WorthResponse` 0.6 removed). Before,
  the median map moved 0.6× its multiplier, the 90th percentile 0.98×, Godspeed ExpertPlus 1.3×. At the base stars
  (below) maps respond alike (p10 0.96, p90 1.05 of the median), so it changes little there.
- **Fit at the base stars** (`FitAtBaseStars`): during the passes and the slope correction each map keeps its stars and
  star range without reweighting, so its reference and its players' distance to it don't move with its multiplier. The
  limiter and the stored balance use the real stars. At the real stars the one-step slope correction overshot (mean change
  0.8% at strength 0.1, tech slope −0.012), nearly every candidate failed the guard and the held-out spread only reached
  0.0385 (0.0203 at the base stars).
- **`Passes` 6 → 3, `Strengths` up to 2.0:** pass 1 took the largest strength, 1.3, with the spread still falling, and
  passes 2-6 took it 0.0260 → 0.0248. Now every split chooses pass 1 at 2.0 (held out 0.0211 at 1.6, 0.0202 at 2.0;
  passes 2-3 raise it), still the edge of the range.
- **Phase 1 on 3 splits** (`HeldOutSplits`): each (pass, strength) is judged by its average held-out spread, passing the
  guard on every split. `acc-reweight.json`: `HeldOut` has every split's points (`Split`).
- **Symmetric bounds:** `Applied` × ±log(1 / (1 − `MaxChange`)), ×0.922 to ×1.085 (was ×0.922 to ×1.072, tighter for
  buffs in log). 182 maps sat at ×1.072 and 14 at ×0.922, and those at ×1.072 weren't noise: median 634 scores (879 for
  the rest), worth −0.078 → −0.035, still under. Now 160 at ×1.085, 32 at ×0.922.
- **PlayerAdjusted only:** the Megametric75 strengths and guard tolerances are removed (`GuardTolerance` /
  `GapTolerance` are now 0.004 / 0.0075); with another `BalanceTuner.WorthMeasure` the reweighter does nothing.
- **Slope correction again at the real stars** (`RealStarsSlopeCorrection`, off): after the search at the base stars, the
  kept point is measured at the real stars and the search runs again there, from a Jacobian measured at that point. At
  the base stars the three slopes are at the start's, but stored (real stars) the pass share slope is +0.0077 (start
  +0.0039, the guard allowing 0.0079) and predicted acc −0.0021 (−0.0001).
  - Tried on Dev: it took them to +0.0044 and −0.0007, but the correction moves maps by their kind, not their own gap:
    worth spread 0.0211 → 0.0247, maps beyond ±0.05 112 → 152, 236 maps past the worth limit before the limiter (9
    without it), OneSaber gap +0.0019 → +0.0044. Pass heavy low tech maps with a high predicted acc were buffed to the
    cap: 2cf6391 (pass 14.3, tech 2.9, 97.95%) ×1.056 → ×1.085, 10.51 → 10.85 stars, worth −0.006 → +0.014 (−0.044
    without reweighting), which players found too high. So it's off.
- **The balance guard on what's stored:** the point to store, after the limiter and at the real stars, must pass the
  guard, else nothing changes (`acc-reweight.json`: `Rejected`). It used to be kept anyway, and with the fit at the base
  stars that was the only check at the real stars, so the guard was never applied to what was stored.
- **`Applied` sweep (Dev):** lowering it doesn't reduce the drift at the real stars, it raises it, and gives back the
  outlier gains. Every value picked pass 1 at strength 2.0. `Applied` stays 0.5.

  | `Applied` | Worth spread | Beyond ±0.05 | Mean change | Pass share slope (start +0.0039, guard 0.0079) | Guard |
  |---|---|---|---|---|---|
  | 0.5 | 0.0211 | 112 | 3.3% | +0.0077 | passes |
  | 0.45 | 0.0227 | 137 | 2.9% | +0.0080 | fails |
  | 0.4 | 0.0247 | 176 | 2.6% | +0.0082 | fails |
  | 0.35 | 0.0267 | 223 | 2.3% | +0.0082 | fails |

- **Result (Dev):** worth spread 0.0443 → 0.0211 (0.0129 at the base stars), mean change 3.3% on 3902 maps, multipliers
  0.922-1.085 (160 at ×1.085, 32 at ×0.922). The limiter cut 9 maps (303 before the rework); 1 left past its limit.
  Maps beyond ±0.05: 112 (251 before the rework). Godspeed ExpertPlus ×0.991, worth +0.013; 2cf6391 ×1.056, worth
  −0.006. Against the start: pass share slope +0.0039 → +0.0077 (+0.0048 before the rework; the guard allows 0.0079),
  acc −0.0011 → −0.0033, tech −0.0011 → +0.0012, predicted acc −0.0001 → −0.0021; gaps: pass share +0.0041 → +0.0083,
  tech share −0.0025 → +0.0011, predicted acc −0.0004 → −0.0037, OneSaber −0.0010 → +0.0019. Passes the guard. At the
  base stars the three corrected slopes are at the start's.

### Pipeline and pages

- **`FullPipeline` with the acc reweighter** starts from the raw acc ratings (keeping the last multipliers stored them in
  float, so each run started a float rounding away from the last: 23 maps 0.5-2.9% off between two runs on the same data)
  and re-scores only after it. About 3.5 minutes in Release.
- The reweighter measures a pass's candidate strengths at once (`CandidateParallelism`, ~150 MB each).
- **Leaderboard page:** the pp curve's y axis follows the lines in view (their values at the edges included), so a line
  doesn't leave the chart when zoomed.

## Per-modifier worth, reweighter fit, smooth per-map curves, Leaderboard page

### Worth per speed modifier (`BalanceTuner.WorthSpeeds`)

- **SS / FS / SF scores are each their own item** in the player-adjusted fit, at that modifier's stars, against nomod maps
  of those stars (`ModifiersRating.SSWorth` / `FSWorth` / `SFWorth`). `Leaderboard.Worth`, worth by player rank and the
  Megametric75 / InRange measures use nomod scores only. A score's speed is its first speed modifier, as for its pp.
  - Why: these scores (276k, 6.3%) counted in the map's own worth at its nomod stars while paid by the modifier's ratings.
  - Impact: nomod worth moved 0.26 points on average (spread 0.0342 → 0.0345; the 300 maps with the most speed play
    −0.08), so they weren't what made worth look off. With enough in-range scores: SS 174 maps (+1.2% on average), FS 433
    (+2.3%), SF 34 (−4.8%).
- **NF scores count in no worth.** There are none in the database, and they get 0 pp, which the fit already skipped.

### Acc reweighter

- **`Applied` is part of the fit:** each map's target is `Applied` (0.5) of the way from its worth to what its kind of map
  is worth (in log), the strengths are compared without the part of the gap a map keeps, and the kept point is stored as is
  (bounds `Applied` × ±15%, `AppliedStep` removed). Before, the full fit was scaled afterwards: every fraction from 0.5 to
  0.15 failed the guard and 0.10 was stored (mean change 0.43%, multipliers 0.984-1.014, worth spread 0.0615 → 0.056).
- **`PlayerAdjustedGuardTolerance` 0.0035 → 0.0065:** with partial targets nothing passed the old one (the pass slope
  settles at +0.011 from +0.005, the acc slope at −0.006 from −0.001).
- **Result:** mean change 2.3% on 3084 maps, multipliers 0.922-1.072, worth spread 0.0617 → 0.0346. Against the database
  without it (balance tuner): kinds of maps within ±0.8% instead of ±0.4%, the highest pass 5% −2.1% → −0.3%, pass share
  slope +0.006 → +0.015, predicted acc gap −0.006 → −0.014. The tuner keeps every constant on both.

### Per-map acc curves (RatingAPI submodule)

- **Smooth base for per-map curves** (`Curve.SmoothBaseValue`): the base table they scale is interpolated with a monotone
  cubic (Fritsch-Carlson) instead of linearly. With the linear table the slope jumped at every table point and fell inside
  each segment (the per-map ratio falls with acc), so per-map curves were bumpy above ~98.5% (99.3-99.55% at 97%
  predicted: 0.10, 0.07, 0.12 per 0.05%). Same values at the table points, up to 1.34% lower between them. The base curve
  stays linear.
- **Curve Explorer:** the per-map curve, slider tilt and acc curve power can be turned on and off on the page, next to the
  curve without them; the predicted acc slider moved under the chart.

### Leaderboard page

- **PP curve:** pp at every accuracy (0-100%) with the selected modifier's ratings and curve, its pass / acc / tech parts,
  the base curve's pp, the comparison leaderboard's and the scores; zoom and pan. It replaces the pp table.
- **Cover, difficulty switcher** (every leaderboard of the song, same `SongId`), **worth** of the selected speed modifier.
- **Speed modifier filters the scores:** only scores with SS / FS / SFS, all scores without one.
- **"N players out of M get pp from it above X% weight, with Y ranked plays minimum":** the weight as profiles show it
  (0.01%), default 0% (about the top 280 plays) and 75 ranked plays.
- Page links keep the selected database.

## Player-adjusted worth, high pass buff, tech weight, low stars

### Worth measured with the player held fixed (`BalanceTuner.WorthMeasure`)

- **New default worth: `PlayerAdjusted`.** `log pp = skill(player, half year) + generosity(map)`, fitted on each player's
  scores near their level (from 2★ under it to 0.5★ above; level = the 5th hardest map in their top 50), then compared
  with maps of the same stars and maps first played around the same time. How much a map pays the same players than their
  other maps at their level.
  - Why: Megametric75 weights each score by where it lands in the player's profile. On pass 14+ maps, players ranked
    3001-10000 (survivors at low acc, with few high plays) inflated it: worth ≈ 0 overall, but −20% for the top 100 and
    +31% for #2001-10000. It also overreacts to rating changes (a 0.1% acc shift on tech 7+ maps: −0.02 → +0.19).
  - A measure against same-star maps only (`InRange`, kept as a diagnostic) barely reacts: stars are what a 96% score
    pays, so a map that pays more is compared with higher-star maps (pass slope flat from `PassCalibration` 0.656 to 0.888).
  - Player-adjusted reacts in proportion: 3% more pp on the tech 8+ maps moved them +1.9%. Worth spread 0.46 → 0.059.
  - Skill per half year: with one skill per player, maps ranked in 2026 looked 2.8% more generous (their scores are set by
    players at their best). Map age: maps first played in 2022 were 3% more generous (grinded for longer).
- **`Leaderboard.Worth` is this measure** (`BalanceTuner.StoredWorth`, from `LeaderboardsRefresh.Refresh`); the previous
  one is kept as `Leaderboard.MegametricWorth`.
- **`Leaderboard.WorthRank20` … `WorthRank10000`:** pp / top pp by player rank (#1-20, #21-100, #101-1000, #1001-3000,
  #3001-10000) against maps of the same stars (`LeaderboardsRefresh.RefreshWorthByRank`).

### Acc rating (RatingAPI submodule)

- **Very high pass buff** (`AccRating.HIGH_PASS_BUFF*`): −0.55% effective acc from 14.5 pass, ramped in from 13.5, flat
  above. Pass 14+ maps were 4.1% under maps of the same stars on pp / top pp in every rank range (best scores 0.25-0.5%
  under the predicted acc, others 0.1-0.4% over). Superluminal 735 → 761, 4 → 15 of the 22 maps with a 700pp+ play.
- **Tech correction tried and rejected:** an acc correction above a tech knee overpaid tech maps at every size (the same
  as noted before in `AccRating.cs`).

### pp formula (RatingAPI submodule)

- **`TechWeight` 0.0891 → 0.124** from the player-adjusted worth: tech-heavy maps paid their players less than others of
  their stars (tech share slope −0.033, tech 8+ maps −2.7%). Tech pp is 2-5% of a score, so they gain 1-2%: slope −0.007,
  top 1000 rank correlation 0.991.
- **Low stars back up** (`LowStarCurveStart` 2 → 7, `LowStarCurveEnd` 5 → 10, `LowStarBonus` 0.0321 → 0.006 up to 9★
  instead of 4.49): top players' best scores at 3-8★ had fallen 3-6% under prod's against the 10-12★ plateau, most on acc
  players' 99% scores (ACC | Pandita #10 in prod, #45). Now 3★ 1.046, 5★ 1.060, 7★ 1.018 (prod 1.035, 1.085, 1.020),
  Pandita #7. 1-2★ maps get less bonus (+10% / +8.5% at 1 / 2★, was +17.6% / +11%) but still rise with the curve power.
- **`PpMultiplier` 1.0833 → 1.0597:** the top 1000's average at prod's (16395).

### Balance tools

- **Balance tuner keeps constants** whose target is within 0.01 of 0, or moves less than 0.01 over the range tried
  (`TargetTolerance`, `MinResponse`), and says why on the Balance Tuning page with the worth measure used. With the
  player-adjusted worth it had cut every pass rating 21% to move a +0.9% slope.
- **Acc reweighter on the player-adjusted worth:** evidence from the measure's own scores, strengths 0.1-1.3 (worth moves
  ~0.6x the pp, not 3-5x), guard tolerances 0.0035 / 0.0125 (between twice the measure's noise and Megametric75's). When
  `Applied` (0.5) of the fit fails the guard, the largest fraction under it that passes is stored (`AppliedStep` 0.05):
  a fraction of the fit can drift more than the whole fit (full fit pass slope +0.006, half +0.012). On Dev Tech: 0.15
  stored, 0.6% mean change.

### Pages and tools

- **Leaderboards:** one Worth column (player-adjusted, %), coloured at ±8%. **Leaderboard Statistics:** split into views
  (Overview, Worth by rank, Profile weights, Megametric, Map traits), all columns sortable, default sort Worth.
- **Ranking:** Top PP next to Total PP. **Map Outliers:** sorted by Outlier %. **Top Acc, Weighted / Unweighted
  Scores graphs:** SS, FS and SFS unticked by default. **Database Comparison:** nothing loads until a view is picked.
- **Pass Comparison page and `PassWindowCheck` removed** (only that page used it).
- **Top Scores caches of databases not in `databases.json` are deleted at startup**, with unfinished `.tmp` saves.
- **Databases and caches excluded from the project by wildcard** (`wwwroot\**\*.db`, `wwwroot\cache\**`).

## Row streams, pass windows, prod scale, acc reweighter

### Ratings (Analyzer submodule)

- **Arrow directions refitted on replays.** Single arrows were pulled all the way towards the path from the previous
  swing; players actually cut them close to the way they point and reach the next note with the arm. The pull is now
  0.15 of that on the same row and 0.3-0.85 on a row change (more for faster swings).
  - Why: on bottom row streams, every up and down arrow was bent into a ~50° diagonal, so they looked like constant wrist
    rotation and angle strain, and those maps had too much tech.
  - Against top players' cut directions (3.3M arrows on 3886 maps): mean error 15.9° → 10.2°, within 30° 85% → 96%.
    Rotation and angle strain follow the players' real wrist roll (controller roll in the replays) much better, R² 0.27 →
    0.50 and 0.52 → 0.64.
- **Pass windows 16-128 s → 4-32 s.** Long dense streams were overvalued (Ascension to Heaven Expert) and peak-driven
  speed maps undervalued (The Purple Dimension).
- **Density bonus capped** (`DENSITY_CAP` 2 → 1): sparse stretches still count less, dense ones no more than the
  reference.
- **Distance between swings counts more** (`DISTANCE_FALLOFF` 2.668 → 1.0). Maps with longer hit distances were worth
  less than others of their stars.
- **New `Ratings.HitDistance`:** mean distance between consecutive swings, used by the acc rating.

### Acc rating (RatingAPI submodule)

- **Movement and high pass corrections.** The Acc AI predicts the accuracy of the notes players cut, but misses and bad
  cuts cost more where the hands travel far or the pass is very high. The effective predicted acc is lowered:
  - by 3% per meter of mean hit distance above 0.62 m (capped at 0.8 m), on maps under 97-97.5% predicted acc;
  - by 0.214% per pass point above 14.52.
  - Fitted on the top 300 players' scores after removing each player's own level. The Purple Dimension's acc rating was
    too low for what players can get on it (−2.5% against the prediction).
- **Legacy `star_rating` removed from RatingAPI's response**, replaced by `stars` (below).
- **pp and stars moved into RatingAPI** (`RatingAPI/Pp`): `PpFormula`, `PpCalculator` (score pp, stars, curve lookup)
  and `ModifiersMap`, so the server doesn't need portaBLe. portaBLe's `ReplayUtils` only passes its database values.
- **Stars are what a 96% score is worth:** the final pp of a 96% score without modifiers, on the star scale. They used
  the base curve and left out the low star bonus; now they use the map's own curve (slider tilt included) and include
  the bonus (solved as a fixed point, since the bonus depends on stars). SS / FS / SFS stars use their own curves.
  The star and low star bonus constants were fitted before this and need refitting.

### Ratings on prod's scale

- **Pass, tech, acc and stars on prod's scale**, fitted on the quantiles of prod's ranked ratings. The stored values are
  the ones the formulas use (no display curves):
  - pass: `PASS_CALIBRATION_FACTOR` 0.5195 → 0.7721 (a linear ×1.4862); the pass pp formula (`PpFormula.PassInner`,
    `PassTopKnee`), the tech pass factor (`Ratings.TechPassBase`) and the high pass acc correction were converted so
    the same map gets the same pp;
  - tech: `BALANCED_TECH_SCALER` × (average swing tech × pass factor)^0.8015;
  - acc: `ACC_SCALE` × Curve(...)^−0.8222 (`ACC_SCALE` 15.1 → 13.5382);
  - stars: `StarScale` × (pp at 96% / `StarDivisor`)^0.9039 (`StarDivisor` 49.13 → 45.25).
  - Medians and 99th percentiles, now vs prod: stars 6.86 / 13.34 (6.97 / 13.19), pass 4.47 / 13.03 (4.44 / 13.39), acc
    8.54 / 13.13 (8.68 / 12.63), tech 3.88 / 11.88 (3.75 / 11.23).
- **Acc and tech pp take the ratings to a power** (`PpFormula.AccRatingPower` 1.2163, `TechRatingPower` 1.2477, the
  inverses of the ratings' powers; `AccWeight` 34 → 21.584, `TechWeight` 0.0938): the same pp as before.
  - Why: prod's tech and acc ratings are flatter at the top than acc and tech pp need. With pp proportional to them, a
    star range's acc-heavy maps lost pp against its pass-heavy ones (pass share slope +0.03 → +0.11, tech share slope
    +0.01 → −0.15), and no `PassScale` / `TechWeight` combination undid it.
- **Speed modifier multipliers** multiply the ratings directly, as in prod.
- **pp level on prod's scale:** `PpMultiplier` 1.050 → 1.146 (top 1000 players within 0.4% of prod on average).
- **Low star bonus** refitted on the new stars (0.0642 × (4.49 − stars)^1.36), so the same maps get the same bonus.
- **Inflation removed:** pp was 650 × ((pass + acc + tech) / 650)^1.3; it is now linear in the sum. Most scores' sum is
  under 650, so their pp rose (×1.44 under 3★, ×1.26 at 7–9★, ×1.15 at 13★+; the highest score 949 → 897) and the
  leaderboard compressed: harder maps count relatively less. Stars are kept (`StarDivisor` 45.25 → 83.69, `StarExponent`
  0.9039 → 1.1751: exactly the same above 4.49★, +0.04 on average under it) and `PpMultiplier` 1.146 → 1.0786 keeps the
  top 1000 players' totals on average (#1 24586 → 22380, #1000 14571 → 14950). The `InflateExponent` sweep is gone
  from `BalanceTuner.RunPpFormula`.
- **Balance after the inflation removal** (measured with the balance tuner's metrics on every score, the database rated
  with today's formula):
  - new `AccCurvePower` 0.9: acc pp follows curve(96%) × (curve(acc) / curve(96%))^0.9, so stars don't move and acc
    pp grows a little less above 96%. Pass-heavy maps were worth more than others of their stars, and pp at the predicted
    acc was higher on 1–3★ maps than on 3–5★ maps;
  - `PassTopKnee` 13.375 → 10.4 (the highest pass 5% of maps +0.133 → +0.018), `TechWeight` 0.0938 → 0.0891,
    `LowStarBonus` 0.0642 → 0.0321, `ONE_SABER_NERF` 0.548 → 0.49 (Analyzer, needs re-rating), `PpMultiplier` → 1.0833
    (top 1000 kept on average);
  - | | Before | After |
    |---|---|---|
    | Worth spread | 0.460 | 0.455 |
    | Pass share slope / gap | +0.036 / +0.019 | +0.000 / +0.000 |
    | Tech share slope / gap | −0.007 / −0.002 | +0.003 / −0.005 |
    | Predicted acc slope / gap | −0.007 / −0.014 | −0.009 / −0.021 |
    | OneSaber gap | −0.009 | −0.003 |
    | pp at the predicted acc (median per range), 1–5★ | 578, 548, 525, 522 | 466, 464, 473, 490 |
    | #1 / #1000 | 22379 / 14953 | 21890 / 15052 |
  - **Low-star maps lifted back part of the way:** the acc curve power is 1.0 up to 2★, then goes linearly to 0.9 at 5★
    (`LowStarCurvePower`, `LowStarCurveStart` / `LowStarCurveEnd`). The 0.9 cut top players' scores most on easy maps:
    the top 100's median pp at 1–2 … 4–5★ went 398, 404, 443, 478 → 325, 362, 412, 456; now 362, 385, 424, 460. pp at the
    predicted acc 536, 502, 493, 496; worth spread 0.4597, OneSaber gap +0.025, predicted acc gap −0.027; stars unchanged.

### pp and balance

- **One saber nerf** 0.53 → 0.548 (OneSaber gap +0.026 → −0.006 once the stars were rescaled).
- **TechWeight** 0.2193 → 0.1348 through each step above (dense low-tech maps lost pass, high-movement maps gained acc,
  tech ratings ×1.102 on prod's scale), then 0.0938 with `TechRatingPower` (same tech pp).
- **Balance vs the start of this round:**

  | | Before | After |
  |---|---|---|
  | Worth spread (before the acc reweighter) | 0.497 | 0.479 |
  | Pass share slope / gap | 0.049 / 0.052 | 0.034 / 0.023 |
  | Tech share slope / gap | 0.038 / 0.033 | 0.013 / 0.010 |
  | Predicted acc gap | +0.010 | −0.009 |
  | OneSaber gap | +0.026 | −0.006 |

### Acc reweighter

- **New `Refresh/Tools/AccReweighter.cs`, the only tool that changes ratings from scores.** It moves each map's acc
  rating so the map is worth about as much as other maps of its kind, without moving kinds of maps against each other.
  - Every candidate is re-scored in memory, since one map's change moves every player's weights.
  - Maps with few scores move less; maps without a worth (newly ranked) keep ×1.
  - How far it goes is chosen on held-out players: worth spread on the half it didn't fit on went 0.49 → 0.24. About half
    of each map's deviation is reproducible across players, the rest is score noise and is left alone.
  - The result is only kept if the balance tuner's slopes and gaps don't get worse. Multipliers average 1 within each star
    range and stay within ±15% (4.1% on average, 3585 maps).
  - **Halved** (`Applied` 0.5: half of the fitted change, in log, so ±7.5% at most): players found the full fit too
    strong and the database better without it.
  - **Worth measured against a smooth reference:** a map's Megametric75 is compared with what maps of its stars average,
    a local linear fit on stars (Gaussian kernel, `BalanceTuner.WorthBandwidth` 0.25★), not with its own range's
    average. With the step, maps at the top of a range looked overworth (+0.09 in the top fifth) and maps at the bottom
    underworth (−0.07), and crossing a boundary changed a map's reference at once: the reweighter emptied the outer tenth
    of each range by ~20%. Now within ±0.02 by position. Interpolating between the ranges' averages (tried first)
    underrated whole ranges (2–3★ −0.11, from the 5 maps of 1–2★) and moved the balance slopes. Same in
    `LeaderboardsRefresh`'s Worth.
  - **Guard fix:** the held-out search picked the lowest held-out spread overall. With a balanced start that was pass 2,
    where every point of the full run failed the balance guard, so nothing was kept. It now picks the lowest held-out
    spread among the points that pass the guard (the lowest overall only when none do), and warns when nothing is kept.
    `acc-reweight.json` also records the stored (halved) multipliers (`Applied`).
  - Examples: Ascension to Heaven Expert +1.32 → −0.10, Godspeed ExpertPlus +0.83 → +0.06.
  - Balance after it: pass share slope / gap 0.016 / 0.024, tech share slope / gap −0.020 / 0.004, predicted acc gap
    +0.002, OneSaber gap +0.012.
- **Stored in `Leaderboard.AccReweight`** and kept when ratings are recomputed (`RatingsRefresh.Overwrite` / `Refresh`).
  Report in `wwwroot/acc-reweight.json`.
- **`FullPipeline(dbContext, env, autoreweight, balancer, keepAccReweight)`** runs it (and the re-score after it) when
  `autoreweight` is true. `keepAccReweight` no longer has a default.
- **The old `ScoresRefresh.Autoreweight` / `Autoreweight3` are removed.**

### Pages and tools

- **Worth on the Leaderboards and Leaderboard pages:** `Leaderboard.Worth` (Megametric75 relative to what maps of its
  stars average, +0.27 = 27% more than average), computed by `LeaderboardsRefresh`.
- **Leaderboards page redesigned:**
  - stars, pass, acc, tech and worth side by side, with sortable column headers;
  - difficulty badges, mapper under the name, characteristic tag;
  - worth tinted when ±0.25 or more;
  - search by song or mapper name;
  - 25 maps per page, and the selected database kept in every link.
- **Balance tuner:** works on internal ratings, can classify maps by other ratings than the ones scored (used by the
  reweighter), and can measure worth on a subset of players.
- **New `pp-calculation-example.html`:** a worked example of how a score's pp and a map's stars are calculated.
- **`ParityCheck` exports** each swing's tech parts and the players' controller roll (research).

## Parity, pass refit, pp retune

### Ratings (Analyzer submodule)

- **Parity rewritten.** The predictor now finds the cheapest path through the whole map, with costs fitted on top players'
  replays. It matches players on 99.75% of swings.
- **Pass refitted on about 11M clear / fail attempts.** Stress weighs more, the stream bonus is removed, and the difficulty
  windows are longer. Crouch walls get a ×2.0 buff (was ×1.2).
- **Tech** counts only angle strain and rotation. Repositioning and resets no longer count, so reset maps stop getting top
  tech ratings.
- **New constants:** pass calibration 0.664, one-saber nerf 0.28, tech scaler 17.6.

### pp and balance

- **pp formula retuned for the new Acc AI model:** PassScale 15.2 → 12.9, TechWeight 0.694 → 0.63, PpMultiplier 1.075 → 1.042.
  - Why: pp had inflated with the new model, and pass pp was a bit too high.
- **Hard map correction of the acc rating.** Below 96.75% predicted acc, the acc rating uses a predicted acc lowered by 1.24×
  the distance below 96.75% (at most 2.17%, reached at 95%). The stored predicted acc and the curves don't change.
  - Why: top players' acc fell further behind the Acc AI's prediction on the hardest maps (−1.1% at 96%, −1.5% at 95.4%,
    after removing each player's own level), so their pp stopped rising past about 12 stars.
  - Simulated on every score: top 100 players' median pp by star band now keeps rising past 11 stars (586, 601, 604, 614
    instead of 578, 565, 571); 208 of 3886 Standard maps change; top 1000 rank correlation 0.98.

- **Low star pp bonus** (`PpFormula.LowStarBonus` 0.06): maps under 4 stars pay more, ×(1 + 0.06 × (4 − stars)^1.5):
  +45% at 1 star, +17% at 2, +6% at 3, nothing from 4. Stars don't change.
  - Why: top players farm the easiest maps to 99%+ but stars are measured at 96%, so pp fell off steeply under 4 stars.
    A first try, a soft floor on the acc rating (removed), raised the stars of those maps too and squeezed
    them into 2.5-4 stars, where they paid more than real 3-4 star maps.
  - Simulated on the Unweighted Scores Graph (top 1000 players, 100+ ranked plays): the rolling average from 1 to 4 stars
    is 243, 274, 278, 293, 301, 313, 329 (was 194, 229, 244, 270, 288, 310, 329), unchanged from 4 stars. #1 and #100
    player totals unchanged, #1000 +6pp.

- **Per-map acc curve table updated** (`RatingAPI/Controllers/Curve.cs`, `CurveSettings.Table`): new A, C, K, W, K2 and P2
  from 95.5% to 99.5% predicted acc. The 96-97.5% rows ease back to the default shape by 97.5-98.5% instead of 97%.

### Performance

- **New `ScoresPlayersRefresh`:** recalculates scores and players in a single pass, about 3× faster. `RefreshEverything`
  uses it.
- **Faster `RatingsRefresh.Overwrite`:**
  - only the stored modifiers are rated;
  - RatingAPI loads only the difficulty being rated;
  - inference batches are larger (4 → 512).
- **Quieter logs:** the database columns are checked before being added, so `ALTER TABLE` errors are no longer printed.

### Tools and cleanup

- **NJS on the Leaderboard page**, under the predicted acc (with a speed modifier: the NJS the player sees). Stored in
  `Leaderboard.Njs`: `RatingsRefresh.Overwrite` saves it, `RatingsRefresh.RefreshNjs` fills it from the maps folder without
  rating again. The column is added to every database at startup.
- **New Top Scores page:** every score in one list, best pp first, with stars, acc, acc vs the Acc AI's prediction,
  pp split, weight and map rank. Sorts by pp, weighted pp, acc / pass / tech pp, acc, acc vs AI, stars or date, and
  filters by mode, stars, player rank, player, map and speed modifier. Never queries the scores table: it reads a
  compact cache file per database (`wwwroot/cache/<db>.topscores.bin`, about 56 MB for 4.4M scores, `Services/TopScoresCache.cs`)
  that loads in about a second. The file is matched to its database by content, so the one built locally works on the
  server: `UploadDatabaseAsync` uploads it next to the database and `DownloadAllDatabasesAsync` downloads it. When it's
  missing or outdated it's built in the background while the page says so. `RefreshEverything` builds it at the end.
- **New Top Acc per Map graph** (Graphs menu): the top X accuracies of every map against stars, every score drawn as its own
  point, with mode, player rank, date and speed modifier filters and a rolling average. A second database can be picked to
  draw its rolling average (same filters) on the same graph. Reads the Top Scores cache.
- **Speed modifier filters on the Weighted and Unweighted Scores Graph pages.** Tick which scores to include: no speed
  modifier, SS, FS and/or SFS. Modded scores are placed on the X axis with their modifier's stars and ratings (an SFS
  score uses the SFS stars).
- **New research tools in `Refresh/Tools/`:**
  - `ParityCheck`: Analyzer parity vs replays.
  - `RatingFitExport`: swings, scores and walls, used to fit the formulas and the Acc AI's player skills.
- **The balance tools moved to the same folder.**
- **Repo cleanup:**
  - `Program.cs` is organized into sections.
  - New README and `.gitignore`.
  - Old files moved to `_archive/`.

## "New model + auto-rebalancer"

- **New Acc AI model in RatingAPI.** It has 53 note-type inputs. Acc offset changed from 0.0022 to 0.0019.
- **Balance tuner and Balance Tuning page.** They suggest constants so that no kind of map is worth more than others of the
  same stars.
- **The pp formula moved to `PpFormula.cs`** and gained a `PpMultiplier`.
- **New model comparison export:** prod vs the current database.
- **Fixes:**
  - Database Comparison failed on NaN ratings.
  - The Weighted Scores Graph showed unweighted pp.
  - RatingAPI's padding check used the same note for every prediction in a batch.
