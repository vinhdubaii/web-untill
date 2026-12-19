'use strict';

// ---- helpers ----

const $ = (id) => document.getElementById(id);

function h(tag, props, ...kids) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(props || {})) {
    if (v == null || v === false) continue;
    if (k.startsWith('on')) el.addEventListener(k.slice(2), v);
    else el.setAttribute(k, v === true ? '' : v);
  }
  for (const kid of kids.flat(Infinity)) {
    if (kid == null || kid === false) continue;
    el.append(kid.nodeType ? kid : document.createTextNode(kid));
  }
  return el;
}

async function call(method, args) {
  try {
    return await app.call(method, args);
  } catch (e) {
    console.error(method, e);
    return null;
  }
}

const SIDE_ICONS = {
  recent: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
  apps: '<rect x="4" y="4" width="6.5" height="6.5" rx="1.5"/><rect x="13.5" y="4" width="6.5" height="6.5" rx="1.5"/><rect x="4" y="13.5" width="6.5" height="6.5" rx="1.5"/><rect x="13.5" y="13.5" width="6.5" height="6.5" rx="1.5"/>',
  desktop: '<rect x="3" y="4" width="18" height="13" rx="2"/><path d="M8 21h8M12 17v4"/>',
  documents: '<path d="M6 3h8l5 5v13H6z"/><path d="M14 3v5h5M9 13h6M9 17h6"/>',
  downloads: '<circle cx="12" cy="12" r="9"/><path d="M12 7v8M8.5 12l3.5 3.5 3.5-3.5"/>',
  cloud: '<path d="M7 18a4 4 0 0 1-.6-7.96A6 6 0 0 1 18 9.5 4.3 4.3 0 0 1 17.5 18z"/>',
  drive: '<rect x="3" y="8" width="18" height="9" rx="2"/><path d="M7 14h.01M11 14h4"/>',
  usb: '<rect x="4" y="9" width="14" height="7" rx="2"/><path d="M18 11h3v3h-3M8 12.5h.01"/>',
  network: '<rect x="3" y="4" width="18" height="12" rx="2"/><path d="M8 20h8M12 16v4"/>',
  trash: '<path d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v6M14 11v6"/>',
};
const sideIcon = (name) =>
  `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round">${SIDE_ICONS[name] || SIDE_ICONS.drive}</svg>`;

const HUES = ['#0a84ff', '#30a05a', '#bf5af2', '#e67814', '#dc3c50'];

function formatSize(bytes) {
  if (bytes < 1024) return bytes + ' byte';
  const units = ['byte', 'KB', 'MB', 'GB', 'TB'];
  let value = bytes, unit = 0;
  while (value >= 1024 && unit < units.length - 1) { value /= 1024; unit++; }
  const text = value < 10 ? value.toFixed(1) : String(Math.round(value));
  return text.replace('.', ',') + ' ' + units[unit];
}

