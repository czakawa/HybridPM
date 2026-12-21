// Kosztorys i ryzyka: wykresy oraz formularz dodawania kosztu.
(() => {
  const zl = v => new Intl.NumberFormat("pl-PL", { style: "currency", currency: "PLN", maximumFractionDigits: 0 }).format(v);
  const read = id => JSON.parse(document.getElementById(id)?.textContent ?? "null");
  const costs = read("cost-data"), risks = read("risk-data");
  let charts = [];

  function draw() {
    charts.forEach(c => c.destroy());
    charts = [];
    const css = getComputedStyle(document.documentElement), v = n => css.getPropertyValue(n).trim();
    const ink = v("--muted"), line = v("--line"), plan = v("--waterfall"), done = v("--agile"), warn = v("--warn"), bad = v("--critical");
    const base = {
      maintainAspectRatio: false, animation: false, interaction: { mode: "index", intersect: false },
      plugins: { legend: { position: "bottom", labels: { color: ink, boxWidth: 12 } }, tooltip: { callbacks: { label: c => `${c.dataset.label}: ${zl(c.raw ?? 0)}` } } },
      scales: { x: { ticks: { color: ink }, grid: { display: false } }, y: { beginAtZero: true, ticks: { color: ink, callback: zl }, grid: { color: line } } }
    };
    const empty = (id, text) => { const el = document.getElementById(id); if (el) el.parentElement.innerHTML = `<p class="text-secondary">${text}</p>`; };

    if (costs) {
      if (costs.phases.some(p => p.planned + p.incurred + p.reserve > 0))
        charts.push(new Chart(document.getElementById("phase-costs"), {
          type: "bar", options: { ...base, scales: { x: { ...base.scales.x, stacked: true }, y: { ...base.scales.y, stacked: true } } },
          data: {
            labels: costs.phases.map(p => p.name), datasets: [
              { label: "Poniesione", data: costs.phases.map(p => p.incurred), backgroundColor: done, maxBarThickness: 56 },
              { label: "Planowane", data: costs.phases.map(p => p.planned), backgroundColor: plan, maxBarThickness: 56 },
              { label: "Rezerwa na ryzyko", data: costs.phases.map(p => p.reserve), backgroundColor: warn, maxBarThickness: 56 }]
          }
        }));
      else empty("phase-costs", "Wykres pojawi się po dodaniu kosztów albo ryzyk z kosztem skutków.");

      if (costs.curve.length) {
        const labels = costs.curve.map(c => c.day), sets = [
          { label: "Plan narastająco", data: costs.curve.map(c => c.planned), borderColor: plan, backgroundColor: plan, stepped: true, borderWidth: 2.5, pointRadius: 2 },
          { label: "Poniesione narastająco", data: costs.curve.map(c => c.incurred), borderColor: done, backgroundColor: done, stepped: true, borderWidth: 2.5, pointRadius: 2 }];
        const last = costs.curve.at(-1).planned;
        if (costs.reserve > 0) sets.push({ label: "Plan + rezerwa na ryzyko", data: labels.map(() => last + costs.reserve), borderColor: warn, borderDash: [4, 4], borderWidth: 1.5, pointRadius: 0 });
        if (costs.budget != null) sets.push({ label: "Budżet", data: labels.map(() => costs.budget), borderColor: bad, borderDash: [8, 5], borderWidth: 2, pointRadius: 0 });
        charts.push(new Chart(document.getElementById("cost-curve"), { type: "line", options: base, data: { labels, datasets: sets } }));
      } else empty("cost-curve", "Wykres pojawi się po dodaniu pierwszego kosztu.");
    }

    if (risks) {
      if (risks.risks.length)
        charts.push(new Chart(document.getElementById("risk-costs"), {
          type: "bar",
          options: { ...base, indexAxis: "y", scales: { x: { ...base.scales.y }, y: { ticks: { color: ink }, grid: { display: false } } } },
          data: {
            labels: risks.risks.map(r => r.label), datasets: [
              { label: "Rezerwa (koszt × prawdopodobieństwo)", data: risks.risks.map(r => r.exposure), backgroundColor: risks.risks.map(r => r.level === "high" ? bad : r.level === "medium" ? warn : plan), maxBarThickness: 22 },
              { label: "Pełny koszt skutków", data: risks.risks.map(r => r.impact), backgroundColor: line, maxBarThickness: 22 }]
          }
        }));
      else empty("risk-costs", "Wykres pokazuje aktywne ryzyka z wpisanym kosztem skutków.");
    }
  }

  // Formularz kosztu: pola zależne od źródła i wyszukiwarka katalogu.
  const form = document.querySelector("[data-source-form]");
  if (form) {
    const update = () => {
      const source = form.querySelector("[name=source]:checked")?.value ?? "manual";
      for (const el of form.querySelectorAll("[data-when]")) {
        const on = el.dataset.when.split(" ").includes(source);
        el.hidden = !on;
        for (const input of el.querySelectorAll("input, select")) input.disabled = !on;
      }
      form.querySelector("#name")?.toggleAttribute("required", source === "manual");
      form.querySelector("#unitPrice")?.toggleAttribute("required", source === "manual");
    };
    form.addEventListener("change", e => { if (e.target.name === "source") update(); });
    update();
    for (const search of form.querySelectorAll("[data-filter-for]")) {
      const select = document.getElementById(search.dataset.filterFor);
      search.addEventListener("input", () => {
        const words = search.value.toLowerCase().split(/\s+/).filter(Boolean);
        let first = null;
        for (const o of select.options) {
          o.hidden = !words.every(w => o.text.toLowerCase().includes(w));
          if (!o.hidden && !first) first = o;
        }
        for (const g of select.querySelectorAll("optgroup")) g.hidden = [...g.children].every(o => o.hidden);
        if (first && select.selectedOptions[0]?.hidden) select.value = first.value;
      });
    }
  }
  document.addEventListener("app:theme", draw);
  draw();
})();
