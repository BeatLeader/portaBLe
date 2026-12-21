// The Weighted and Unweighted Scores Graph pages. window.scoresGraph is set by the page.

// Data: { count, dots: { field: [...] }, dotMaps: { ids, names, at: [...], speed: [...] }, bins: { xField: { count, at, yField: [...] } } } (Services/ScoresGraphData)
let data = null;
// The "Compare with" database's data (same filters), null when none is picked
let compareData = null;
const { dbNames: DB_NAMES, mainDb: MAIN_DB, weighted: WEIGHTED } = window.scoresGraph;
const LABEL = WEIGHTED ? 'Weighted' : 'Unweighted';

function getAxisLabel(field) {
    switch (field) {
        case 'x': return 'Stars';
        case 'pp': return LABEL + ' PP';
        case 'acc': return 'Score Accuracy';
        case 'accPP': return LABEL + ' Acc PP';
        case 'passPP': return LABEL + ' Pass PP';
        case 'techPP': return LABEL + ' Tech PP';
        case 'accRating': return 'Acc Rating';
        case 'passRating': return 'Pass Rating';
        case 'techRating': return 'Tech Rating';
        default: return field;
    }
}

// The x axis: 0 to 16, or 22 when the loaded scores include a speed modifier (SS / FS / SFS), up to the highest x
// drawn (rounded up) when one is above
function xRange(speedMods, ...series) {
    let max = speedMods ? 22 : 16;
    for (const values of series) for (const v of values || []) if (v > max) max = v;
    return [0, Math.ceil(max)];
}

function readPercent() {
    const v = parseFloat(document.getElementById('rollingPercent').value);
    return isFinite(v) && v > 0 ? Math.min(v, 100) : 1;
}

// Rolling average over every filtered score: the server sends the scores sorted by the x axis in equal-count bins
// (each with its count, mean x and mean y), so a window of P% of the scores is P% of the bins, summed with running totals
function computeRollingAverage(bins, yField, percent, maxPoints = 200) {
    if (!bins || !bins.at || bins.at.length === 0) return { xs: [], ys: [] };
    const n = bins.at.length, counts = bins.count, means = bins[yField];
    const half = Math.max(0, Math.floor(percent / 100 * n / 2));
    const c = new Float64Array(n + 1), s = new Float64Array(n + 1);
    for (let i = 0; i < n; i++) {
        c[i + 1] = c[i] + counts[i];
        s[i + 1] = s[i] + counts[i] * means[i];
    }
    const xsFull = new Array(n), ysFull = new Array(n);
    for (let i = 0; i < n; i++) {
        const lo = Math.max(0, i - half), hi = Math.min(n - 1, i + half);
        const count = c[hi + 1] - c[lo];
        xsFull[i] = bins.at[i];
        ysFull[i] = count > 0 ? (s[hi + 1] - s[lo]) / count : null;
    }

    // At most maxPoints points on the line
    if (n <= maxPoints) return { xs: xsFull, ys: ysFull };
    const step = Math.ceil(n / maxPoints);
    const xs = [], ys = [];
    for (let i = 0; i < n; i += step) { xs.push(xsFull[i]); ys.push(ysFull[i]); }
    if (xs[xs.length - 1] !== xsFull[n - 1]) { xs.push(xsFull[n - 1]); ys.push(ysFull[n - 1]); }
    return { xs, ys };
}

function linearRegression(xs, ys) {
    const n = xs.length;
    let sx = 0, sy = 0, sxx = 0, sxy = 0;
    let valid = 0;
    for (let i = 0; i < n; i++) {
        const x = xs[i], y = ys[i];
        if (y == null || isNaN(y)) continue;
        sx += x; sy += y; sxx += x * x; sxy += x * y; valid++;
    }
    if (valid === 0) return { m: 0, b: 0 };
    const denom = valid * sxx - sx * sx;
    const m = denom === 0 ? 0 : (valid * sxy - sx * sy) / denom;
    const b = (sy - m * sx) / valid;
    return { m, b };
}

