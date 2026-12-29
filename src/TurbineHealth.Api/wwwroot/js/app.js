// Turbine Health Monitor dashboard.
// Talks to the API, draws the engine list, and shows charts for the clicked engine.

const STATUS_TEXT = {
  Normal: "Normal",
  Warning: "Warning",
  Critical: "Critical",
  InsufficientData: "Not enough data",
};

const LINE_COLOR = "#257de0";

const slider = document.getElementById("asOf");
const asOfLabel = document.getElementById("asOfLabel");
const rows = document.getElementById("engineRows");
const summary = document.getElementById("summary");
const errorBox = document.getElementById("error");

let selectedEngineId = null;
let latestRequest = 0; // used to ignore out-of-date responses while the slider moves
const charts = {};

// ---------- API ----------

async function getJson(url) {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${url} returned ${response.status}`);
  return response.json();
}

// ---------- Engine list ----------

async function loadAlerts(asOfCycle) {
  const requestId = ++latestRequest;
  const url = asOfCycle ? `/api/alerts?asOfCycle=${asOfCycle}` : "/api/alerts";
  const data = await getJson(url);
  if (requestId !== latestRequest) return; // a newer request has started; drop this one

  // First load: set up the slider range from the data. Start at the halfway point
  // so the list shows a mix of statuses rather than every engine at failure.
  if (!asOfCycle) {
    slider.max = data.maxCycle;
    slider.value = Math.round(data.maxCycle / 2);
    return loadAlerts(Number(slider.value));
  }

  asOfLabel.textContent = data.asOfCycle;
  renderSummary(data.alerts);
  renderRows(data.alerts);

  // Nothing selected yet: show the most serious engine (the list is sorted worst first).
  if (selectedEngineId === null && data.alerts.length > 0) {
    await selectEngine(data.alerts[0].engineId, data.alerts[0]);
  }
}

function renderSummary(alerts) {
  const count = (fn) => alerts.filter(fn).length;
  const items = [
    ["Critical", count((a) => a.status === "Critical")],
    ["Warning", count((a) => a.status === "Warning")],
    ["Normal", count((a) => a.status === "Normal")],
    ["InsufficientData", count((a) => a.status === "InsufficientData")],
  ];

  summary.replaceChildren();
  for (const [status, n] of items) {
    const span = document.createElement("span");
    span.className = `status ${status}`;
    span.textContent = `${STATUS_TEXT[status]}: ${n}`;
    summary.appendChild(span);
  }
  const ended = document.createElement("span");
  ended.textContent = `Data ended (failed): ${count((a) => a.dataEnded)}`;
  summary.appendChild(ended);
}

function renderRows(alerts) {
  rows.replaceChildren();
  for (const alert of alerts) {
    const tr = document.createElement("tr");
    tr.tabIndex = 0; // reachable with the keyboard
    if (alert.dataEnded) tr.classList.add("ended");
    if (alert.engineId === selectedEngineId) tr.classList.add("selected");

    tr.appendChild(cell(`Engine ${alert.engineId}`));

    const statusCell = document.createElement("td");
    const badge = document.createElement("span");
    badge.className = `status ${alert.status}`;
    badge.textContent = STATUS_TEXT[alert.status];
    statusCell.appendChild(badge);
    tr.appendChild(statusCell);

    tr.appendChild(cell(formatZ(alert.sensor4.zScore), "num"));
    tr.appendChild(cell(formatZ(alert.sensor11.zScore), "num"));

    const dataCell = document.createElement("td");
    if (alert.dataEnded) {
      const tag = document.createElement("span");
      tag.className = "tag-ended";
      tag.textContent = `Ended at cycle ${alert.lastCycleUsed}`;
      dataCell.appendChild(tag);
    } else {
      dataCell.textContent = `${alert.lastCycleUsed} cycles`;
    }
    tr.appendChild(dataCell);

    const select = () => selectEngine(alert.engineId, alert);
    tr.addEventListener("click", select);
    tr.addEventListener("keydown", (e) => { if (e.key === "Enter") select(); });

    rows.appendChild(tr);

    // Keep the chart title in sync with the selected engine's new status.
    if (alert.engineId === selectedEngineId) updateChartTitle(alert);
  }
}

function cell(text, className) {
  const td = document.createElement("td");
  td.textContent = text;
  if (className) td.className = className;
  return td;
}

function formatZ(z) {
  return z === null ? "–" : z.toFixed(2);
}

// ---------- Charts ----------

async function selectEngine(engineId, alert) {
  selectedEngineId = engineId;
  for (const tr of rows.children) tr.classList.remove("selected");
  [...rows.children].find((tr) => tr.firstChild.textContent === `Engine ${engineId}`)
    ?.classList.add("selected");

  updateChartTitle(alert);
  await loadReadings();
}

function updateChartTitle(alert) {
  document.getElementById("chartTitle").textContent =
    `Engine ${alert.engineId}: ${STATUS_TEXT[alert.status]}`;
  document.getElementById("chartSubtitle").textContent = alert.dataEnded
    ? `Data ended at cycle ${alert.lastCycleUsed} (engine failed). Showing all its data.`
    : `Showing cycles 1–${alert.lastCycleUsed}. Baseline = first 20 cycles, compared with the latest 5.`;
}

async function loadReadings() {
  if (selectedEngineId === null) return;
  const data = await getJson(
    `/api/engines/${selectedEngineId}/readings?asOfCycle=${slider.value}`);

  const cycles = data.readings.map((r) => r.cycle);
  drawChart("chartSensor4", "Sensor 4: turbine outlet temperature",
    cycles, data.readings.map((r) => r.sensor4));
  drawChart("chartSensor11", "Sensor 11: compressor outlet static pressure",
    cycles, data.readings.map((r) => r.sensor11));
}

// One chart per sensor: the two sensors have very different scales,
// so they get separate charts instead of sharing one with two y-axes.
function drawChart(canvasId, title, cycles, values) {
  const points = cycles.map((cycle, i) => ({ x: cycle, y: values[i] }));

  if (charts[canvasId]) {
    charts[canvasId].data.datasets[0].data = points;
    charts[canvasId].update("none");
    return;
  }

  charts[canvasId] = new Chart(document.getElementById(canvasId), {
    type: "line",
    data: {
      datasets: [{
        label: title,
        data: points,
        borderColor: LINE_COLOR,
        borderWidth: 2,
        pointRadius: 0,
        pointHoverRadius: 4,
        tension: 0,
      }],
    },
    options: {
      animation: false,
      maintainAspectRatio: false,
      interaction: { mode: "index", intersect: false }, // tooltip follows the pointer's cycle
      plugins: {
        legend: { display: false },
        title: { display: true, text: title, align: "start", color: "#191919" },
        tooltip: { callbacks: { title: (items) => `Cycle ${items[0].parsed.x}` } },
      },
      scales: {
        x: {
          type: "linear", // cycles are numbers, so space them evenly with round tick values
          title: { display: true, text: "Cycle", color: "#666666" },
          ticks: { color: "#666666", maxTicksLimit: 10 },
          grid: { display: false },
        },
        y: {
          ticks: { color: "#666666" },
          grid: { color: "#e7e7e7" },
        },
      },
    },
  });
}

// ---------- Start ----------

function showError(err) {
  errorBox.hidden = false;
  errorBox.textContent = `Could not load data: ${err.message}`;
}

// Update the label while dragging; fetch after a short pause so we don't flood the API.
let debounce;
slider.addEventListener("input", () => {
  asOfLabel.textContent = slider.value;
  clearTimeout(debounce);
  debounce = setTimeout(() => {
    loadAlerts(Number(slider.value)).catch(showError);
    loadReadings().catch(showError);
  }, 150);
});

loadAlerts().catch(showError);
