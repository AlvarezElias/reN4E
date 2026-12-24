// Runs before the page is painted, so the chosen theme never flashes the default one. The CSP does not allow it inline.
(() => {
  const KEY = 'ren4.theme';
  const root = document.documentElement;

  const read = () => {
    try {
      return localStorage.getItem(KEY);
    } catch {
      return null; // Storage can be blocked. The theme still changes; it just is not remembered.
    }
  };

  const apply = (id) => {
    root.dataset.theme = id || 'lima';
    dispatchEvent(new Event('ren4-theme'));
  };

  // Another tab changed it.
  addEventListener('storage', (event) => {
    if (event.key === KEY) apply(event.newValue);
  });

  window.ren4Theme = {
    get: () => root.dataset.theme,
    set: (id) => {
      try {
        localStorage.setItem(KEY, id);
      } catch {
        // Same as above.
      }
      apply(id);
    },
  };

  apply(read());
})();