function computeMagicValue(xs, ys) {
    // RMSE normalized by y-range; 0 = perfectly linear
    const n = xs.length;
    let maxY = -Infinity, minY = Infinity;
    for (let i = 0; i < n; i++) {
        const y = ys[i]; if (y == null || isNaN(y)) continue; if (y > maxY) maxY = y; if (y < minY) minY = y;
    }
    if (!isFinite(maxY) || !isFinite(minY) || maxY === minY) return 0;
    const lr = linearRegression(xs, ys);
    let sumSq = 0, count = 0;
    for (let i = 0; i < n; i++) {
        const x = xs[i], y = ys[i]; if (y == null || isNaN(y)) continue;
        const pred = lr.m * x + lr.b;
        const diff = y - pred;
        sumSq += diff * diff; count++;
    }
    if (count === 0) return 0;
    return Math.sqrt(sumSq / count) / (maxY - minY);
}

// Linear interpolation of a rolling average (xs ascending) at x; null outside its range
function interpolate(ra, x) {
    const xs = ra.xs, n = xs.length;
    if (n === 0 || x < xs[0] || x > xs[n - 1]) return null;
    let lo = 0, hi = n - 1;
    while (hi - lo > 1) {
        const mid = (lo + hi) >> 1;
        if (xs[mid] <= x) lo = mid; else hi = mid;
    }
    const y0 = ra.ys[lo], y1 = ra.ys[hi];
    if (y0 == null || y1 == null) return null;
    return xs[hi] === xs[lo] ? y0 : y0 + (y1 - y0) * (x - xs[lo]) / (xs[hi] - xs[lo]);
}

// The comparison database's rolling average against the main one's, at the main one's x: in % for pp, in
// accuracy points for acc
function renderDiff(ra, cra, xField, yField, mainName, compareName, range) {
    const card = document.getElementById('diffCard');
    if (!cra) {
        card.style.display = 'none';
        return;
    }
    card.style.display = '';
    const isAcc = yField === 'acc';
    const xs = [], ys = [];
    for (let i = 0; i < ra.xs.length; i++) {
        const a = ra.ys[i], b = interpolate(cra, ra.xs[i]);
        if (a == null || b == null) continue;
        if (isAcc) { xs.push(ra.xs[i]); ys.push((b - a) * 100); }
        else if (a > 0) { xs.push(ra.xs[i]); ys.push((b / a - 1) * 100); }
    }
    const unit = isAcc ? 'acc points' : '%';
    document.getElementById('diffTitle').textContent = `${compareName} vs ${mainName}: ${getAxisLabel(yField)} (${isAcc ? 'difference in acc points' : '% difference'})`;
    Plotly.react('diffPlot', [
        { x: xs, y: ys, mode: 'lines', type: 'scatter', line: { color: '#e67e22', width: 2 }, name: 'Difference',
          hovertemplate: `%{x:.2f}  %{y:+.2f} ${unit}<extra></extra>` },
    ], {
        xaxis: { title: getAxisLabel(xField), range },
        yaxis: { title: isAcc ? 'Acc points' : '%', zeroline: true, zerolinecolor: '#888', zerolinewidth: 1.5 },
        margin: { t: 10, b: 50, l: 60, r: 10 },
        showlegend: false,
        hovermode: 'x',
    });
}

