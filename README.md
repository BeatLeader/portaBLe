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

`dotnet run -c Release` starts the website (http://localhost:5290). With a command, it runs that and exits without starting the website:

```
dotnet run -c Release -- <command> [database] [arguments] [Group.Name=value ...]
```

- The **database** is any `.db` file, `wwwroot/Database.db` when none is given.
- The order of the database, the arguments and the settings doesn't matter.
- **Settings** try a value without changing the code: [Settings](#settings).
- `help` lists the commands.

### From the browser

Create an empty file named `.local-pages` next to `portaBLe.csproj` and build again: the website gets a **Commands** page (last in the
menu). It runs any command without the command line: pick it, the database, its arguments and settings, and follow its output. It can
also:

- copy the database first and run on the copy, the default for `Database.db` and the databases the website lists
- add the database to `wwwroot/databases.json` when it's done
- run the commands needed [after a change](#what-to-run-after-a-change) one after the other

It runs one command at a time. Stopping one that changes a database can leave that database half updated, and closing the website stops
it too.

The page must **never be public**. Git ignores `.local-pages`, so a server that builds the repository doesn't have the page, however it
builds or starts it: never create that file there. `dotnet publish` leaves the page out too, it has no address outside of the Development
environment, and it only answers this computer, not a proxy.

### From Visual Studio

Write the command in *Debug > Debug Properties > Command line arguments*, and empty it to start the website again.

### What to run after a change

Work on a copy of a database: these commands change it.

```
cp wwwroot/Database.db wwwroot/test.db
dotnet run -c Release -- rerate wwwroot/test.db
dotnet run -c Release -- accreweight wwwroot/test.db rescore
```

| Change | Commands |
|---|---|
| Analyzer | `rerate`, then `accreweight rescore` |
| Acc AI only | `reaccai`, then `accreweight rescore` |
| Acc rating | `reacc`, then `accreweight rescore` |
| Acc curves | `recurve` |
| pp formula | `rescore` |
| How something stored is computed, with the same ratings | the [stored data](#stored-data) command for it |

To see the result on the website, add the file to `wwwroot/databases.json`.

## Tag votes

The Tags page shows every map's expected type (the tagging model's) and manual one, and lets visitors vote for the right one. A vote is
anonymous, one per map and browser (a cookie). They are saved in `App_Data/tag-votes.db`, apart from the maps' databases. On a server,
set `TagVotes__Path` to a file that deploying again doesn't delete. The page has a link to download them.

From 2 votes, the most voted tag is shown as the map's manual tag on every page, instead of BeatLeader's (not when tied).
[Training the tagging model](RatingAPI/README.md) on them is one argument.

## Commands

### Ratings

These change the database. Times are for the 4,000 ranked maps and 4.4 million scores.

| Command | What it does |
|---|---|
| `rerate [db] [quick]` | Rates every map again with the Analyzer and the Acc AI, then rescores. Clears the acc reweighter's multipliers. About 2 minutes: every map is rated without modifier and with each speed modifier. Seconds for the maps in the [rating cache](#rating-cache). |
| `reaccai [db]` | Runs the Acc AI again on every map and stores only what follows from it (predicted acc, acc ratings, curves, stars), keeping the Analyzer's pass, tech and statistics, then rescores. For a new `model_sleep_bl.onnx`. Clears the acc reweighter's multipliers. About 10 minutes. |
| `accreweight [db] [rescore]` | Runs the [acc reweighter](docs/acc-reweighter.md): scales the maps' acc ratings so they're worth about the same to players. Report in `wwwroot/acc-reweight.json`. Add `rescore`, or the scores keep their old pp. |
| `rescore [db] [quick]` | Stars, score pp, players' pp and ranks, leaderboard data, styles, statistics and the Top Scores cache, from the ratings as they are. About 2.5 minutes, which the other commands that rescore take too. `quick` (any of the commands that rescore): only stars, scores, players, worth and the balance goals, in 45 seconds, for experiments; the rest of the website's data is left stale. |
| `recurve [db]` | Builds every map's acc curve again, then rescores. Analyzes the maps again (the curve depends on their sliders). About 3 minutes. |
| `reacc [db]` | Computes the acc ratings again from the stored predicted acc, pass and tech, then rescores. Clears the reweighter's multipliers. |
| `pipeline [db]` | All of it: rates, reweights, rescores, then runs `balancetune constants`. |

```
dotnet run -c Release -- rescore wwwroot/test.db Pp.TechWeight=5.5
```

#### Rating cache

`rerate` keeps what the Analyzer and the Acc AI return for each map and modifier in `rating-cache/<key>.json.gz` (about 14 MB). The key
is a hash of the Analyzer and Parser builds, the Analyzer's settings (`Tech.`, `Pass.`, `Jumps.`, `Parity`), the Acc AI model and
`RatingCache.Version`. A change to any of them uses another file, so only the acc rating, curves, speed blend and pp formula are computed
again from the cache: a rerate with `quick` takes under a minute. Bump `RatingCache.Version` after changing RatingAPI code that runs
before them (the Acc AI's inputs, `MapLoader`, `MapRater.RateRaw`, `RatingBreakdown`). `NORATINGCACHE=1` turns it off.

For experiments: copy a database, `rerate` it with `quick` and the settings to try, add it to `wwwroot/databases.json`, and compare it
with the original on the Balance Goals page.

### Stored data

Each one updates a single part of a database, for one built before it existed or after a change to how it's computed. `rescore` already
does all but the first four, which read the map files or the manual tags.

| Command | What it updates |
|---|---|
| `mapstats [db]` | The Analyzer's map statistics (patterns, walls, resets...) and the tags made from them. Analyzes the maps, about a minute. |
| `manualtags [db]` | The map types tagged by hand on BeatLeader, shown next to the tagging model's on the Leaderboards page. From `RatingAPI/Training/labeled_maps.csv`, written by [the tagging model's training](RatingAPI/README.md). |
| `njs [db]` | The note jump speeds |
| `notecounts [db]` | The note counts, and the time between the first and last note |
| `leaderboards [db]` | Everything on the leaderboards that comes from their scores, with the two below |
| `worth [db]` | The maps' [worth](docs/worth.md) |
| `balancemetrics [db]` | The Balance view of the Leaderboards page and the empirical stars |
| `styles [db]` | The players' styles |
| `stats [db]` | The Database Metrics page |

### Balance

These don't change the database.

| Command | What it does |
|---|---|
| `balancetune [db] [constants\|formula]` | Finds the rating constants that make every kind of map worth the same (`balance-tuning.json`), checks the top 10's acc against the acc ratings' input by kind of map ([acc shortfall](docs/worth.md#acc-shortfall-check)), and tries values of the pp formula (`pp-formula.json`). Both are shown on the Balance Tuning page. Nothing is applied: copy the values you want to the code. `constants` or `formula` runs only one. |
| `worthspread [db]` | Prints how uneven the maps' worth is, by stars and by kind of map. The quickest way to see if a change made the balance better. |
| `worthnoise [db] [quantile ...]` | Prints the measurement noise of the worth, for the reweighter's `NoisePerScore`. Quantiles 0 (mean) and 0.75 by default. |
| `compare <db> <other db>` | Puts the maps and top players of two databases with the same scores side by side in `wwwroot/model-comparison.json`. |

### Pp

These don't change the database. Accuracies are from 0 to 1.

| Command | What it does |
|---|---|
| `pp [db] <leaderboard id> [acc] [modifiers]` | Prints what a score pays and its pass, acc and tech parts. 100% without modifiers by default. |
| `ppat [db] <out.csv> [acc ...] [parts]` | Writes what these accuracies pay on every leaderboard, without modifier and with SS, FS and SF. 100%, 99.5% and 99% by default. With `parts`: without modifiers, and with the acc pp on its own. |
| `speedstars [db] <out.csv>` | Writes every leaderboard's stars and predicted acc with each speed modifier. Rates the maps, about 2 minutes. |
| `slidershare [db] <out.csv>` | Writes every leaderboard's share of sliders and note count. Analyzes the maps, about a minute. |

```
dotnet run -c Release -- pp 100991 0.97 FS
dotnet run -c Release -- ppat wwwroot/test.db pp.csv 0.95 0.97 0.99
```

### Publishing

| Command | What it does |
|---|---|
| `import [nopipeline]` | Makes a new `wwwroot/Database.db` from BeatLeader's dump (`wwwroot/dump.zip`), then rates, reweights and rescores it. The previous one is renamed to `Database-<date>.db`. With `nopipeline`, it keeps the dump's ratings and only rescores. |
| `cache [db] [upload]` | Builds a database's Top Scores cache if it's out of date. `upload` also sends it to S3. |
| `upload [db]` | **Public:** uploads a database and its cache to S3 under a new name, written to `wwwroot/current_db_name.txt`. The website uses it once `databases.json` has that name. |

### Research

These don't change the database, and write to `wwwroot/`.

| Command | What it does |
|---|---|
| `fitexport [db] swings` | Every swing of the Standard maps with enough scores, next to the scores' accuracy (`rating-fit.json`, `.bin`) |
| `fitexport [db] scores` | Every score (`rating-fit-scores.json`, `.bin`) |
| `fitexport [db] modifiers` | Every map's ratings with each speed modifier (`rating-fit-modifiers.json`) |
| `fitexport [db] walls` | Every wall, and the dodges and crouches the Analyzer sees (`wall-fit.json`) |
| `paritysample [db]` | Picks maps to check the parity on (`parity-sample.txt`), for `BLReplaysPrepare parity` of `beatsaber-replays-ai-2` to read replays of |
| `paritycheck [db] [Parity=dp]` | Compares the Analyzer's parity, resets and swing directions with what top players do (`parity-check.json`, `parity-swings.json.gz`). Reads the replay data in `../beatsaber-replays-ai-2/parity2`. `Parity=dp` checks the older predictor instead of the model. |
| `songreceval [db] [players] [set] [seed] [first plays]` | Hides players' latest scores and measures how well the [song recommendations](docs/song-recommendations.md) find them. 50 players, set `default` and seed 7 by default. With *first plays*, simulates new players who only have that many. |
| `accaieval <db> <other db ...>` | Compares the Acc AI of databases with the same scores the way the models are compared in training: nomod scores without misses, each one's error ln(lost acc) - ln(predicted lost acc) less the average of the same player's scores in that calendar quarter (at least 3), averaged per map (at least 8 scores), RMS over the maps as a share of the lost acc. By kind of map (top 50 acc, doubles, length, type), with each one's noise floor and paired bootstrap intervals against the first database. Also the acc reweighter's multipliers by kind of map. `accai-eval.txt`, and `accai-eval.csv` per map. |
| `accaicheck [db] <csv> [max notes] [maps]` | Runs the Acc AI through RatingAPI on the maps of a training's `predictions_val_*.csv` and compares, to catch a windowing or input mismatch. `ACCAI_MODEL=<path.onnx>` runs another model than the embedded one (any command). |
| `songrecbench [db] [players]` | Times the song recommendations, for 10 players by default |

### Settings

Any command takes `Group.Name=value`, for that run only. The name is a property of the group's class, where it's also explained. An
unknown name is an error.

| Group | Class | Example |
|---|---|---|
| `Pp` | `RatingAPI/Pp/PpFormula.cs` | `Pp.TechWeight=5.5` |
| `Curve` | `RatingAPI/Curves/CurveSettings.cs` | `Curve.SliderTilt=0.3` |
| `Speed` | `RatingAPI/Ratings/SpeedBlend.cs` | `Speed.FewNotesStart=300` |
| `Reweight` | `Balance/Reweighting/ReweightSettings.cs` | `Reweight.Applied=0.5` |
| `Worth` | `Balance/WorthMeasure.cs` | `Worth.Quantile=0.9` |
| `Fit` | `Balance/PlayerAdjustedFit.cs` | `Fit.PeriodDays=365` |
| `Tuner` | `Balance/BalanceTuner.cs` | `Tuner.TargetTolerance=0.02` |
| `RatedWith` | `Balance/RatingConstants.cs`: the constants the database was rated with, when they aren't the code's | `RatedWith.TechWeight=5` |
| `Tech` | Analyzer `Algorithm/TechRating.cs` | `Tech.SpeedReference=6` |
| `Pass` | Analyzer `Algorithm/PassRating.cs` | `Pass.OneHandNerf=0.3` |
| `Jumps` | Analyzer `Helper/SustainedJumps.cs` | `Jumps.MinSwings=0` |
| `Parity` | Analyzer `Algorithm/ParityPredictor.cs`, or the predictor itself: `ml` (the model) or `dp` | `Parity=dp` |

A setting only counts if the command computes what it changes: `Acc` needs `reacc` or `rerate`, `Curve` needs `recurve`, `Tech`, `Jumps`
and `Parity` need `rerate`.

### Adding a command

Write a method in one of the `Commands/*.cs` files and add it to the list at the top:

```csharp
new("mycommand", new[] { Argument.Database, Argument.Value("argument") with { Required = true } }, "What it does", MyCommand),

private static async Task MyCommand(CommandArguments args)
{
    using var db = await args.OpenReadOnly();   // or OpenDatabase() to change it
    Console.WriteLine(args.At(0));              // the first argument that isn't the database or a setting
}
```

Its arguments (`Commands/Command.cs`) are what `help` and the Commands page show. Add `{ ChangesDatabase = true }` when it changes the
database: the page then offers to run on a copy.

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
| `Areas/Local/` | the Commands page, only built with a `.local-pages` file |
| `Refresh/` | rating maps, scoring scores, and everything stored that comes from them. `RatingPipeline` runs the steps in order. |
| `Balance/` | [worth, the balance tuner](docs/worth.md) and the [acc reweighter](docs/acc-reweighter.md) |
| `Research/` | comparisons with replays and exports of the data the formulas are fitted on |
| `DB/`, `Migrations/` | the database's models, and the import of BeatLeader's dump |
| `Services/` | what the pages share: databases, caches, graph data |
| `Pages/`, `wwwroot/` | the website |
| `SongRec/` | the [song recommendations](docs/song-recommendations.md) |
| `RatingAPI/` | submodule: predicted acc, acc rating, curves, pp and stars. It contains the Analyzer, which contains the map parser. |
| `docs/history/` | how the ratings got where they are |