const dateFormat = new Intl.DateTimeFormat('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });

// ---- state ----

let L = null;               // the listing the page is showing
let entries = [];           // as sent; their numbers are what C# understands
let order = [];             // all entry numbers in the sorted order
let view = [];              // entry numbers after the filter
let posOf = new Int32Array(0);
let sel = new Set();        // selected entry numbers
let anchorE = -1, activeE = -1;
let query = '';
let listMode = false;
let navSeq = 0;
let renamingE = -1;
let noticeTimer = 0;
let loading = false;
const live = new Map();     // position in `view` -> element on screen

const GRID = { w: 104, h: 110, pad: 12 };
const ROW_H = 26;

const viewEl = $('view');
const spacer = $('spacer');

// ---- layout ----

function columns() {
  if (listMode) return 1;
  return Math.max(1, Math.floor((viewEl.clientWidth - GRID.pad * 2) / GRID.w));
}

function rectOf(pos, cols = columns()) {
  if (listMode) return { x: 0, y: pos * ROW_H, w: viewEl.clientWidth, h: ROW_H };
  const row = Math.floor(pos / cols), col = pos % cols;
  return { x: GRID.pad + col * GRID.w, y: GRID.pad + row * GRID.h, w: GRID.w, h: GRID.h };
}

function totalHeight(cols = columns()) {
  const rows = Math.ceil(view.length / cols);
  return listMode ? rows * ROW_H : rows * GRID.h + GRID.pad * 2;
}

// ---- drawing the items ----

function display(e) { return e.l || e.n; }

function iconFor(e, i) {
  const ico = h('div', { class: 'ico' });
  if (e.a) {
    ico.classList.add('tile');
    if (!e.af) ico.classList.add('inset');
    const img = h('img', { alt: '', src: `https://appicon.webuntill.local/${encodeURIComponent(e.a)}` });
    img.addEventListener('error', () => {
      img.remove();
      ico.classList.remove('inset');
      ico.style.background = HUES[[...e.n].reduce((s, c) => s + c.charCodeAt(0), 0) % HUES.length];
      ico.style.fontSize = listMode ? '11px' : '28px';
      ico.textContent = ([...e.n.trim()][0] || '?').toUpperCase();
    });
    ico.append(img);
  } else if (e.f) {
    ico.classList.add('folder');
  } else {
    ico.classList.add('file');
    if (e.x && e.x.length <= 5) ico.append(h('div', { class: 'badge' }, e.x.toUpperCase()));
    if (e.t) {
      const img = new Image();
      img.className = 'pic';
      img.alt = '';
      img.decoding = 'async';
      img.addEventListener('load', () => {
        ico.classList.remove('file');
        ico.querySelector('.badge')?.remove();
      });
      img.addEventListener('error', () => img.remove());
      img.src = `https://thumb.webuntill.local/${L.gen}/${i}?s=${listMode ? 48 : 128}`;
      ico.append(img);
    }
  }
  return ico;
}

function makeItem(pos) {
  const i = view[pos];
  const e = entries[i];
  const el = h('div', { class: 'item ' + (listMode ? 'row' : 'grid'), 'data-i': i, title: display(e) });
  el.append(iconFor(e, i), h('div', { class: 'name' }, display(e)));
  if (listMode) {
    el.append(
      h('div', { class: 'date' }, e.a ? '' : dateFormat.format(e.m)),
      h('div', { class: 'size' }, e.f || e.a ? '--' : formatSize(e.s)),
      h('div', { class: 'kind' }, e.k));
  }
  if (e.p) el.classList.add('cloud');
  const r = rectOf(pos);
  el.style.cssText = `left:${r.x}px;top:${r.y}px;width:${r.w}px;height:${r.h}px`;
  return el;
}

function paintState(el) {
  const i = +el.dataset.i;
  el.classList.toggle('sel', sel.has(i));
}

function render(force) {
  if (force) {
    for (const [pos, el] of live) if (+el.dataset.i !== renamingE) { el.remove(); live.delete(pos); }
  }
  const cols = columns();
  spacer.style.height = totalHeight(cols) + 'px';
  const rowH = listMode ? ROW_H : GRID.h;
  const first = Math.max(0, Math.floor((viewEl.scrollTop - (listMode ? 0 : GRID.pad)) / rowH) - 2);
  const last = Math.ceil((viewEl.scrollTop + viewEl.clientHeight) / rowH) + 2;
  const from = first * cols, to = Math.min(view.length, last * cols);
  for (const [pos, el] of live) {
    if ((pos < from || pos >= to) && +el.dataset.i !== renamingE) { el.remove(); live.delete(pos); }
  }
  const frag = document.createDocumentFragment();
  for (let pos = from; pos < to; pos++) {
    if (live.has(pos)) continue;
    const el = makeItem(pos);
    live.set(pos, el);
    frag.append(el);
  }
  spacer.append(frag);
  for (const el of live.values()) paintState(el);
}

function repaintSelection() {
  for (const el of live.values()) paintState(el);
  updateStatus();
}

function scrollToPos(pos) {
  const r = rectOf(pos);
  const top = viewEl.scrollTop, height = viewEl.clientHeight;
  if (r.y < top) viewEl.scrollTop = r.y - (listMode ? 0 : GRID.pad);
  else if (r.y + r.h > top + height) viewEl.scrollTop = r.y + r.h - height + (listMode ? 0 : GRID.pad);
}

viewEl.addEventListener('scroll', () => render(false));
new ResizeObserver(() => render(true)).observe(viewEl);

// ---- listing ----

function rebuildView() {
  const q = query.toLowerCase();
  view = q ? order.filter((i) => display(entries[i]).toLowerCase().includes(q)) : order.slice();
  posOf = new Int32Array(entries.length).fill(-1);
  view.forEach((i, p) => { posOf[i] = p; });
  for (const i of sel) if (posOf[i] < 0) sel.delete(i);
  if (activeE >= 0 && posOf[activeE] < 0) activeE = -1;
  if (anchorE >= 0 && posOf[anchorE] < 0) anchorE = -1;
}

function applyListing(l) {
  const same = L && L.kind === 'folder' && l.kind === 'folder' && L.path === l.path;
  const previousNames = same ? new Set([...sel].map((i) => entries[i].n)) : null;
  L = l;
  entries = l.entries;
  order = l.order;
  loading = false;

  sel = new Set();
  anchorE = activeE = -1;
  const names = l.selectNames != null ? new Set(l.selectNames) : previousNames;
  if (names && names.size) entries.forEach((e, i) => { if (names.has(e.n)) sel.add(i); });
  if (sel.size) anchorE = activeE = [...sel][0];

  if (!same && query) { query = ''; $('search').value = ''; }
  for (const el of live.values()) el.remove();
  live.clear();
  renamingE = -1;
  rebuildView();
  if (!same) viewEl.scrollTop = 0;

  $('title').textContent = l.title;
  $('back').disabled = !l.canBack;
  $('forward').disabled = !l.canForward;
  $('up').disabled = !l.canUp;
  document.title = l.title;
  drawSidebarSelection();
  drawCrumbs();
  drawColumnHeader();
  render(true);
  if (activeE >= 0) scrollToPos(posOf[activeE]);
  updateStatus();
  if (l.rename) {
    const i = entries.findIndex((e) => e.n === l.rename);
    if (i >= 0) startRename(i);
  }
}

function setList(on, tell = true) {
  listMode = on;
  $('viewIcons').classList.toggle('on', !on);
  $('viewList').classList.toggle('on', on);
  $('cols').hidden = !on;
  for (const el of live.values()) el.remove();
  live.clear();
  render(true);
  if (activeE >= 0 && posOf[activeE] >= 0) scrollToPos(posOf[activeE]);
  if (tell) call('finder.view', { list: on });
}

// ---- navigation and results ----

async function nav(args) {
  const seq = ++navSeq;
  loading = true;
  updateStatus();
  const listing = await call('finder.nav', args);
  if (seq !== navSeq) return;
  loading = false;
  if (!listing) { updateStatus(); return; }
  applyListing(listing);
}

function handleResult(r) {
  if (!r) return;
  if (r.listing) {
    navSeq++;
    applyListing(r.listing);
  }
  if (r.notice) notice(r.notice);
}

function chosen() { return { gen: L.gen, indices: [...sel].sort((a, b) => a - b) }; }

async function openSelection() {
  if (!L || !sel.size) return;
  const seq = ++navSeq;
  const r = await call('finder.open', chosen());
  if (seq !== navSeq) return;
  handleResult(r);
}

function openEntry(i) {
  sel = new Set([i]);
  anchorE = activeE = i;
  repaintSelection();
  openSelection();
}

const canChange = () => L && L.writable;

async function copySelection(cut) {
  if (!canChange() || !sel.size) return;
  handleResult(await call('finder.copy', { ...chosen(), cut }));
  cutSet = cut ? new Set(sel) : new Set();
  paintCut();
}

let cutSet = new Set();
function paintCut() {
  for (const el of live.values()) el.classList.toggle('cut', cutSet.has(+el.dataset.i));
}

async function paste() {
  if (!canChange()) return;
  handleResult(await call('finder.paste'));
  cutSet = new Set();
}

async function deleteSelection() {
  if (!canChange() || !sel.size) return;
  handleResult(await call('finder.delete', chosen()));
}

async function newFolder() {
  if (!canChange()) return;
  if (query) { query = ''; $('search').value = ''; rebuildView(); render(true); }
  handleResult(await call('finder.newFolder'));
}

async function sortBy(key, asc) {
  if (!L) return;
  if (asc === undefined) asc = L.sort.key === key ? !L.sort.asc : true;
  const r = await call('finder.sort', { key, asc });
  if (!r || !L || r.gen !== L.gen) return;
  L.sort = r.sort;
  order = r.order;
  rebuildView();
  drawColumnHeader();
  for (const el of live.values()) el.remove();
  live.clear();
  render(true);
}

// ---- selection ----

function selectOnly(i) {
  sel = new Set([i]);
  anchorE = activeE = i;
  repaintSelection();
}

function clickItem(i, ctrl, shift) {
  if (shift && anchorE >= 0 && posOf[anchorE] >= 0) {
    const [a, b] = [posOf[anchorE], posOf[i]].sort((x, y) => x - y);
    if (!ctrl) sel = new Set();
    for (let p = a; p <= b; p++) sel.add(view[p]);
    activeE = i;
  } else if (ctrl) {
    if (!sel.delete(i)) sel.add(i);
    anchorE = activeE = i;
  } else {
    sel = new Set([i]);
    anchorE = activeE = i;
  }
  repaintSelection();
}

function moveTo(pos, extend) {
  if (!view.length) return;
  pos = Math.max(0, Math.min(view.length - 1, pos));
  const i = view[pos];
  if (extend && anchorE >= 0 && posOf[anchorE] >= 0) clickItem(i, false, true);
  else selectOnly(i);
  scrollToPos(pos);
  render(false);
}

function moveBy(delta, extend) {
  if (!view.length) return;
  const from = activeE >= 0 && posOf[activeE] >= 0 ? posOf[activeE] : (delta > 0 ? -1 : view.length);
  moveTo(from + delta, extend);
}

// ---- mouse on the file area ----

viewEl.addEventListener('pointerdown', (e) => {
  const rect = viewEl.getBoundingClientRect();
  if (e.clientX > rect.left + viewEl.clientWidth) return; // the scroll bar
  const item = e.target.closest('.item');
  if (e.target.closest('.rename')) return;
  if (item) {
    const i = +item.dataset.i;
    if (e.button === 2) { if (!sel.has(i)) selectOnly(i); return; }
    if (e.button !== 0) return;
    clickItem(i, e.ctrlKey || e.metaKey, e.shiftKey);
    return;
  }
  if (e.button === 2) { sel = new Set(); repaintSelection(); return; }
  if (e.button !== 0) return;
  startMarquee(e);
});

viewEl.addEventListener('dblclick', (e) => {
  const item = e.target.closest('.item');
  if (item && !e.target.closest('.rename')) openEntry(+item.dataset.i);
});

// Auxiliary mouse buttons: back and forward, like a browser.
window.addEventListener('mouseup', (e) => {
  if (e.button === 3) { e.preventDefault(); nav({ kind: 'back' }); }
  if (e.button === 4) { e.preventDefault(); nav({ kind: 'forward' }); }
});

function startMarquee(e) {
  const box = $('marquee');
  const rect = viewEl.getBoundingClientRect();
  const origin = { x: e.clientX - rect.left, y: e.clientY - rect.top + viewEl.scrollTop };
  const additive = e.ctrlKey || e.metaKey;
  const base = additive ? new Set(sel) : new Set();
  if (!additive && sel.size) { sel = new Set(); repaintSelection(); }
  viewEl.focus();
  let moved = false;
  viewEl.setPointerCapture(e.pointerId);

  const onMove = (ev) => {
    const now = { x: ev.clientX - rect.left, y: ev.clientY - rect.top + viewEl.scrollTop };
    if (!moved && Math.hypot(now.x - origin.x, now.y - origin.y) < 4) return;
    moved = true;
    const x1 = Math.max(0, Math.min(origin.x, now.x)), x2 = Math.min(viewEl.clientWidth, Math.max(origin.x, now.x));
    const y1 = Math.max(0, Math.min(origin.y, now.y)), y2 = Math.max(origin.y, now.y);
    box.hidden = false;
    box.style.cssText = `left:${x1}px;top:${y1}px;width:${x2 - x1}px;height:${y2 - y1}px`;
    const cols = columns();
    const rowH = listMode ? ROW_H : GRID.h;
    const pad = listMode ? 0 : GRID.pad;
    const r1 = Math.max(0, Math.floor((y1 - pad) / rowH)), r2 = Math.floor((y2 - pad) / rowH);
    const next = new Set(base);
    for (let row = r1; row <= r2; row++) {
      for (let col = 0; col < cols; col++) {
        const pos = row * cols + col;
        if (pos >= view.length) break;
        const r = rectOf(pos, cols);
        if (r.x < x2 && r.x + r.w > x1 && r.y < y2 && r.y + r.h > y1) next.add(view[pos]);
      }
    }
    sel = next;
    repaintSelection();
  };
  const onUp = () => {
    viewEl.removeEventListener('pointermove', onMove);
    viewEl.removeEventListener('pointerup', onUp);
    viewEl.removeEventListener('pointercancel', onUp);
    box.hidden = true;
  };
  viewEl.addEventListener('pointermove', onMove);
  viewEl.addEventListener('pointerup', onUp);
  viewEl.addEventListener('pointercancel', onUp);
}

// ---- rename ----

function startRename(i) {
  const pos = posOf[i];
  if (pos < 0 || entries[i].a) return;
  scrollToPos(pos);
  render(false);
  const el = live.get(pos);
  if (!el) return;
  const e = entries[i];
  const nameEl = el.querySelector('.name');
  const input = h('input', { class: 'rename', type: 'text', value: e.n, spellcheck: 'false', autocomplete: 'off', 'aria-label': 'Tên mới' });
  renamingE = i;
  nameEl.replaceWith(input);
  input.focus();
  const dot = e.f ? -1 : e.n.lastIndexOf('.');
  input.setSelectionRange(0, dot > 0 ? dot : e.n.length);

  let done = false;
  const finish = async (commit) => {
    if (done) return;
    done = true;
    renamingE = -1;
    const typed = input.value;
    input.replaceWith(h('div', { class: 'name' }, display(e)));
    viewEl.focus();
    if (commit && typed.trim() !== e.n) handleResult(await call('finder.rename', { gen: L.gen, indices: [i], name: typed }));
  };
  input.addEventListener('keydown', (ev) => {
    ev.stopPropagation();
    if (ev.key === 'Enter') { ev.preventDefault(); finish(true); }
    else if (ev.key === 'Escape') { ev.preventDefault(); finish(false); }
  });
  input.addEventListener('blur', () => finish(true));
  input.addEventListener('pointerdown', (ev) => ev.stopPropagation());
  input.addEventListener('dblclick', (ev) => ev.stopPropagation());
}

function beginRename() {
  if (!canChange() || sel.size !== 1) return;
  startRename([...sel][0]);
}

// ---- keyboard ----

let typed = '', typedAt = 0;

document.addEventListener('keydown', (e) => {
  const inField = e.target instanceof HTMLInputElement;
  if (inField) {
    if (e.target.id !== 'search') return;
    if (e.key === 'Escape') { e.target.value = ''; setQuery(''); viewEl.focus(); e.preventDefault(); }
    else if (e.key === 'Enter' || e.key === 'ArrowDown') { viewEl.focus(); if (view.length && !sel.size) moveTo(0, false); e.preventDefault(); }
    return;
  }
  if (!L) return;
  const ctrl = e.ctrlKey || e.metaKey, shift = e.shiftKey, alt = e.altKey;
  const key = e.key;
  let handled = true;
  if (alt && key === 'ArrowLeft') nav({ kind: 'back' });
  else if (alt && key === 'ArrowRight') nav({ kind: 'forward' });
  else if ((alt || ctrl) && key === 'ArrowUp') nav({ kind: 'up' });
  else if (key === 'Backspace') nav({ kind: 'back' });
  else if (key === 'F5') nav({ kind: 'reload' });
  else if (key === 'Enter') openSelection();
  else if (ctrl && key.toLowerCase() === 'a') { sel = new Set(view); anchorE = view[0] ?? -1; activeE = view[view.length - 1] ?? -1; repaintSelection(); }
  else if (ctrl && key.toLowerCase() === 'f') { $('search').focus(); $('search').select(); }
  else if (ctrl && key === '1') setList(false);
  else if (ctrl && key === '2') setList(true);
  else if (ctrl && key.toLowerCase() === 'c') copySelection(false);
  else if (ctrl && key.toLowerCase() === 'x') copySelection(true);
  else if (ctrl && key.toLowerCase() === 'v') paste();
  else if (ctrl && shift && key.toLowerCase() === 'n') newFolder();
  else if (key === 'Delete') deleteSelection();
  else if (key === 'F2') beginRename();
  else if (key === 'Escape') {
    if (query) setQuery('', true);
    else if (sel.size) { sel = new Set(); repaintSelection(); }
  }
  else if (key === 'ArrowLeft' && !listMode) moveBy(-1, shift);
  else if (key === 'ArrowRight' && !listMode) moveBy(1, shift);
  else if (key === 'ArrowUp') moveBy(-columns(), shift);
  else if (key === 'ArrowDown') moveBy(columns(), shift);
  else if (key === 'Home') moveTo(0, shift);
  else if (key === 'End') moveTo(view.length - 1, shift);
  else if (key === 'PageUp') moveBy(-Math.max(1, Math.floor(viewEl.clientHeight / (listMode ? ROW_H : GRID.h))) * columns(), shift);
  else if (key === 'PageDown') moveBy(Math.max(1, Math.floor(viewEl.clientHeight / (listMode ? ROW_H : GRID.h))) * columns(), shift);
  else if (key.length === 1 && !ctrl && !alt && key !== ' ') {
    // Typing the start of a name jumps to it.
    const now = Date.now();
    typed = now - typedAt > 800 ? key.toLowerCase() : typed + key.toLowerCase();
    typedAt = now;
    const from = activeE >= 0 && posOf[activeE] >= 0 && typed.length === 1 ? posOf[activeE] + 1 : 0;
    let hit = -1;
    for (let k = 0; k < view.length && hit < 0; k++) {
      const pos = (from + k) % view.length;
      if (display(entries[view[pos]]).toLowerCase().startsWith(typed)) hit = pos;
    }
    if (hit >= 0) moveTo(hit, false);
  } else handled = false;
  if (handled) e.preventDefault();
});

// ---- search ----

function setQuery(text, clearBox) {
  query = text.trim();
  if (clearBox) $('search').value = '';
  rebuildView();
  for (const el of live.values()) el.remove();
  live.clear();
  viewEl.scrollTop = 0;
  render(true);
  updateStatus();
}

$('search').addEventListener('input', (e) => setQuery(e.target.value));

// ---- context menu ----

const menuEl = $('menu');

function closeMenu() {
  if (menuEl.hidden) return;
  menuEl.hidden = true;
  call('finder.holdDock', { on: false });
}

function openMenu(x, y, items) {
  menuEl.replaceChildren(...items.map((it) => {
    if (it === '-') return h('hr');
    const btn = h('button', { role: 'menuitem', disabled: it.disabled, onclick: () => { closeMenu(); it.run(); } },
      h('span', { class: 'mark' }, it.mark || ''), it.label);
    return btn;
  }));
  menuEl.hidden = false;
  const box = menuEl.getBoundingClientRect();
  menuEl.style.left = Math.max(4, Math.min(x, innerWidth - box.width - 4)) + 'px';
  menuEl.style.top = Math.max(4, Math.min(y, innerHeight - box.height - 4)) + 'px';
  call('finder.holdDock', { on: true });
}

document.addEventListener('pointerdown', (e) => { if (!menuEl.hidden && !menuEl.contains(e.target)) closeMenu(); }, true);
document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && !menuEl.hidden) { closeMenu(); e.stopPropagation(); } }, true);
window.addEventListener('blur', closeMenu);
viewEl.addEventListener('wheel', closeMenu, { passive: true });