// Average and peak of the y axis per 1 star band, with the comparison's next to them (and their difference: % for
// pp, acc points for acc)
function renderStarBands(d, cmp, yField, mainName) {
    const card = document.getElementById('bandsCard');
    if (!card) return;
    const main = d && d.count && d.starBands ? d.starBands : null;
    if (!main) {
        card.style.display = 'none';
        return;
    }
    card.style.display = '';
    const other = cmp && cmp.starBands ? cmp.starBands : null;
    const isAcc = yField === 'acc';
    const fmt = v => isAcc ? (v * 100).toFixed(2) + '%' : v.toFixed(1);
    const diff = (a, b) => isAcc ? `${((b - a) * 100) >= 0 ? '+' : ''}${((b - a) * 100).toFixed(2)}` : a > 0 ? `${b / a >= 1 ? '+' : ''}${((b / a - 1) * 100).toFixed(1)}%` : '';
    document.getElementById('bandsTitle').textContent = `Per star band: ${getAxisLabel(yField)}`;

    const head = ['Stars', other ? `Scores: ${mainName}` : 'Scores', other ? `Average: ${mainName}` : 'Average', other ? `Peak: ${mainName}` : 'Peak'];
    if (other) head.push(`Scores: ${cmp.name}`, `Average: ${cmp.name}`, `Peak: ${cmp.name}`, 'Average diff', 'Peak diff');
    document.getElementById('bandsHead').innerHTML = '<tr>' + head.map((h, i) => `<th class="${i ? 'text-end' : ''}"></th>`).join('') + '</tr>';
    document.querySelectorAll('#bandsHead th').forEach((th, i) => th.textContent = head[i]);

    const rows = [];
    const bands = Math.max(main.count.length, other ? other.count.length : 0);
    for (let b = 0; b < bands; b++) {
        const c = main.count[b] || 0, oc = other ? other.count[b] || 0 : 0;
        if (!c && !oc) continue;
        const cells = [`${b}-${b + 1}`, c.toLocaleString(), c ? fmt(main[yField].avg[b]) : '', c ? fmt(main[yField].peak[b]) : ''];
        if (other) {
            cells.push(oc.toLocaleString(), oc ? fmt(other[yField].avg[b]) : '', oc ? fmt(other[yField].peak[b]) : '',
                c && oc ? diff(main[yField].avg[b], other[yField].avg[b]) : '', c && oc ? diff(main[yField].peak[b], other[yField].peak[b]) : '');
        }
        rows.push('<tr>' + cells.map((v, i) => `<td class="${i ? 'text-end' : ''}">${v}</td>`).join('') + '</tr>');
    }
    document.getElementById('bandsBody').innerHTML = rows.join('');
}

// The leaderboard page's modifier for a dot's speed (ScoresGraphData.DotMaps)
const SPEEDS = ['none', 'SS', 'FS', 'SFS'];

// What makes a trace's dots show their map on hover and open its leaderboard on click
function dotLinks(d, db, xField, yField) {
    const maps = d.dotMaps;
    if (!maps) return {};
    return {
        text: maps.at.map((m, i) => maps.names[m] + (maps.speed[i] ? ` (${SPEEDS[maps.speed[i]]})` : '')),
        customdata: maps.at.map((m, i) =>
            `/leaderboard/${encodeURIComponent(maps.ids[m])}?modifier=${SPEEDS[maps.speed[i]]}&db=${encodeURIComponent(db)}`),
        hovertemplate: `%{text}<br>${getAxisLabel(xField)}: %{x:.2f}<br>${getAxisLabel(yField)}: %{y:${yField === 'acc' ? '.2%' : '.1f'}}<extra></extra>`,
    };
}

