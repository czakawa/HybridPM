// Wczytywany przed stylami, aby strona nie mignęła w złym motywie.
(() => {
  let theme = null;
  try { theme = localStorage.getItem("theme"); } catch { /* brak dostępu do pamięci przeglądarki */ }
  theme ??= matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  document.documentElement.dataset.bsTheme = theme;
})();