viewEl.addEventListener('contextmenu', async (e) => {
  if (!L || e.target.closest('.rename')) return;
  const onItem = !!e.target.closest('.item') && sel.size > 0;
  const x = e.clientX, y = e.clientY;
  const writable = canChange();
  const items = [];
  if (onItem) {
    items.push({ label: 'Mở', run: openSelection });
    if (writable) {
      if (sel.size === 1 && !entries[[...sel][0]].a) items.push({ label: 'Hiện trong Explorer', run: () => call('finder.explorer', chosen()) });
      items.push('-',
        { label: 'Đổi tên', run: beginRename, disabled: sel.size !== 1 },
        { label: 'Sao chép', run: () => copySelection(false) },
        { label: 'Cắt', run: () => copySelection(true) },
        '-',
        { label: 'Chuyển vào Thùng rác', run: deleteSelection });
    }
  } else {
    if (writable) {
      const has = await call('finder.clip');
      items.push({ label: 'Thư mục mới', run: newFolder }, { label: 'Dán', run: paste, disabled: !has }, '-');
    }
    const sort = L.sort;
    for (const [key, text] of [['name', 'Tên'], ['modified', 'Ngày sửa đổi'], ['size', 'Kích thước'], ['kind', 'Loại']])
      items.push({ label: 'Sắp xếp theo ' + text.toLowerCase(), mark: sort.key === key ? '✓' : '', run: () => sortBy(key, sort.key === key ? sort.asc : true) });
    items.push({ label: sort.asc ? 'Chuyển sang giảm dần' : 'Chuyển sang tăng dần', run: () => sortBy(sort.key, !sort.asc) }, '-',
      { label: listMode ? 'Xem dạng biểu tượng' : 'Xem dạng danh sách', run: () => setList(!listMode) });
    if (writable) items.push('-', { label: 'Mở thư mục trong Explorer', run: () => call('finder.explorer', { folder: true }) });
  }
  openMenu(x, y, items);
});

