// Funkcje wspólne: wysyłanie formularzy bez przeładowania, powiadomienia, okno karty.
const App = (() => {
  const token = document.querySelector("meta[name=csrf]").content;

  function toast(message, isError = false) {
    if (!message) return;
    const box = document.createElement("div");
    box.className = `toast align-items-center text-bg-${isError ? "danger" : "success"} border-0`;
    box.role = isError ? "alert" : "status";
    box.innerHTML = '<div class="d-flex"><div class="toast-body"></div><button type="button" class="btn-close btn-close-white me-2 m-auto" data-bs-dismiss="toast" aria-label="Zamknij"></button></div>';
    box.querySelector(".toast-body").textContent = message;
    document.getElementById("toasts").append(box);
    box.addEventListener("hidden.bs.toast", () => box.remove());
    new bootstrap.Toast(box, { delay: isError ? 9000 : 4500 }).show();
  }

  /** Wysyła dane i zwraca JSON. Przy błędzie pokazuje komunikat i zgłasza wyjątek. */
  async function send(url, data, json = false) {
    const body = json ? JSON.stringify(data) : data instanceof FormData ? data : new URLSearchParams(Object.entries(data ?? {}).filter(([, v]) => v !== null && v !== undefined));
    const headers = { "X-Requested-With": "fetch", "X-CSRF-TOKEN": token };
    if (json) headers["Content-Type"] = "application/json";
    let response;
    try { response = await fetch(url, { method: "POST", body, headers }); }
    catch { toast("Brak połączenia z serwerem. Zmiana nie została zapisana.", true); throw new Error("offline"); }
    if (response.redirected && response.url.includes("/Account/Login")) { location.reload(); throw new Error("login"); }
    const result = response.headers.get("content-type")?.includes("json") ? await response.json() : {};
    if (!response.ok) {
      const message = result.error ?? "Nie udało się zapisać zmiany. Odśwież stronę i spróbuj ponownie.";
      toast(message, true);
      throw new Error(message);
    }
    toast(result.message);
    return result;
  }

  /** Podmienia fragment strony świeżą wersją z serwera. */
  async function refresh(selector) {
    const target = document.querySelector(selector);
    if (!target) return;
    const html = await (await fetch(location.href, { headers: { "Cache-Control": "no-cache" } })).text();
    const fresh = new DOMParser().parseFromString(html, "text/html").querySelector(selector);
    if (!fresh) { location.reload(); return; }
    target.replaceWith(fresh);
    document.dispatchEvent(new CustomEvent("app:refreshed", { detail: selector }));
  }

  // ---------- Okno karty ----------
  const modalElement = document.getElementById("card-modal");
  let cardChanged = false;

  async function openCard(id) {
    const response = await fetch(`/WorkItems/Card/${id}`, { headers: { "X-Requested-With": "fetch" } });
    if (!response.ok) { toast("Nie udało się otworzyć karty.", true); return; }
    document.getElementById("card-content").innerHTML = await response.text();
    bootstrap.Modal.getOrCreateInstance(modalElement).show();
  }
  modalElement.addEventListener("hidden.bs.modal", () => {
    if (!cardChanged) return;
    cardChanged = false;
    document.dispatchEvent(new CustomEvent("app:card-changed"));
  });

  // ---------- Zdarzenia ----------
  document.addEventListener("click", e => {
    const card = e.target.closest("[data-card]");
    if (card) { e.preventDefault(); openCard(card.dataset.card); return; }
    if (e.target.closest("[data-side-toggle]")) document.getElementById("side").classList.toggle("open");
    else if (!e.target.closest("#side")) document.getElementById("side").classList.remove("open");
    if (e.target.closest("[data-theme-toggle]")) {
      const next = document.documentElement.dataset.bsTheme === "dark" ? "light" : "dark";
      document.documentElement.dataset.bsTheme = next;
      try { localStorage.setItem("theme", next); } catch { /* motyw nie zostanie zapamiętany */ }
      document.dispatchEvent(new CustomEvent("app:theme"));
    }
    const copy = e.target.closest("[data-copy]");
    if (copy) {
      const field = document.querySelector(copy.dataset.copy);
      field.select();
      const selected = () => toast("Zaznaczono link. Skopiuj go skrótem Ctrl+C.");
      // Schowek działa tylko przez HTTPS lub na localhost.
      if (navigator.clipboard) navigator.clipboard.writeText(field.value).then(() => toast("Skopiowano link."), selected);
      else selected();
    }
  });
  document.addEventListener("keydown", e => {
    if ((e.key === "Enter" || e.key === " ") && e.target.matches("[data-card][role=button]")) { e.preventDefault(); openCard(e.target.dataset.card); }
  });
  document.addEventListener("change", e => { if (e.target.matches("[data-autosubmit]")) e.target.form.requestSubmit(); });
  document.addEventListener("submit", async e => {
    const form = e.target;
    if (form.dataset.confirm && !confirm(form.dataset.confirm)) { e.preventDefault(); return; }
    if (!form.matches("[data-ajax]:not([data-ajax=off])")) return;
    e.preventDefault();
    const button = form.querySelector("button:not([type=button])");
    if (button) button.disabled = true;
    try {
      const result = await send(form.action, new FormData(form));
      if (form.closest("#card-content")) {
        cardChanged = true;
        if (result.close) bootstrap.Modal.getInstance(modalElement).hide();
        else await openCard(form.closest("[data-card-id]").dataset.cardId);
      } else if (form.dataset.refresh) await refresh(form.dataset.refresh);
    } catch {
      if (form.querySelector("[data-autosubmit]")) form.reset();
    } finally { if (button) button.disabled = false; }
  });
  // Strony bez własnej obsługi po prostu się odświeżają.
  document.addEventListener("app:card-changed", () => { if (!document.querySelector("#board, #backlog, #gantt")) location.reload(); });

  const toasts = document.getElementById("toasts");
  toast(toasts.dataset.message);
  toast(toasts.dataset.error, true);

  // Formularz fazy: pola zależne od metodyki i bramki.
  const phaseForm = document.querySelector("[data-phase-form]");
  if (phaseForm) {
    const update = () => {
      const mode = phaseForm.querySelector("[name=Mode]:checked")?.value ?? phaseForm.querySelector("[type=hidden][name=Mode]")?.value;
      phaseForm.querySelector("[data-agile-only]").hidden = mode !== "Agile";
      phaseForm.querySelector("[data-gate-only]").hidden = !phaseForm.querySelector("#HasGate").checked;
    };
    phaseForm.addEventListener("change", update);
    update();
  }
  return { send, toast, refresh, openCard };
})();
