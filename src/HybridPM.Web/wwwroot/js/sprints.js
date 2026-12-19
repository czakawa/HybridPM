// Backlog: przeciąganie do sprintu i zmiana kolejności. Wykresy: spalanie i prędkość.
(() => {
  function initLists() {
    const root = document.getElementById("backlog");
    if (!root || root.dataset.edit !== "true") return;
    for (const list of root.querySelectorAll(".backlog-list"))
      Sortable.create(list, {
        group: "backlog", handle: ".grip", draggable: ".backlog-row:not(.is-done)", animation: 140,
        async onEnd(e) {
          if (e.from === e.to && e.oldIndex === e.newIndex) return;
          try {
            await App.send(`/Sprints/Arrange/${root.dataset.project}`, { phaseId: root.dataset.phase, itemId: e.item.dataset.id, sprintId: e.to.dataset.sprint || null, index: e.newDraggableIndex });
          } catch { /* komunikat już pokazany */ }
          location.reload();
        }
      });
  }

  const data = JSON.parse(document.getElementById("chart-data")?.textContent ?? "null");
  let charts = [];
  function drawCharts() {
    charts.forEach(c => c.destroy());
    charts = [];
    if (!data) return;
    const css = getComputedStyle(document.documentElement), ink = css.getPropertyValue("--muted").trim(), line = css.getPropertyValue("--line").trim(), agile = css.getPropertyValue("--agile").trim();
    const options = {
      maintainAspectRatio: false, animation: false, interaction: { mode: "index", intersect: false },
      plugins: { legend: { position: "bottom", labels: { color: ink, boxWidth: 12 } } },
      scales: { x: { ticks: { color: ink }, grid: { display: false } }, y: { beginAtZero: true, ticks: { color: ink, precision: 0 }, grid: { color: line }, title: { display: true, text: "punkty", color: ink } } }
    };
    const empty = (id, text) => { document.getElementById(id).parentElement.innerHTML = `<p class="text-secondary">${text}</p>`; };
    if (data.burndown) {
      const p = data.burndown.points;
      charts.push(new Chart(document.getElementById("burndown"), {
        type: "line", options, data: {
          labels: p.map(x => x.label), datasets: [
            { label: `${data.burndown.title}: pozostało`, data: p.map(x => x.remaining), borderColor: agile, backgroundColor: agile, borderWidth: 2.5, pointRadius: 2.5, stepped: false },
            { label: "Tempo idealne", data: p.map(x => x.ideal), borderColor: ink, borderDash: [5, 5], borderWidth: 1.5, pointRadius: 0 }]
        }
      }));
    } else if (document.getElementById("burndown")) empty("burndown", "Wykres pojawi się po rozpoczęciu pierwszego sprintu.");
    if (data.velocity.length) charts.push(new Chart(document.getElementById("velocity"), {
      data: {
        labels: data.velocity.map(v => v.label), datasets: [
          { type: "line", label: "Średnia do prognozy", data: data.velocity.map(() => data.average), borderColor: "#cf7a1f", borderDash: [6, 4], borderWidth: 2, pointRadius: 0 },
          { type: "bar", label: "Plan", data: data.velocity.map(v => v.committedPoints), backgroundColor: "#b3bdcb", maxBarThickness: 34 },
          { type: "bar", label: "Wykonano", data: data.velocity.map(v => v.completedPoints), backgroundColor: agile, maxBarThickness: 34 }]
      }, options: { ...options, scales: { ...options.scales, x: { ...options.scales.x, offset: true } } }
    }));
    else if (document.getElementById("velocity")) empty("velocity", "Prędkość będzie znana po zamknięciu pierwszego sprintu. Do tego czasu prognoza używa wartości zakładanej.");
  }
  document.addEventListener("app:refreshed", initLists);
  document.addEventListener("app:card-changed", () => location.reload());
  document.addEventListener("app:theme", drawCharts);
  initLists();
  drawCharts();
})();
