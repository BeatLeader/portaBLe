# portaBLe

BeatLeader's ratings, pp and leaderboards in one local project: change a formula, rate every ranked map again, and see what it does
to maps and players.

Ratings come from the map only. Scores, replays and fail attempts are used offline, to fit constants and check them. The one exception
is the [acc reweighter](docs/acc-reweighter.md).

## Setup

```
git submodule update --init --recursive
dotnet build -c Release
```

Needs the .NET 9 SDK or newer. Databases are in `wwwroot/` and not in git:

- `Database.db`: the one being worked on
- `databases.json`: the ones the website lists. Those missing locally are downloaded from S3 when the website starts.

Rating maps needs their files in `maps/`. Missing ones are downloaded.

## Running

`dotnet run -c Release` starts the website. With arguments, it runs a command instead:

```
dotnet run -c Release -- help
dotnet run -c Release -- rerate wwwroot/test.db
dotnet run -c Release -- rescore wwwroot/test.db Pp.TechWeight=5.5
```

What to run after a change, on a copy of a database:

| Change | Commands |
|---|---|
| Analyzer, Acc AI | `rerate`, then `accreweight rescore` |
| Acc rating | `reacc`, then `accreweight rescore` |
| Acc curves | `recurve` |
| pp formula | `rescore` |
| Database format, with the same ratings | `leaderboards`, `stats`, or the command of the data that changed |

`pipeline` does all of it: rates, reweights, rescores and runs the balance tuner. Any command takes settings to try without changing the
code, like `Pp.TechWeight=5.5` above.

## How a map is rated

1. **Pass and tech**: the [Analyzer](RatingAPI/Analyzer/README.md), from the map's swings
2. **Predicted acc**: the Acc AI (`RatingAPI/AccAi`), a neural network trained on top players' replays in `beatsaber-replays-ai-2`
3. **Acc**: `RatingAPI/Ratings/AccRating.cs`, from the predicted acc and the map's own curve (`RatingAPI/Curves`)
4. **pp and stars**: `RatingAPI/Pp/PpFormula.cs`. A map's stars are what a 96% score on it is worth.
5. **Acc reweighter**: moves each map's acc rating so it's worth about as much to players as other maps of its kind

Steps 1 to 4 are the same code as on a server: portaBLe only passes its stored values to RatingAPI.

## What a balanced change looks like

- Maps are worth playing for most players, whatever their [worth](docs/worth.md) measure says about one group
- No outliers, and no worthless maps
- pp follows stars
- Every style has top plays of about the same pp

The Balance view of the Leaderboards page, the Ranking page's styles and the Balance Tuning page show these.

## Layout

| | |
|---|---|
| `Commands/` | the command line |
| `Refresh/` | rating maps, scoring scores, and everything stored that comes from them. `RatingPipeline` runs the steps in order. |
| `Balance/` | [worth, the balance tuner](docs/worth.md) and the [acc reweighter](docs/acc-reweighter.md) |
| `Research/` | comparisons with replays and exports of the data the formulas are fitted on |
| `DB/`, `Migrations/` | the database's models, and the import of BeatLeader's dump |
| `Services/` | what the pages share: databases, caches, graph data |
| `Pages/`, `wwwroot/` | the website |
| `SongRec/` | the [song recommendations](docs/song-recommendations.md) |
| `RatingAPI/` | submodule: predicted acc, acc rating, curves, pp and stars. It contains the Analyzer, which contains the map parser. |
| `docs/history/` | how the ratings got where they are |