function renderPlot(d, xField, yField, percent) {
    const cmp = compareData && compareData.count ? compareData : null;
    document.getElementById('compareMagicRow').style.display = 'none';
    renderStarBands(d, cmp, yField, d && (d.name || DB_NAMES[MAIN_DB] || MAIN_DB));
    if (!d || !d.count) {
        document.getElementById('diffCard').style.display = 'none';
        Plotly.react('myPlot', [], {
            xaxis: { title: getAxisLabel(xField), range: xRange(d && d.speedMods) },
            yaxis: { title: getAxisLabel(yField) },
            margin: { t: 10, b: 50, l: 50, r: 10 },
            annotations: [{
                text: d ? 'No scores match these filters' : 'Click "Apply Filters" to load data',
                xref: 'paper', yref: 'paper', x: 0.5, y: 0.5, showarrow: false,
                font: { size: 16, color: 'gray' }
            }]
        });
        document.getElementById('magicValue').textContent = '-';
        return;
    }

    const mainName = d.name || DB_NAMES[MAIN_DB] || MAIN_DB;
    const tracePoints = {
        x: d.dots[xField],
        y: d.dots[yField],
        mode: 'markers',
        type: 'scattergl',
        marker: { size: 4, color: 'blue', opacity: 0.2 },
        name: cmp ? `Points: ${mainName}` : 'Points',
        ...dotLinks(d, MAIN_DB, xField, yField)
    };

    const ra = computeRollingAverage(d.bins[xField], yField, percent);
    const traceAvg = {
        x: ra.xs,
        y: ra.ys,
        mode: 'lines',
        type: 'scattergl',
        line: { color: 'red', width: 2 },
        name: cmp ? `Rolling Avg: ${mainName} (${percent}% of scores)` : `Rolling Avg (${percent}% of scores)`
    };
    const traces = [tracePoints, traceAvg];
    const range = xRange(d.speedMods, d.dots[xField], ra.xs, cmp && cmp.dots[xField], cmp && cmp.bins[xField] && cmp.bins[xField].at);

    // The comparison (another database and / or tag set): its dots (a database's hidden at first, click the legend to
    // show them; a tag set's shown) and rolling average
    let cra = null;
    if (cmp) {
        const compareName = cmp.name;
        cra = computeRollingAverage(cmp.bins[xField], yField, percent);
        traces.splice(1, 0, {
            x: cmp.dots[xField],
            y: cmp.dots[yField],
            mode: 'markers',
            type: 'scattergl',
            marker: { size: 4, color: '#e67e22', opacity: 0.2 },
            name: `Points: ${compareName}`,
            visible: cmp.tagCompare ? true : 'legendonly',
            ...dotLinks(cmp, cmp.db || MAIN_DB, xField, yField)
        });
        traces.push({
            x: cra.xs,
            y: cra.ys,
            mode: 'lines',
            type: 'scattergl',
            line: { color: '#e67e22', width: 2, dash: 'dash' },
            name: `Rolling Avg: ${compareName}`
        });
        document.getElementById('compareMagicRow').style.display = '';
        document.getElementById('compareMagicLabel').textContent = `${compareName} (0 = perfectly linear):`;
        document.getElementById('compareMagicValue').textContent = computeMagicValue(cra.xs, cra.ys).toFixed(4);
        renderDiff(ra, cra, xField, yField, mainName, compareName, range);
    } else {
        renderDiff(ra, null);
    }

    const layout = {
        xaxis: { title: getAxisLabel(xField), range },
        yaxis: { title: getAxisLabel(yField) },
        hovermode: 'closest',
        margin: { t: 10, b: cmp ? 90 : 50, l: 50, r: 10 },
        legend: cmp ? { orientation: 'h', y: -0.15 } : undefined,
        // Keeps the zoom and the traces shown / hidden in the legend until the axes change
        uirevision: `${xField}|${yField}`
    };
    Plotly.react('myPlot', traces, layout);

    const magic = computeMagicValue(ra.xs, ra.ys);
    document.getElementById('magicLabel').textContent = `Rolling average for ${getAxisLabel(yField)} vs ${getAxisLabel(xField)}${cmp ? ', ' + mainName : ''} (0 = perfectly linear):`;
    document.getElementById('magicValue').textContent = magic.toFixed(4);
}

function redraw() {
    renderPlot(data, document.getElementById('xSelect').value, document.getElementById('ySelect').value, readPercent());
}

redraw();
// A click on a dot opens its leaderboard, in a new tab so the graph keeps its zoom. The averages have no customdata.
document.getElementById('myPlot').on('plotly_click', ev => {
    const link = ev.points.find(p => p.customdata)?.customdata;
    if (link) window.open(link, '_blank');
});
document.getElementById('xSelect').addEventListener('change', redraw);
document.getElementById('ySelect').addEventListener('change', redraw);
document.getElementById('rollingPercent').addEventListener('change', function() {
    // keep it in the URL, so it survives switching databases
    const windowUrl = new URL(window.location.href);
    windowUrl.searchParams.set('rollingPercent', readPercent());
    window.history.replaceState({}, '', windowUrl);
    redraw();
});

