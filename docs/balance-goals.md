# Balance goals

`Balance/BalanceGoals.cs`, the Balance Goals page. Worth ([worth.md](worth.md)) compares each map with maps of its own stars, at the
75th percentile of its players: it can't see a whole star range or kind of map paying less, one accuracy level, or a map nobody
needs. These checks look at what worth can't, from the stored scores:

1. **Every map is worth something to someone.** How many players have it among their 20 best plays, all of them and near their level
   (the median stars of their 20 best plays within 1.5 stars of the map's). The least used maps are listed.
2. **Pp rises with the stars a player plays.** For players with 50+ scores: the rank correlation of stars and pp over all their scores
   (unweighted) and the pp per star, by rank. Above 0.5 pp clearly rises; under 0.2 it's flat.
3. **The same realistic ceiling everywhere.** Specialists: each player's mean of their best plays in a group of maps, for the best 10
   and the 100th.
   - By star range (best 10 plays in the range): a flat line from 4 stars on, compared with the mean of 6-13 stars.
   - By kind of map, 6+ stars, best 20 plays: compared with as many random 6+ star maps of the same stars, half star by half star (5
     draws). A kind with fewer maps leaves less to choose from, and the ceiling depends on the stars.
4. **Pp against the player's own level, by accuracy.** Nomod plays on 7+ star maps of players ranked 1-20,000, over the player's own
   10th best, by kind of map and accuracy, compared with all 6+ star maps at the same accuracy. It found that the tech weight change
   took from the best low acc plays on tech maps, which worth didn't see.

Kinds of maps never come from the tags or the players' styles, which can't be trusted: they're the top 20% of 6+ star maps by the
median share of tech, acc or pass pp of their nomod scores, and by peak ebpm (a map can be of several). The page shows red where a
kind or star range is more than 2% (3% for star ranges) off.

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
