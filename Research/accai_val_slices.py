"""Compares Acc AI validation predictions (predictions_val_*.csv from training) in log(1 - acc), by kind of map.

    python Research/accai_val_slices.py RatingAPI/predictions_val_win32.csv RatingAPI/predictions_val_win96.csv

Error of a map: ln(1 - predicted) - ln(1 - expected). > 0: the model expects more lost acc than the replays had (map
predicted too hard, acc overweighted); < 0: predicted too easy (underweighted). A 0.05% miss at 99.5% is 10% of the lost
acc, the same as a 0.5% miss at 95%: linear errors hide the high acc maps, this doesn't.
Paired bootstrap: the difference of each file's RMSE from the first one's on the same resampled maps.
"""

import sys

import numpy as np
import pandas as pd

files = sys.argv[1:]
frames = [pd.read_csv(f).set_index("LeaderboardId") for f in files]
common = frames[0].index
for f in frames[1:]:
    common = common.intersection(f.index)
frames = [f.loc[common] for f in frames]
base = frames[0]
for f in frames[1:]:
    assert np.allclose(f["Expected"], base["Expected"]), "not the same targets"


def log_err(f):
    return np.log(1 - f["Prediction"] / 100) - np.log(1 - f["Expected"] / 100)


errors = [log_err(f).to_numpy() for f in frames]
slices = {
    "all": np.ones(len(base), bool),
    "true acc >= 99%": base["Expected"] >= 99,
    "98-99%": (base["Expected"] >= 98) & (base["Expected"] < 99),
    "96.5-98%": (base["Expected"] >= 96.5) & (base["Expected"] < 98),
    "extreme < 96.5%": base["Expected"] < 96.5,
    "doubles >= 30%": base["DoubleShare"] >= 30,
    "doubles >= 50%": base["DoubleShare"] >= 50,
    "notes < 150": base["Notes"] < 150,
    "notes < 300": base["Notes"] < 300,
    "notes 300-800": (base["Notes"] >= 300) & (base["Notes"] < 800),
    "notes >= 1500": base["Notes"] >= 1500,
}
rng = np.random.default_rng(1)
names = [f.split("/")[-1].split("\\")[-1].replace("predictions_val_", "").replace(".csv", "") for f in files]
print(f"{len(base)} maps. log(1-acc) error: RMSE / bias (bias > 0 = predicted too hard), x100 (% of the lost acc)")
print(f"{'':22}{'maps':>6}" + "".join(f"{n:>22}" for n in names) + "".join(f"{'RMSE ' + n + ' - ' + names[0]:>30}" for n in names[1:]))
for label, mask in slices.items():
    mask = np.asarray(mask)
    n = int(mask.sum())
    if n < 5:
        continue
    cells = "".join(f"{np.sqrt(np.mean(e[mask] ** 2)) * 100:>12.2f} / {np.mean(e[mask]) * 100:+6.2f}" for e in errors)
    diffs = ""
    idx = np.flatnonzero(mask)
    for e in errors[1:]:
        boot = []
        for _ in range(2000):
            s = rng.choice(idx, len(idx))
            boot.append(np.sqrt(np.mean(e[s] ** 2)) - np.sqrt(np.mean(errors[0][s] ** 2)))
        boot = np.sort(boot) * 100
        diffs += f"{boot.mean():>+12.2f} [{boot[50]:+.2f}, {boot[1949]:+.2f}]"
    print(f"{label:22}{n:>6}{cells}{diffs}")