function showSpinner(show) {
    document.getElementById('spinner').style.display = show ? 'inline-block' : 'none';
}

const statusEl = document.getElementById('status');

// A tag set's toggles as the tags parameter (speed,-linear)
function tagsOf(set) {
    return [...document.querySelectorAll(`.tag-toggle[data-set="${set}"]`)].filter(b => b.dataset.state)
        .map(b => (b.dataset.state === 'out' ? '-' : '') + b.dataset.tag).join(',');
}

// A tag set's name for the legend: "Speed -Linear", "all maps" when empty
function tagsName(tags) {
    if (!tags) return 'all maps';
    return tags.split(',').map(key => {
        const out = key.startsWith('-'), button = document.querySelector(`.tag-toggle[data-tag="${out ? key.slice(1) : key}"]`);
        return (out ? '-' : '') + (button ? button.dataset.label : key);
    }).join(' ');
}

function filterValues() {
    const v = {
        minYear: parseInt(document.getElementById('minYear').value) || 0,
        minMonth: parseInt(document.getElementById('minMonth').value) || 0,
        minDay: parseInt(document.getElementById('minDay').value) || 0,
        maxPlayerRank: parseInt(document.getElementById('maxPlayerRank').value) || 0,
        minRankedPlayCount: parseInt(document.getElementById('minRankedPlayCount').value) || 0,
        playerId: (document.getElementById('playerId').value || '').trim(),
        modNone: document.getElementById('modNone').checked,
        modSS: document.getElementById('modSS').checked,
        modFS: document.getElementById('modFS').checked,
        modSFS: document.getElementById('modSFS').checked,
        tags: tagsOf('main'),
    };
    if (WEIGHTED) v.minWeightPercent = parseFloat(document.getElementById('minWeightPercent').value) || 0;
    else {
        v.maxMapRank = Math.max(0, parseInt(document.getElementById('maxMapRank').value) || 0);
        v.catStandard = document.getElementById('catStandard').checked;
        v.catOneSaber = document.getElementById('catOneSaber').checked;
    }
    return v;
}

let retryTimer = null;

// The data handler's JSON for a database (null: the page's own), with the filters
async function fetchData(filters, db) {
    const url = new URL(window.location.href);
    url.pathname = url.pathname.replace(/\/$/, '');
    const dbParam = db || url.searchParams.get('db');
    url.search = '';
    url.searchParams.set('handler', 'Data');
    for (const [k, v] of Object.entries(filters)) url.searchParams.set(k, v);
    if (dbParam) url.searchParams.set('db', dbParam);
    const resp = await fetch(url.toString(), { headers: { 'Accept': 'application/json' } });
    if (!resp.ok) return { failed: resp.status };
    return await resp.json();
}

