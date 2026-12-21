// Raport do druku: wykresy kosztów i przycisk zapisu do PDF przez okno drukowania przeglądarki.
(() => {
  const data = JSON.parse(document.getElementById("report-data")?.textContent ?? "null");
  const zl = v => new Intl.NumberFormat("pl-PL", { style: "currency", currency: "PLN", maximumFractionDigits: 0 }).format(v);
  const plan = "#3a68b0", done = "#13745a", warn = "#b26a00", bad = "#bf302b", ink = "#5d6878", line = "#dde2ea";
  const base = {
    responsive: true, maintainAspectRatio: false, animation: false, devicePixelRatio: 2,
    plugins: { legend: { position: "bottom", labels: { color: ink, boxWidth: 10, font: { size: 10 } } } },
    scales: { x: { ticks: { color: ink, font: { size: 9 } }, grid: { display: false } }, y: { beginAtZero: true, ticks: { color: ink, font: { size: 9 }, callback: zl }, grid: { color: line } } }
  };
  const empty = (id, text) => { const el = document.getElementById(id); if (el) el.parentElement.innerHTML = `<p class="explain">${text}</p>`; };
  if (data) {
    if (data.phases.some(p => p.planned + p.incurred + p.reserve > 0))
      new Chart(document.getElementById("phase-costs"), {
        type: "bar", options: { ...base, scales: { x: { ...base.scales.x, stacked: true }, y: { ...base.scales.y, stacked: true } } },
        data: { labels: data.phases.map(p => p.name), datasets: [
          { label: "Poniesione", data: data.phases.map(p => p.incurred), backgroundColor: done, maxBarThickness: 48 },
          { label: "Planowane", data: data.phases.map(p => p.planned), backgroundColor: plan, maxBarThickness: 48 },
          { label: "Rezerwa na ryzyko", data: data.phases.map(p => p.reserve), backgroundColor: warn, maxBarThickness: 48 }] }
      });
    else empty("phase-costs", "Brak kosztów i ryzyk z kosztem skutków.");
    if (document.getElementById("cost-curve")) {
      if (data.curve.length) {
        const labels = data.curve.map(c => c.day), last = data.curve.at(-1).planned;
        const sets = [
          { label: "Plan narastająco", data: data.curve.map(c => c.planned), borderColor: plan, backgroundColor: plan, stepped: true, borderWidth: 2, pointRadius: 1.5 },
          { label: "Poniesione narastająco", data: data.curve.map(c => c.incurred), borderColor: done, backgroundColor: done, stepped: true, borderWidth: 2, pointRadius: 1.5 }];
        if (data.reserve > 0) sets.push({ label: "Plan + rezerwa", data: labels.map(() => last + data.reserve), borderColor: warn, borderDash: [4, 4], borderWidth: 1.5, pointRadius: 0 });
        if (data.budget != null) sets.push({ label: "Budżet", data: labels.map(() => data.budget), borderColor: bad, borderDash: [8, 5], borderWidth: 1.5, pointRadius: 0 });
        new Chart(document.getElementById("cost-curve"), { type: "line", options: base, data: { labels, datasets: sets } });
      } else empty("cost-curve", "Kosztorys jest pusty.");
    }
  }
  document.querySelector("[data-print]")?.addEventListener("click", () => window.print());
  // Przed drukiem wykresy dopasowują się do szerokości kartki.
  window.addEventListener("beforeprint", () => { for (const id in Chart.instances) Chart.instances[id].resize(); });
})();