// ---- chrome: sidebar, breadcrumbs, header, status ----

function sideRow(it) {
  const row = h('button', { class: 'row-link', 'data-id': it.id, title: it.name, onclick: () => nav({ kind: 'side', id: it.id }) },
    h('span', { style: 'display:flex' }), h('span', { class: 't' }, it.name));
  row.firstChild.innerHTML = sideIcon(it.icon);
  return row;
}

function buildSidebar(init) {
  const side = $('side');
  side.replaceChildren(
    ...init.main.map(sideRow),
    h('h4', {}, 'Yêu thích'), ...init.favorites.map(sideRow),
    h('h4', {}, 'Vị trí'), ...init.locations.map(sideRow),
    h('div', { id: 'drives' }),
    (() => {
      const trash = h('button', { class: 'row-link', title: 'Thùng rác', onclick: () => call('finder.recycle') },
        h('span', { style: 'display:flex' }), h('span', { class: 't' }, 'Thùng rác'));
      trash.firstChild.innerHTML = sideIcon('trash');
      return trash;
    })());
}

function addDrives(list) {
  const holder = $('drives');
  if (!holder || !list) return;
  holder.replaceChildren(...list.map(sideRow));
  drawSidebarSelection();
}

function drawSidebarSelection() {
  document.querySelectorAll('#side .row-link[data-id]').forEach((el) =>
    el.classList.toggle('on', !!L && el.dataset.id === L.side));
}

