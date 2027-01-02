# Balance goals

`Balance/BalanceGoals.cs`, the Balance Goals page. Worth ([worth.md](worth.md)) compares each map with maps of its own stars, at the
75th percentile of its players: it can't see a whole star range or kind of map paying less, one accuracy level, or a map nobody
needs. These checks look at what worth can't, from the stored scores:

1. **Every map is worth something to someone.** How many players have it among their 20 best plays, all of them and near their level
   (the median stars of their 20 best plays within 1.5 stars of the map's). The least used maps are listed.
2. **Pp rises with the stars a player plays.** For players with 50+ scores: the rank correlation of stars and pp over all their scores,
   each weighted as in their total pp (0.965^position), and the pp per star (unweighted), by rank. Above 0.3 pp clearly rises; under
   0 it's flat. Unweighted until 2027-01-02: the old low effort plays deep in a player's list, which barely count in pp, decided it
   (a flatter acc curve on easy maps lowered ranks 101-1000 from 0.637 to 0.593 unweighted while raising it on their best 100 plays).
   Good from 0.25, Watch from 0.15: just under Prod without the acc reweighter (`db-20270102000153-5570`: 0.26 for ranks 1-100,
   0.39 for 101-1000, 0.29 for 1001-5000, 0.45 for 5001-20,000), Watch at 0.6x Good as before. 0.3 and 0 give the same shares of its
   players as 0.5 and 0.2 unweighted (69% and 4%).
3. **The same realistic ceiling on every kind of map.** Specialists: each player's mean of their best 20 plays on a kind of 6+ star
   map, for the best 10 and the 100th, compared with as many random 6+ star maps of the same stars, half star by half star (5 draws).
   A kind with fewer maps leaves less to choose from, and the ceiling depends on the stars.
   - Dropped (2026-12-29): the ceiling by star range. The specialists of a range aren't the same players from range to range (the best
     at 6-7 stars are around rank 40, at 10-13 stars around rank 10-16), and pay at a typical top player's error rises with the stars
     on purpose. Goal 6 asks the question with the same score on every map.
4. **Pp against the player's own level, by error ratio.** Nomod plays on 7+ star maps of players ranked 1-20,000, over the player's own
   10th best, by kind of map and error ratio: the play's error (1 - acc) over the expected one (1 - the expected acc, see below), in
   groups under 0.8x, 0.8-1x, 1-1.25x, 1.25-1.6x, 1.6-2x and 2x+. Each play is divided by the median of all plays at the same ratio and
   the same half star, then a kind's 90th percentile is compared with all 6+ star maps'. Until 2026-12-29 it grouped by raw acc and
   didn't match the stars: 96% is a top score on one map and a weak one on another, and the kinds don't have the same stars, which
   made acc-heavy maps look 4-7% short (stars-matched: within 3%). It found that the tech weight change took from the best low acc
   plays on tech maps, which worth didn't see.
5. **Each map's curve** (`Balance/CurveCheck.cs`). Worth says how much a map pays against maps of its stars, not whether its curve
   pays every level the same way.
   - Level: the mean of the 10 best nomod accs of players ranked 1-1000 on the map minus its predicted acc, against the median of all
     maps, in points. Above 0, the top players beat the prediction there more than elsewhere.
   - Shape: worth fitted on each rank range's scores alone (1-100, 101-1000, 1001-5000, 5001-20000); the top two minus the lower two,
     as log ratios. Above 0, the curve is too steep at the top for those maps. Worth off the same way for every range is a level
     error (stars), opposite ways a curve error.
   - By stars, predicted acc, slider share (read back from the stored curve), note count and kind; red past 0.25 points / 2% and
     twice the standard error. The 20 maps of 4-13 stars with the largest errors are listed. Adds about 20 seconds.
   - Simulated scores (`Balance/ScoreSimulation.cs`): the hardest maps' scores are often unpeaked (on maps predicted under 96%, scores
     set in the first 3 months are 0.4-0.5 points under the player's trend, those set 24+ months later +0.07). For each of the top
     300 players: acc = their level in the calendar quarter + a slope x the predicted acc, fitted on maps predicted 96-98.5% (8+ scores
     a quarter, 2+ quarters, 6+ bins of 0.25 points, bin residuals under 0.25 points, slope 0.5-2.5). On the maps predicted under 96%
     they've played, the level check takes the better of their real score and their latest quarter's trend. Only maps they've played:
     on every map, each map's top 10 would be the best of 100+ players and overshoot the prediction by half a point. The page shows the
     real scores only value in grey.

