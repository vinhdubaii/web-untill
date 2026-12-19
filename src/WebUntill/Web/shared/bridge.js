// The page's only door to C#. See UI/PageBridge.cs: {id, m, a} goes out, {id, ok, r | e} or {ev, d} comes back.
(() => {
  const host = window.chrome && window.chrome.webview;
  let seq = 0;
  const pending = new Map();
  const listeners = new Map();

  if (host) {
    host.addEventListener('message', (event) => {
      const m = event.data;
      if (!m || typeof m !== 'object') return;
      if ('id' in m) {
        const wait = pending.get(m.id);
        if (!wait) return;
        pending.delete(m.id);
        if (m.ok) wait.resolve(m.r);
        else wait.reject(new Error(m.e || 'failed'));
      } else if (m.ev) {
        (listeners.get(m.ev) || []).forEach((fn) => fn(m.d));
      }
    });
  }

  const interactive = 'button, input, textarea, select, a, [data-nodrag], [contenteditable="true"]';

  window.app = {
    /** Calls a C# method and resolves with its answer. */
    call(method, args) {
      return new Promise((resolve, reject) => {
        if (!host) return reject(new Error('no host'));
        const id = ++seq;
        pending.set(id, { resolve, reject });
        host.postMessage({ id, m: method, a: args || {} });
      });
    },
    /** Runs fn when C# pushes the event. */
    on(name, fn) {
      if (!listeners.has(name)) listeners.set(name, []);
      listeners.get(name).push(fn);
    },
    /** Makes an area move the window; double click zooms it. Buttons and fields inside keep working. */
    dragRegion(element) {
      element.addEventListener('pointerdown', (e) => {
        if (e.button !== 0 || e.target.closest(interactive)) return;
        window.app.call('window.drag').catch(() => {});
      });
      element.addEventListener('dblclick', (e) => {
        if (e.target.closest(interactive)) return;
        window.app.call('window.zoom').catch(() => {});
      });
    },
  };

  // Nothing in these pages should open the browser's own menu or start a drag of a picture.
  document.addEventListener('contextmenu', (e) => {
    if (!e.target.closest('[data-allow-menu]')) e.preventDefault();
  });
  document.addEventListener('dragstart', (e) => e.preventDefault());
})();
