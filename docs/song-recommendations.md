# Song recommendations

`SongRec/` suggests maps from what similar players play, in the style of SmartSongSuggest:

1. `SeedSongSelector` picks the player's seed maps: their top plays, best first by how few players beat them there.
2. `LinkedPlayerFinder` takes the scorers closest to the player's pp on each seed (their peers). The peers' own top plays are
   the candidates.
3. `SongScorer` ranks the candidates by how strongly the peers point to them (Style) and how easy they are for the player
   (Easier), within `RecommendationPipeline.StarWindow` of the player's level.

Two parts of SmartSongSuggest are left out because they didn't help: its Overweight factor (it favors harder maps, against
Easier) and dropping the weakest quarter of the player's plays.

## Evaluation

`songreceval [db] [players] [set] [seed] [first plays]` hides each sampled player's 40 most recent scores and checks the
suggestions made from the rest against them. With `first plays`, players are treated as new: only that many of their first
plays are kept.

| Metric | Meaning |
| --- | --- |
| hit@50 | Share of the 50 suggestions played afterwards |
| gainHit@50 | Share of them played afterwards for a place in the player's top 50 |
| gainRecall | Share of the maps that entered the top 50 afterwards that were suggested |
| stars-level | Median stars of the suggestions minus the player's level |

Every variant is compared with the current options player by player. A 95% interval across 0 is noise.

Limits: the database keeps one score per player and map, so an improved score looks like a new play, and other players' later
scores aren't hidden.
