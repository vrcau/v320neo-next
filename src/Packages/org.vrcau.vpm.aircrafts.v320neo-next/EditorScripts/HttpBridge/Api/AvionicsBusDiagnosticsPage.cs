namespace VAU.V320NeoNext.Editor.HttpBridge.Api
{
    /// <summary>
    /// Built-in minimal diagnostics page (GET /), zero external dependencies.
    /// Provides parameter search, real-time SSE (batch/latest), multi-channel waveform preview, and write testing.
    /// </summary>
    internal static class AvionicsBusDiagnosticsPage
    {
        public const string Html = @"<!DOCTYPE html>
<html lang=""en"">
<head>
<meta charset=""utf-8"">
<title>AvionicsBus HTTP Bridge Diagnostics</title>
<style>
  :root { color-scheme: dark; --bg:#12151a; --panel:#1a1f27; --border:#2b3240; --text:#e5ebf5; --muted:#8b96a8; --accent:#4da3ff; --ok:#3ecf8e; --warn:#f5a623; --err:#ff5f56; }
  * { box-sizing: border-box; }
  body { margin:0; padding:16px; font:13px/1.45 -apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif; background:var(--bg); color:var(--text); }
  h1 { margin:0 0 12px; font-size:16px; display:flex; align-items:center; gap:10px; }
  .badge { font-size:11px; padding:2px 8px; border-radius:999px; background:var(--panel); border:1px solid var(--border); color:var(--muted); }
  .badge.ok { color:var(--ok); border-color:#265b45; }
  .badge.warn { color:var(--warn); border-color:#664917; }
  .row { display:flex; gap:12px; flex-wrap:wrap; margin-bottom:12px; align-items:center; }
  .card { background:var(--panel); border:1px solid var(--border); border-radius:8px; padding:12px; margin-bottom:12px; }
  .grid { display:grid; grid-template-columns: 360px 1fr; gap:12px; }
  @media (max-width: 960px) { .grid { grid-template-columns: 1fr; } }
  input, select, button { background:#101318; color:var(--text); border:1px solid var(--border); border-radius:5px; padding:5px 8px; font:inherit; }
  button { cursor:pointer; }
  button.primary { background:#1e4a7a; border-color:#2c6cb0; }
  button:hover { border-color:var(--accent); }
  .list { max-height:280px; overflow:auto; border:1px solid var(--border); border-radius:5px; margin-top:8px; }
  .item { display:flex; justify-content:space-between; align-items:center; padding:5px 8px; border-bottom:1px solid #222833; gap:8px; }
  .item:last-child { border-bottom:none; }
  .mono { font-family: ui-monospace,SFMono-Regular,Menlo,Consolas,monospace; font-size:12px; }
  .muted { color:var(--muted); }
  table { width:100%; border-collapse:collapse; }
  th, td { text-align:left; padding:6px 8px; border-bottom:1px solid #222833; }
  th { color:var(--muted); font-weight:600; font-size:12px; }
  canvas { width:100%; height:240px; display:block; background:#0d1014; border:1px solid var(--border); border-radius:6px; }
  .legend { display:flex; gap:12px; flex-wrap:wrap; margin-top:6px; font-size:12px; }
  .dot { display:inline-block; width:10px; height:10px; border-radius:50%; margin-right:4px; vertical-align:middle; }
</style>
</head>
<body>
  <h1>
    AvionicsBus HTTP Bridge Diagnostics
    <span id=""playBadge"" class=""badge"">Checking...</span>
    <span id=""sseBadge"" class=""badge"">SSE Disconnected</span>
    <span id=""statText"" class=""muted mono""></span>
  </h1>

  <div class=""card row"">
    <label>Bus: <select id=""busSelect""></select></label>
    <label>Mode:
      <select id=""modeSelect"">
        <option value=""batch"" selected>batch (lossless frames)</option>
        <option value=""latest"">latest (single snapshot)</option>
      </select>
    </label>
    <label>Push Hz: <input id=""rateInput"" type=""number"" value=""15"" min=""1"" max=""60"" style=""width:64px""></label>
    <button id=""connectBtn"" class=""primary"">Connect SSE</button>
    <button id=""disconnectBtn"">Disconnect</button>
    <button id=""clearPlotBtn"">Clear Plot</button>
    <button id=""refreshMetaBtn"">Refresh Status</button>
  </div>

  <div class=""grid"">
    <div class=""card"">
      <div class=""row"" style=""margin-bottom:6px"">
        <input id=""searchInput"" placeholder=""Search parameter name or key (e.g. FlyByWire / Float:12)"" style=""flex:1"">
      </div>
      <div class=""muted"" style=""font-size:12px"">Click + to watch and plot (up to 50 search results shown).</div>
      <div id=""catalogList"" class=""list""></div>
    </div>

    <div>
      <div class=""card"">
        <canvas id=""plotCanvas"" width=""900"" height=""240""></canvas>
        <div id=""plotLegend"" class=""legend""></div>
      </div>

      <div class=""card"">
        <div class=""row"" style=""justify-content:space-between"">
          <strong>Watch List (Live Read / Write)</strong>
          <span id=""writeMsg"" class=""mono muted""></span>
        </div>
        <table>
          <thead>
            <tr><th>Key</th><th>Parameter</th><th>Value</th><th>Write Test</th><th></th></tr>
          </thead>
          <tbody id=""watchBody""></tbody>
        </table>
      </div>
    </div>
  </div>

<script>
const COLORS = ['#4da3ff','#3ecf8e','#f5a623','#ff6b81','#a29bfe','#00d2d3','#feca57','#ff9ff3'];
const MAX_POINTS = 600;
let schema = [];
let schemaMap = new Map();
let watched = [];
let latestValues = new Map();
let series = new Map();
let eventSource = null;
let totalFrames = 0;
let totalDropped = 0;

const $ = id => document.getElementById(id);

async function fetchMeta() {
  try {
    const [st, bs] = await Promise.all([
      fetch('/api/v1/status').then(r => r.json()),
      fetch('/api/v1/buses').then(r => r.json())
    ]);
    const pb = $('playBadge');
    pb.textContent = (st.isPlaying ? 'PlayMode' : 'EditMode') + ' · ' + st.sampling + (st.allowWrite ? ' · Writable' : ' · Read-Only');
    pb.className = 'badge ' + (st.isPlaying ? 'ok' : 'warn');

    const sel = $('busSelect');
    const prev = sel.value;
    sel.innerHTML = '';
    (bs.buses || []).forEach(b => {
      const opt = document.createElement('option');
      opt.value = b.busId;
      opt.textContent = `${b.name} (${b.busId})${b.ready ? '' : ' [Not Ready]'}`;
      sel.appendChild(opt);
    });
    if (prev) sel.value = prev;
  } catch (e) {
    $('playBadge').textContent = 'Connection Failed';
  }
}

async function fetchSchema() {
  const data = await fetch('/api/v1/schema').then(r => r.json());
  schema = data.parameters || [];
  schemaMap.clear();
  schema.forEach(p => schemaMap.set(p.key, p));
  renderCatalog();
}

function renderCatalog() {
  const q = $('searchInput').value.trim().toLowerCase();
  const list = $('catalogList');
  list.innerHTML = '';
  let shown = 0;
  for (const p of schema) {
    if (watched.includes(p.key)) continue;
    if (q && !p.name.toLowerCase().includes(q) && !p.key.toLowerCase().includes(q)) continue;
    const div = document.createElement('div');
    div.className = 'item';
    div.innerHTML = `<div style=""overflow:hidden;text-overflow:ellipsis""><span class=""mono muted"">${p.key}</span> ${p.name}</div>`;
    const btn = document.createElement('button');
    btn.textContent = '+';
    btn.onclick = () => addWatch(p.key);
    div.appendChild(btn);
    list.appendChild(div);
    if (++shown >= 50) break;
  }
}

function addWatch(key) {
  if (watched.includes(key)) return;
  watched.push(key);
  series.set(key, []);
  renderCatalog();
  renderWatchTable();
  if (eventSource) connectSse();
}

function removeWatch(key) {
  watched = watched.filter(k => k !== key);
  series.delete(key);
  latestValues.delete(key);
  renderCatalog();
  renderWatchTable();
  drawPlot();
  if (eventSource) connectSse();
}

function renderWatchTable() {
  const tbody = $('watchBody');
  tbody.innerHTML = '';
  watched.forEach(key => {
    const p = schemaMap.get(key) || { key, name: key, type: '?' };
    const tr = document.createElement('tr');
    const val = formatValue(latestValues.get(key));
    tr.innerHTML = `
      <td class=""mono muted"">${p.key}</td>
      <td class=""mono"">${p.name}</td>
      <td class=""mono"" id=""val_${p.key}"">${val}</td>
      <td>
        <input id=""w_${p.key}"" style=""width:110px"" placeholder=""New value"">
        <label style=""font-size:11px""><input type=""checkbox"" id=""n_${p.key}"">Notify</label>
        <button data-write=""${p.key}"">Write</button>
      </td>
      <td><button data-del=""${p.key}"">×</button></td>`;
    tr.querySelector('[data-write]').onclick = () => writeParam(p);
    tr.querySelector('[data-del]').onclick = () => removeWatch(p.key);
    tbody.appendChild(tr);
  });
}

function formatValue(v) {
  if (v === undefined) return '—';
  if (v === null) return 'null';
  if (Array.isArray(v)) return '[' + v.map(x => typeof x === 'number' ? x.toFixed(3) : x).join(', ') + ']';
  if (typeof v === 'number') return Number.isInteger(v) ? String(v) : v.toFixed(4);
  return String(v);
}

async function writeParam(p) {
  const raw = document.getElementById('w_' + p.key).value.trim();
  const notify = document.getElementById('n_' + p.key).checked;
  let value = raw;
  if (p.type === 'Float' || p.type === 'Int' || p.type === 'Byte') value = Number(raw);
  else if (p.type === 'Bool') value = (raw === 'true' || raw === '1');
  else if (p.type === 'Vector3') value = raw.split(',').map(s => Number(s.trim()));

  const busId = $('busSelect').value ? Number($('busSelect').value) : null;
  const res = await fetch('/api/v1/write', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ bus: busId, key: p.key, value, notify })
  }).then(r => r.json());
  $('writeMsg').textContent = res.ok ? `Write succeeded: ${p.key}` : `Failed: ${res.error || JSON.stringify(res.results)}`;
}

function connectSse() {
  disconnectSse();
  if (watched.length === 0) {
    $('sseBadge').textContent = 'Add parameters first';
    return;
  }
  const params = new URLSearchParams();
  if ($('busSelect').value) params.set('bus', $('busSelect').value);
  params.set('mode', $('modeSelect').value);
  params.set('rate', $('rateInput').value || '15');
  params.set('keys', watched.join(','));

  totalFrames = 0;
  totalDropped = 0;
  eventSource = new EventSource('/api/v1/stream?' + params.toString());
  eventSource.onopen = () => {
    $('sseBadge').textContent = 'SSE Connected';
    $('sseBadge').className = 'badge ok';
  };
  eventSource.onerror = () => {
    $('sseBadge').textContent = 'SSE Reconnecting...';
    $('sseBadge').className = 'badge warn';
  };
  eventSource.addEventListener('batch', ev => {
    const msg = JSON.parse(ev.data);
    totalFrames += msg.count || 0;
    totalDropped += msg.dropped || 0;
    const times = msg.times || [];
    for (const [key, arr] of Object.entries(msg.values || {})) {
      if (!arr || arr.length === 0) continue;
      latestValues.set(key, arr[arr.length - 1]);
      const cell = document.getElementById('val_' + key);
      if (cell) cell.textContent = formatValue(arr[arr.length - 1]);
      const pts = series.get(key);
      if (pts) {
        for (let i = 0; i < arr.length; i++) {
          if (typeof arr[i] === 'number') pts.push({ t: times[i], v: arr[i] });
        }
        if (pts.length > MAX_POINTS) pts.splice(0, pts.length - MAX_POINTS);
      }
    }
    $('statText').textContent = `frames: ${totalFrames}, dropped: ${totalDropped}`;
    drawPlot();
  });
  eventSource.addEventListener('snapshot', ev => {
    const msg = JSON.parse(ev.data);
    totalFrames++;
    for (const [key, val] of Object.entries(msg.values || {})) {
      latestValues.set(key, val);
      const cell = document.getElementById('val_' + key);
      if (cell) cell.textContent = formatValue(val);
      const pts = series.get(key);
      if (pts && typeof val === 'number') {
        pts.push({ t: msg.time, v: val });
        if (pts.length > MAX_POINTS) pts.shift();
      }
    }
    $('statText').textContent = `frames: ${totalFrames}`;
    drawPlot();
  });
}

function disconnectSse() {
  if (eventSource) {
    eventSource.close();
    eventSource = null;
  }
  $('sseBadge').textContent = 'SSE Disconnected';
  $('sseBadge').className = 'badge';
}

function drawPlot() {
  const canvas = $('plotCanvas');
  const ctx = canvas.getContext('2d');
  const w = canvas.width, h = canvas.height;
  ctx.clearRect(0, 0, w, h);

  let minT = Infinity, maxT = -Infinity, minV = Infinity, maxV = -Infinity;
  const active = [];
  watched.forEach((key, idx) => {
    const pts = series.get(key);
    if (!pts || pts.length < 2) return;
    active.push({ key, pts, color: COLORS[idx % COLORS.length] });
    for (const p of pts) {
      if (p.t < minT) minT = p.t;
      if (p.t > maxT) maxT = p.t;
      if (p.v < minV) minV = p.v;
      if (p.v > maxV) maxV = p.v;
    }
  });

  const legend = $('plotLegend');
  legend.innerHTML = '';
  if (active.length === 0) return;

  if (maxT <= minT) maxT = minT + 1;
  if (Math.abs(maxV - minV) < 1e-6) { minV -= 1; maxV += 1; }
  const padY = (maxV - minV) * 0.08;
  minV -= padY; maxV += padY;

  ctx.strokeStyle = '#1f2633';
  ctx.lineWidth = 1;
  for (let i = 1; i < 4; i++) {
    const y = (h / 4) * i;
    ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(w, y); ctx.stroke();
  }

  active.forEach(({ key, pts, color }) => {
    ctx.strokeStyle = color;
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    pts.forEach((p, i) => {
      const x = ((p.t - minT) / (maxT - minT)) * w;
      const y = h - ((p.v - minV) / (maxV - minV)) * h;
      if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
    });
    ctx.stroke();

    const pInfo = schemaMap.get(key);
    const span = document.createElement('span');
    span.className = 'mono';
    span.innerHTML = `<span class=""dot"" style=""background:${color}""></span>${pInfo ? pInfo.name : key}`;
    legend.appendChild(span);
  });

  ctx.fillStyle = '#8b96a8';
  ctx.font = '11px monospace';
  ctx.fillText(`max: ${maxV.toFixed(3)}`, 6, 14);
  ctx.fillText(`min: ${minV.toFixed(3)}`, 6, h - 6);
  ctx.fillText(`window: ${(maxT - minT).toFixed(2)}s`, w - 105, h - 6);
}

$('searchInput').oninput = renderCatalog;
$('connectBtn').onclick = connectSse;
$('disconnectBtn').onclick = disconnectSse;
$('clearPlotBtn').onclick = () => { series.forEach(a => a.length = 0); drawPlot(); };
$('refreshMetaBtn').onclick = fetchMeta;

fetchMeta();
fetchSchema();
setInterval(fetchMeta, 2000);
</script>
</body>
</html>";
    }
}
