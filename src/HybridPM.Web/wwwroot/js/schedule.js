// Tabela zadań i wykres Gantta. Terminy liczy serwer; biblioteka tylko rysuje i zbiera zmiany.
(() => {
  const root = document.getElementById("gantt"), project = root.dataset.project;
  const iso = d => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
  const addDays = (d, n) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);
  let info = { canEdit: false }, busy = false, busyDrawing = false, firstLoad = true;
  const escape = s => String(s ?? "").replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);

  gantt.i18n.setLocale("pl");
  gantt.plugins({ tooltip: true });
  Object.assign(gantt.config, {
    date_format: "%Y-%m-%d", row_height: 32, bar_height: 18, scale_height: 46, details_on_dblclick: false, show_errors: false,
    drag_progress: false, open_tree_initially: true, fit_tasks: true, link_wrapper_width: 14, min_column_width: 34, grid_resize: true
  });

  const editable = {
    text: { type: "text", map_to: "text" }, days: { type: "number", map_to: "days", min: 1, max: 2000 }, start: { type: "date", map_to: "start_date" },
    pred: { type: "text", map_to: "pred" }, percent: { type: "number", map_to: "percent", min: 0, max: 100 }, hours: { type: "number", map_to: "hours", min: 0, max: 100000 }
  };
  function columns(canEdit) {
    const e = name => canEdit ? { editor: editable[name] } : {};
    return [
      { name: "number", label: "Nr", width: 40, align: "right", template: t => t.number ?? "" },
      { name: "wbs", label: "WBS", width: 58, template: t => t.wbs },
      { name: "text", label: "Nazwa", width: 230, tree: true, template: t => escape(t.text), ...e("text") },
      { name: "days", label: "Dni", width: 46, align: "right", template: t => t.days ?? "", ...e("days") },
      { name: "start", label: "Początek", width: 98, align: "center", template: t => t.startText + (t.constraint ? " *" : ""), ...e("start") },
      { name: "finish", label: "Koniec", width: 92, align: "center", template: t => t.finishText },
      { name: "pred", label: "Poprzednicy", width: 96, template: t => escape(t.pred), ...e("pred") },
      { name: "percent", label: "%", width: 44, align: "right", template: t => t.percent ?? "", ...e("percent") },
      { name: "hours", label: "Godz.", width: 52, align: "right", template: t => t.kind === "task" || t.kind === "summary" ? t.hours : "", ...e("hours") },
      { name: "slack", label: "Zapas", width: 52, align: "right", template: t => t.slack ?? "" }
    ];
  }

  // ---------- Wygląd ----------
  const isSprint = t => t.kind === "sprint";
  gantt.templates.grid_row_class = (s, e, t) => `row-${t.kind} ${t.mode}`;
  gantt.templates.task_class = (s, e, t) => `kind-${t.kind} ${t.mode} ${t.state ? `state-${t.state}` : ""} ${t.critical ? "is-critical" : ""}`;
  gantt.templates.task_text = (s, e, t) => t.kind === "milestone" ? "" : isSprint(t) ? escape(t.text.replace("Sprint ", "S").replace(" (prognoza)", "")) : t.kind === "block" ? "Sprinty" : "";
  gantt.templates.rightside_text = (s, e, t) => ["task", "milestone"].includes(t.kind) ? escape(t.text) : "";
  gantt.templates.link_class = l => l.critical ? "link-critical" : "";
  gantt.templates.timeline_cell_class = (t, d) => zoom !== "month" && zoom !== "week" && (d.getDay() === 0 || d.getDay() === 6) ? "weekend" : "";
  gantt.templates.tooltip_text = (s, e, t) => {
    const rows = [`<b>${escape(t.text)}</b>`, `${t.startText} – ${t.finishText}, dni: ${t.days ?? "–"}`];
    if (t.slack !== undefined && t.slack !== null) rows.push(t.critical ? "Zadanie krytyczne" : `Zapas: ${t.slack}`);
    if (t.baseFinish) rows.push(`Plan bazowy: do ${addDays(gantt.date.str_to_date("%Y-%m-%d")(t.baseFinish), -1).toLocaleDateString("pl-PL")}`);
    if (t.constraint) rows.push("* nie wcześniej niż podana data");
    if (t.kind === "block") rows.push("Czas wynika z backlogu i prędkości zespołu");
    return rows.join("<br>");
  };

  let zoom = "week";
  const month = { unit: "month", step: 1, format: "%F %Y" };
  const scales = {
    day: [34, [month, { unit: "day", step: 1, format: "%j" }]],
    week: [62, [month, { unit: "week", step: 1, format: "%d.%m" }]],
    month: [90, [{ unit: "year", step: 1, format: "%Y" }, { unit: "month", step: 1, format: "%M" }]]
  };
  function setZoom(name) {
    zoom = name;
    [gantt.config.min_column_width, gantt.config.scales] = scales[name];
    document.querySelectorAll("[data-zoom]").forEach(b => b.classList.toggle("active", b.dataset.zoom === name));
  }

  // Darmowa wersja biblioteki nie rysuje planu bazowego, więc dokładamy własne paski i linie.
  function drawOverlays() {
    const area = root.querySelector(".gantt_data_area");
    if (!area || busyDrawing) return;
    busyDrawing = true;
    area.querySelectorAll(".baseline-bar, .today-line, .deadline-line").forEach(x => x.remove());
    const parse = gantt.date.str_to_date("%Y-%m-%d"), range = gantt.getState(), layer = document.createDocumentFragment();
    const add = (cls, css, title) => { const el = document.createElement("div"); el.className = cls; el.style.cssText = css; el.title = title; layer.append(el); };
    gantt.eachTask(t => {
      if (!t.baseStart || !gantt.isTaskVisible(t.id)) return;
      const start = parse(t.baseStart), finish = parse(t.baseFinish), left = gantt.posFromDate(start);
      add("baseline-bar", `left:${left}px;width:${Math.max(6, gantt.posFromDate(finish) - left)}px;top:${gantt.getTaskTop(t.id) + gantt.config.row_height - 6}px`, "Plan bazowy");
    });
    const height = Math.max(area.offsetHeight, gantt.getVisibleTaskCount() * gantt.config.row_height);
    for (const [day, cls, title] of [[info.today, "today-line", "Dzień stanu"], [info.deadline, "deadline-line", "Termin końcowy"]]) {
      const date = day && addDays(parse(day), 1);
      if (date && date >= range.min_date && date <= range.max_date) add(cls, `left:${gantt.posFromDate(date)}px;height:${height}px`, title);
    }
    area.append(layer);
    busyDrawing = false;
  }

  // ---------- Dane ----------
  async function load() {
    const data = await (await fetch(`/Schedule/Data/${project}`, { headers: { "X-Requested-With": "fetch" } })).json();
    info = data.info;
    for (const [key, value] of Object.entries(info)) {
      const el = document.querySelector(`[data-info="${key}"]`);
      if (el && key !== "delay") el.textContent = value ?? "–";
    }
    const delay = document.querySelector('[data-info="delay"]');
    delay.textContent = info.delay ? `${info.delay > 0 ? "+" : ""}${info.delay} dni` : "";
    delay.className = info.delay > 0 ? "late" : "early";
    const warnings = document.getElementById("warnings");
    warnings.replaceChildren(...info.warnings.map(w => Object.assign(document.createElement("div"), { className: "alert alert-warning py-2", textContent: w })));

    const closed = new Set(), selected = gantt.getSelectedId(), scroll = gantt.getScrollState();
    gantt.eachTask(t => { if (t.$open === false && gantt.hasChild(t.id)) closed.add(t.id); });
    data.tasks.forEach(t => { if (closed.has(t.id)) t.open = false; });
    gantt.config.readonly = !info.canEdit;
    gantt.config.columns = columns(info.canEdit);
    gantt.clearAll();
    gantt.render();
    gantt.parse({ data: data.tasks, links: data.links });
    if (selected && gantt.isTaskExists(selected)) gantt.selectTask(selected);
    if (firstLoad) { gantt.showDate(addDays(gantt.date.str_to_date("%Y-%m-%d")(info.today), -35)); firstLoad = false; }
    else gantt.scrollTo(scroll.x, scroll.y);
    drawOverlays();
    showPath(data.path);
  }

  // Lista kroków ścieżki krytycznej pod wykresem.
  function showPath(path) {
    const box = document.getElementById("critical-path");
    if (!box || !path) return;
    const cell = (text, cls) => Object.assign(document.createElement("td"), { textContent: text ?? "", className: cls ?? "" });
    const row = (s, n) => {
      const tr = document.createElement("tr");
      const link = Object.assign(document.createElement("a"), { href: "#", textContent: `#${s.number} ${s.title}${s.milestone ? " ◆" : ""}` });
      link.dataset.card = s.id;
      const name = document.createElement("td");
      name.append(link);
      const why = cell(n === null ? `zapas ${s.slack} ${s.slack === 1 ? "dzień" : "dni"}` : s.why, "why");
      tr.append(cell(n === null ? "" : `${n}.`), name, cell(s.phase), cell(s.start, "text-nowrap"), cell(s.finish, "text-nowrap"), cell(String(s.days), "text-end"), why);
      return tr;
    };
    box.querySelector('[data-path="steps"]').replaceChildren(...path.steps.map((s, i) => row(s, i + 1)));
    box.querySelector('[data-path="summary"]').textContent = path.steps.length
      ? `${path.steps.length} ${path.steps.length === 1 ? "krok" : path.steps.length < 5 ? "kroki" : "kroków"} bez zapasu, razem ${path.days} dni roboczych do końca projektu ${path.finish}. Opóźnienie któregokolwiek z nich przesuwa koniec projektu.`
      : "Brak kroków krytycznych: wszystkie zadania są zakończone albo harmonogram jest pusty.";
    const near = box.querySelector('[data-path="near"]');
    near.replaceChildren();
    if (path.near.length) {
      const head = Object.assign(document.createElement("h3"), { className: "h6", textContent: "Prawie krytyczne (zapas 1–3 dni robocze)" });
      const table = document.createElement("table");
      table.className = "table table-sm mb-0";
      const body = document.createElement("tbody");
      body.append(...path.near.map(s => row(s, null)));
      table.append(body);
      near.append(head, table);
    }
  }
  document.querySelector("[data-help-critical]")?.addEventListener("click", e => {
    e.preventDefault();
    const help = document.querySelector("[data-critical-help]");
    help.hidden = !help.hidden;
  });

  /** Wysyła zmianę, a potem wczytuje przeliczony harmonogram, także po błędzie. */
  async function change(action, data, json = false) {
    if (busy) return;
    busy = true;
    try { await App.send(`/Schedule/${action}/${project}`, data, json); } catch { /* komunikat już pokazany */ }
    finally { busy = false; await load(); }
  }

  // ---------- Edycja ----------
  const canEditCell = (t, column) => {
    if (t.kind === "phase" || t.kind === "sprint") return false;
    if (t.kind === "block") return ["text", "pred"].includes(column);
    if (t.kind === "summary") return column === "text";
    if (t.kind === "milestone") return ["text", "start", "pred", "percent"].includes(column);
    return column !== "start" || !t.started;
  };
  const editors = gantt.ext.inlineEditors;
  editors.attachEvent("onBeforeEditStart", s => canEditCell(gantt.getTask(s.id), s.columnName));
  editors.attachEvent("onBeforeSave", s => {
    const { id, columnName, newValue, oldValue } = s;
    if (String(newValue) === String(oldValue)) return true;
    const edit = { id };
    if (columnName === "text") edit.title = newValue;
    else if (columnName === "days") edit.duration = Number(newValue);
    else if (columnName === "start") edit.start = iso(newValue);
    else if (columnName === "pred") edit.predecessors = newValue;
    else if (columnName === "percent") edit.percent = Number(newValue);
    else if (columnName === "hours") edit.hours = Number(newValue);
    setTimeout(() => change("Edit", edit, true)); // po zamknięciu edytora
    return true;
  });

  gantt.attachEvent("onBeforeTaskDrag", (id, mode) => {
    const t = gantt.getTask(id);
    if (t.kind === "milestone") return mode === "move" && !t.started;
    return t.kind === "task" && !(t.started && mode === "move") && t.percent < 100;
  });
  gantt.attachEvent("onAfterTaskDrag", (id, mode) => {
    const t = gantt.getTask(id), start = gantt.roundDate(new Date(t.start_date)), end = gantt.roundDate(new Date(t.end_date));
    const snap = d => addDays(d, d.getHours() >= 12 ? 1 : 0);
    if (mode === "move") change("Edit", { id, start: iso(t.kind === "milestone" ? addDays(snap(start), -1) : snap(start)) }, true);
    else change("Edit", { id, finish: iso(addDays(snap(end), -1)) }, true);
  });
  gantt.attachEvent("onBeforeLinkAdd", (id, link) => {
    if (gantt.$parsing || !link.source || busy) return true;
    const types = ["FS", "SS", "FF", "SF"];
    if ([link.source, link.target].some(x => /^(phase|sprint)-/.test(x))) { App.toast("Połącz zadania, kamienie milowe lub blok zwinny.", true); return false; }
    change("Link", { from: link.source, to: link.target, type: Number(link.type) in types ? Number(link.type) : 0 }, true);
    return false;
  });
  gantt.attachEvent("onLinkDblClick", id => {
    if (info.canEdit && confirm("Usunąć tę zależność?")) change("Unlink", { linkId: id });
    return false;
  });
  gantt.attachEvent("onTaskDblClick", id => {
    const t = gantt.getTask(id);
    if (!["phase", "sprint"].includes(t.kind)) App.openCard(id);
    return false;
  });
  gantt.attachEvent("onGanttRender", drawOverlays);

  // ---------- Pasek narzędzi ----------
  const selectedTask = () => { const id = gantt.getSelectedId(); return id && gantt.isTaskExists(id) ? gantt.getTask(id) : null; };
  const commands = {
    add: () => create("Task", "Nazwa zadania"), milestone: () => create("Milestone", "Nazwa kamienia milowego"),
    indent: t => change("Indent", { itemId: t.id, deeper: true }), outdent: t => change("Indent", { itemId: t.id, deeper: false }),
    up: t => change("Reorder", { itemId: t.id, direction: -1 }), down: t => change("Reorder", { itemId: t.id, direction: 1 }),
    free: t => change("Edit", { id: t.id, clearConstraint: true }, true),
    delete: t => { if (confirm(`Usunąć #${t.number} ${t.text}?`)) change("Remove", { itemId: t.id }); },
    baseline: () => { const name = prompt("Nazwa planu bazowego", `Plan z ${new Date().toLocaleDateString("pl-PL")}`); if (name !== null) change("Baseline", { name }); }
  };
  function create(type, label) {
    const t = selectedTask(), phase = t ? gantt.getTask(`phase-${t.phaseId}`) : gantt.getTaskBy(x => x.kind === "phase" && x.mode === "waterfall").at(-1);
    if (!phase) { App.toast("Najpierw dodaj fazę kaskadową na stronie przeglądu.", true); return; }
    if (phase.mode === "agile") { App.toast("W fazie zwinnej pracę dodaje się do backlogu. Zaznacz wiersz fazy kaskadowej.", true); return; }
    const title = prompt(`${label} (faza: ${phase.text})`);
    if (title?.trim()) change("Add", { phaseId: phase.phaseId, type, title, parentId: t?.kind === "summary" ? t.id : null });
  }
  document.addEventListener("click", e => {
    const zoomButton = e.target.closest("[data-zoom]");
    if (zoomButton) { setZoom(zoomButton.dataset.zoom); gantt.render(); return; }
    const command = e.target.closest("[data-cmd]")?.dataset.cmd;
    if (!command) return;
    const t = selectedTask();
    if (!["add", "milestone", "baseline"].includes(command) && (!t || ["phase", "sprint", "block"].includes(t.kind))) { App.toast("Zaznacz najpierw wiersz zadania.", true); return; }
    commands[command](t);
  });
  const toggles = { "show-critical": on => root.classList.toggle("show-critical", on), "show-baseline": on => root.classList.toggle("hide-baseline", !on) };
  for (const [id, apply] of Object.entries(toggles)) {
    const input = document.getElementById(id);
    input.addEventListener("change", () => apply(input.checked));
    apply(input.checked);
  }
  const applyTheme = () => gantt.setSkin(document.documentElement.dataset.bsTheme === "dark" ? "dark" : "terrace");
  document.addEventListener("app:theme", applyTheme);
  document.addEventListener("app:card-changed", load);

  gantt.config.layout = {
    css: "gantt_container", cols: [
      { width: Math.min(640, Math.round(root.clientWidth * .52)), min_width: 260, rows: [{ view: "grid", scrollX: "gridScroll", scrollable: true, scrollY: "scrollVer" }, { view: "scrollbar", id: "gridScroll", group: "horizontal" }] },
      { resizer: true, width: 1 },
      { rows: [{ view: "timeline", scrollX: "scrollHor", scrollY: "scrollVer" }, { view: "scrollbar", id: "scrollHor", group: "horizontal" }] },
      { view: "scrollbar", id: "scrollVer" }
    ]
  };
  setZoom("week");
  gantt.config.columns = columns(false);
  applyTheme();
  gantt.init(root);
  load();
})();