function drawCrumbs() {
  const box = $('crumbs');
  box.replaceChildren();
  if (!L || L.kind !== 'folder') { box.append(h('span', {}, L ? L.title : '')); return; }
  L.crumbs.forEach((c, k) => {
    const last = k === L.crumbs.length - 1;
    if (k) box.append(h('span', { class: 'sep' }, '›'));
    box.append(h('button', { class: last ? 'here' : '', title: c.path, tabindex: -1, onclick: () => { if (!last) nav({ kind: 'ancestor', path: c.path }); } }, c.name));
  });
}

function drawColumnHeader() {
  const names = { name: 'Tên', modified: 'Ngày sửa đổi', size: 'Kích thước', kind: 'Loại' };
  const cls = { name: 'c-name', modified: 'c-date', size: 'c-size', kind: 'c-kind' };
  $('cols').replaceChildren(...Object.keys(names).map((key) => {
    const on = L && L.sort.key === key;
    return h('button', { class: `${cls[key]} ${on ? 'sorted' : ''}`, onclick: () => sortBy(key) },
      names[key] + (on ? (L.sort.asc ? '  ▲' : '  ▼') : ''));
  }));
}

function updateStatus() {
  const status = $('status');
  if (status.classList.contains('notice')) return;
  const n = view.length;
  status.textContent = loading ? 'Đang tải…' : sel.size ? `Đã chọn ${sel.size} / ${n} mục` : `${n} mục`;

  const empty = $('empty');
  if (n > 0 || loading || !L) { empty.hidden = true; return; }
  empty.textContent = L.error
    || (query ? 'Không có kết quả.' : L.kind === 'apps' ? 'Chưa có web nào. Chuột phải vào desktop → Thêm web…' : 'Thư mục trống.');
  empty.hidden = false;
}

function notice(text) {
  const status = $('status');
  status.textContent = text;
  status.classList.add('notice');
  clearTimeout(noticeTimer);
  noticeTimer = setTimeout(() => { status.classList.remove('notice'); updateStatus(); }, 8000);
}

// ---- start ----

async function start() {
  app.dragRegion($('sideTop'));
  app.dragRegion($('bar'));
  $('back').addEventListener('click', () => nav({ kind: 'back' }));
  $('forward').addEventListener('click', () => nav({ kind: 'forward' }));
  $('up').addEventListener('click', () => nav({ kind: 'up' }));
  $('viewIcons').addEventListener('click', () => setList(false));
  $('viewList').addEventListener('click', () => setList(true));

  const init = await call('finder.init');
  if (!init) {
    $('empty').textContent = 'Không kết nối được với web-untill. Đóng cửa sổ này rồi mở lại.';
    $('empty').hidden = false;
    return;
  }
  buildSidebar(init);
  setList(!!init.listView, false);
  nav({ kind: 'start' }).then(() => viewEl.focus());
  call('finder.drives').then(addDrives);
}

start();