6. **A flat ceiling from 6 stars** (`Balance/EliteCheck.cs`): the world's best score should pay the same on maps of every stars from 6 up.
   Easier maps are stepping stones until players move on to harder ones, so under 6 stars each range pays less (at least 3%).
   - Elite score: the pp of acc = 1 - 0.62 x (1 - predicted acc), the share of the predicted error the best plays in the world keep
     on maps of every stars (G4M3-0V3R 14 stars 0.61, Haru Hisagi 7.6 stars 0.63, Konpeito 8.5 stars 0.60). It comes from the
     ratings alone, so it doesn't depend on how many players a map has or how mature its scores are.
   - By star range: the median elite score of nomod Standard maps against the mean of the 6-13 star ranges. Flat from 6 stars
     (ranges of 10+ maps); under 6 stars, below it. Also the pp at the predicted
     acc and its pass + tech part.
   - The 20 highest plays with their error ratio against their own (speed modifier's) prediction. Far under 0.62 means a map
     lets players beat its prediction by far: very short maps (20-70 notes, up to 100%) and speed modifiers. 800pp is only shown
     for reference: what matters is the flat ceiling.
7. **Speed modifiers paid fairly** (`Balance/SpeedCheck.cs`): an SS, FS or SF play should pay what a normal speed play of the same
   difficulty does.
   - Worth of each map's modifier (the same players' modifier plays against their nomod plays on maps of the modifier's stars), by
     the map's nomod stars (under 4, 4-6, 6-8, 8-10, 10-13, 13+), for all players, ranks 1-1000 and 1001-20000; flagged past 3% and
     twice the standard error. FS and SF paying less under 4 stars isn't flagged: the best players lose no acc with them there, so
     paying as much as normal speed would make them free pp.
   - Use: the share of the best 20 plays with the modifier against the share of all plays.
   - Top 1000 players' 5 best modifier plays against their 5 best nomod plays on the same maps (a hint: only those who pick the
     modifier play it).
   - The Acc AI's modifier predictions: on the same maps, the acc the top 1000 players' 5 best plays lose with the modifier against
     the predicted acc difference, median in points; off past 0.25 points and twice its error. It leans negative (the same
     selection).
   - The very top plays: each modifier's share of the best 30, 100 and 1000 plays against its share of the top 100 players' plays;
     off at twice it with 5 plays or more. Where the Acc AI rates a modifier too hard on some maps, the best players find them.
   - The verdict comes from worth; the predictions and the very top plays raise it to Watch at most.

8. **Pass and tech make up for the Acc AI** (`CurveCheck.Compensations`): the Acc AI can predict fast and technical maps too easy, and
   the pass and tech ratings are meant to give back what their top players lose in acc pp.
   - Maps of 4-13 stars in the top or bottom 20% of pass rating, tech rating and peak ebpm against maps predicted within the same
     half point (as hard to acc for the Acc AI, faster or more technical). Grouped against the same stars instead, the stars, which
     include pass and tech, hid the Acc AI's error.
   - For each group: the top players' acc against the prediction (as in goal 5, against all maps), the acc pp it costs and how much
     more of the pp is pass + tech (against maps of the same stars, in % of the pp at the predicted acc), and the measured result:
     worth of ranks 1-1000 and 1001-20000. Flagged past 2% and twice the standard error.

Kinds of maps never come from the tags or the players' styles, which can't be trusted: they're the top 20% of 6+ star maps by the
median share of tech, acc or pass pp of their nomod scores, and by peak ebpm (a map can be of several). The page shows red where a
kind or star range is more than 2% (3% for star ranges) off.

**The expected acc** (`RatingMath.ExpectedAcc`): goals 4, 5 and 6 measure players against the acc the acc rating reads, the Acc
AI's predicted acc (a full combo's) less the miss cost (`AccRating.MissCostOf`, 0 under about 11 stars). Against the raw prediction
the hardest maps looked out of reach for top players (goal 5) and paid the elite score too much (goal 6), because the best plays there
have misses. The simulated scores (goal 5) lose the same cost: their trend is fitted on maps with almost no misses.

## Verdicts

The page judges each goal Good, Watch or Off (`Pages/BalanceGoals.cshtml.cs`), from its worst value:

| Goal | Good | Watch |
|---|---|---|
| 1. Maps in no top 20 of players near their level | at most 1% | up to 3% |
| 2. Median correlation, ranks 1-20,000 | 0.5 or more | 0.3 or more |
| 3. Kinds, best 10 and 100th, against the same stars | within 2% | within 4% |
| 4. Kinds by error ratio, 90th percentile, against all 6+ star maps (same stars) | within 2% | within 4% |
| 5. Groups of maps flagged (level or shape) | none | up to 2 |
| 6. Elite score by star range from 6 stars, against 6-13 | within 3% | within 6% (or Good with a range under 6 stars less than 3% below) |
| 7. Modifier worth groups flagged (all players) | none | up to 2 |
| 8. Pass / tech / ebpm groups flagged | none | 1 |

## Running

`rescore` (and so `pipeline`, `rerate`, `recurve`...) computes it at the end, and stores it in the database's `BalanceGoalsReports`
table. `goals <db>` computes it alone, for databases built before it existed. About 20 seconds.

## Results (2026-12-22)

Prod (`db-20261219230715-2516`) and Easy top v3 AR (`db-20261221030141-6067`) are within 1% of each other everywhere:

- Maps: 1 of 3,987 is in nobody's top 20 (Venomous Firefly Expert), 10 in nobody's near their level, mostly under 4 and over 13 stars.
- Progression: median correlation 0.52-0.58 for ranks 1-20,000, 55-66% of players above 0.5. The top 100 have the most flat players
  (15% under 0.2).
- Ceiling by stars: 6-13 stars within 2%, 4-5 stars 5% under, 3-4 stars 11% under (allowed under 4 stars).
- Ceiling by kind: tech-heavy -3.2% and acc-heavy -3.6% against maps of the same stars, pass-heavy +1.0%, fast +1.3%. The same in
  prod: older than the latest changes.
