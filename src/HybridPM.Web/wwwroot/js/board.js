// Przeciąganie kart między kolumnami.
(() => {
  function init() {
    const board = document.getElementById("board");
    if (!board || board.dataset.move !== "true") return;
    for (const list of board.querySelectorAll(".board-cards"))
      Sortable.create(list, {
        group: "board", animation: 140, delay: 120, delayOnTouchOnly: true,
        async onEnd(e) {
          if (e.from === e.to && e.oldIndex === e.newIndex) return;
          try {
            await App.send(`/Board/Move/${board.dataset.project}`, { itemId: e.item.dataset.id, columnId: e.to.dataset.column, index: e.newIndex, version: e.item.dataset.version });
          } catch { /* komunikat już pokazany; odświeżenie cofa kartę */ }
          await App.refresh("#board");
        }
      });
  }
  document.addEventListener("app:refreshed", init);
  document.addEventListener("app:card-changed", () => App.refresh("#board"));
  init();
})();