async function fetchFiltered() {
    if (retryTimer) { clearTimeout(retryTimer); retryTimer = null; }
    const filters = filterValues();
    const compareDb = document.getElementById('compareDb').value;
    const compareTags = tagsOf('compare');

    // Update the browser URL with filter parameters so they persist when switching databases
    const pageUrl = new URL(window.location.href);
    for (const [k, v] of Object.entries(filters)) pageUrl.searchParams.set(k, v);
    pageUrl.searchParams.set('rollingPercent', readPercent());
    if (compareDb) pageUrl.searchParams.set('compareDb', compareDb); else pageUrl.searchParams.delete('compareDb');
    if (compareTags) pageUrl.searchParams.set('compareTags', compareTags); else pageUrl.searchParams.delete('compareTags');
    window.history.replaceState({}, '', pageUrl);

    showSpinner(true);
    try {
        // The comparison: the "Compare with" database and / or the compare tag set (the other one as the main's)
        const comparing = compareDb || compareTags;
        const [json, cjson] = await Promise.all([fetchData(filters, null),
            comparing ? fetchData({ ...filters, tags: compareTags || filters.tags }, compareDb || null) : null]);
        if (json.failed) {
            statusEl.textContent = `Could not load the data (${json.failed}).`;
            return;
        }
        if (json.count === undefined) {
            statusEl.textContent = json.error
                ? `The scores cache failed to build: ${json.error}`
                : 'Building the scores cache for this database (it can take a minute or two), retrying in 10 s…';
            if (!json.error) retryTimer = setTimeout(fetchFiltered, 10000);
            return;
        }
        data = json;
        const dbName = DB_NAMES[MAIN_DB] || MAIN_DB;
        data.name = compareTags ? `${compareDb ? dbName + ' ' : ''}${tagsName(filters.tags)}` : dbName;
        data.speedMods = filters.modSS || filters.modFS || filters.modSFS;
        const shown = json.dots.pp ? json.dots.pp.length : 0;
        let status = `${json.count.toLocaleString()} scores (${shown.toLocaleString()} dots shown, the average uses all of them)`
            + (json.building ? ' · the database changed, its cache is being rebuilt' : '');

        compareData = null;
        if (cjson) {
            const compareDbName = compareDb ? DB_NAMES[compareDb] || compareDb : '';
            const compareName = compareTags ? `${compareDbName ? compareDbName + ' ' : ''}${tagsName(compareTags)}` : compareDbName;
            if (cjson.failed) status += ` · ${compareName}: could not load the data (${cjson.failed})`;
            else if (cjson.count === undefined) {
                if (cjson.error) status += ` · ${compareName}: its scores cache failed to build (${cjson.error})`;
                else {
                    status += ` · ${compareName}: building its scores cache, retrying in 10 s…`;
                    retryTimer = setTimeout(fetchFiltered, 10000);
                }
            } else {
                compareData = { ...cjson, db: compareDb, name: compareName, tagCompare: !!compareTags };
                status += ` · compared with ${compareName}: ${cjson.count.toLocaleString()} scores`;
            }
        }
        statusEl.textContent = status;
        redraw();
    } catch (e) {
        statusEl.textContent = 'Could not load the data.';
        console.error(e);
    } finally {
        showSpinner(false);
    }
}

document.getElementById('applyFilters').addEventListener('click', fetchFiltered);

// Tag toggles: off -> included -> excluded -> off
function showTagState(button) {
    const state = button.dataset.state;
    button.className = 'btn btn-sm me-1 mb-1 tag-toggle ' + (state === 'in' ? 'btn-success' : state === 'out' ? 'btn-danger' : 'btn-outline-secondary');
    button.textContent = (state === 'in' ? '+ ' : state === 'out' ? '- ' : '') + button.dataset.label;
}
document.querySelectorAll('.tag-toggle').forEach(button => {
    showTagState(button);
    button.addEventListener('click', () => {
        button.dataset.state = button.dataset.state === 'in' ? 'out' : button.dataset.state === 'out' ? '' : 'in';
        showTagState(button);
    });
});
// Picking a comparison database loads it straight away when the graph is already shown
document.getElementById('compareDb').addEventListener('change', function() {
    if (data) fetchFiltered();
});

// Load straight away when the URL has filters
function shouldAutoLoad() {
    const urlParams = new URLSearchParams(window.location.search);
    const filterParams = ['minWeightPercent', 'minYear', 'minMonth', 'minDay', 'maxPlayerRank', 'maxMapRank', 'minRankedPlayCount', 'playerId', 'modNone', 'modSS', 'modFS', 'modSFS', 'catStandard', 'catOneSaber', 'tags', 'compareTags', 'compareDb'];
    return filterParams.some(param => urlParams.has(param) && urlParams.get(param) !== '' && urlParams.get(param) !== '0' && urlParams.get(param) !== 'true');
}

if (shouldAutoLoad()) {
    fetchFiltered();
}
