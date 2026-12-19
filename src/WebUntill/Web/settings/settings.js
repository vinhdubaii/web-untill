'use strict';

// ---- small helpers ----

const $ = (id) => document.getElementById(id);

/** Builds an element: h('div', {class: 'x', onclick: fn}, child, 'text', ...). */
function h(tag, props, ...kids) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(props || {})) {
    if (v == null || v === false) continue;
    if (k.startsWith('on')) el.addEventListener(k.slice(2), v);
    else if (k === 'html') el.innerHTML = v;
    else el.setAttribute(k, v === true ? '' : v);
  }
  for (const kid of kids.flat(Infinity)) {
    if (kid == null || kid === false) continue;
    el.append(kid.nodeType ? kid : document.createTextNode(kid));
  }
  return el;
}

const svg = (body, size = 14) =>
  `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${body}</svg>`;

// ---- pages: icon, tile color ----

const PAGES = {
  profile:   { color: '#0a84ff', icon: '<circle cx="12" cy="8" r="4"/><path d="M4 21c1-4.5 4-6.5 8-6.5s7 2 8 6.5"/>' },
  general:   { color: '#8e8e93', icon: '<circle cx="12" cy="12" r="3"/><path d="M12 2v3M12 19v3M2 12h3M19 12h3M4.9 4.9 7 7M17 17l2.1 2.1M4.9 19.1 7 17M17 7l2.1-2.1"/>' },
  desktop:   { color: '#0a84ff', icon: '<rect x="3" y="4" width="18" height="13" rx="2"/><path d="M8 21h8M12 17v4"/>' },
  dock:      { color: '#48484d', icon: '<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M7 16h10"/>' },
  wallpaper: { color: '#32ade6', icon: '<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="9" cy="10" r="1.6"/><path d="m3 17 5-4 4 3 3-2 6 4"/>' },
  effects:   { color: '#af52de', icon: '<path d="M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8zM19 16l.8 2.2L22 19l-2.2.8L19 22l-.8-2.2L16 19l2.2-.8z"/>' },
  shortcuts: { color: '#8e8e93', icon: '<rect x="2.5" y="6" width="19" height="12" rx="2"/><path d="M6 10h.01M10 10h.01M14 10h.01M18 10h.01M7 14h10"/>' },
  about:     { color: '#8e8e93', icon: '<circle cx="12" cy="12" r="9"/><path d="M12 11v6M12 7.5v.01"/>' },
};

const HUES = ['#0a84ff', '#30a05a', '#bf5af2', '#e67814', '#dc3c50'];

// ---- state ----

let catalog = { pages: [], shortcuts: [] };
let state = null;
let visible = [];            // page ids shown in the sidebar for the current search
let page = 'general';
const trail = { back: [], forward: [] };
let refreshers = [];         // functions that bring the current page in line with `state`
let searchTicket = 0;

function applyState(next) {
  if (!next) return;
  state = next;
  drawProfileRow();
  refreshers.forEach((fn) => fn());
}

async function call(method, args) {
  try {
    return await app.call(method, args);
  } catch (e) {
    console.error(method, e);
    return null;
  }
}

/** Sends a change and shows what C# really ended up with. */
async function change(key, value) {
  state = { ...state, [key]: value }; // optimistic
  refreshers.forEach((fn) => fn());
  applyState(await call('settings.set', { key, value }));
}

// ---- avatar ----

function avatar(size) {
  const el = h('div', { class: 'avatar' });
  el.style.width = el.style.height = size + 'px';
  el.style.fontSize = size * 0.46 + 'px';
  if (state.avatar) {
    el.style.backgroundImage = `url("${state.avatar}")`;
  } else {
    el.style.background = HUES[state.hue % HUES.length];
    el.textContent = state.initial;
  }
  return el;
}

// ---- sidebar ----

function drawProfileRow() {
  const holder = $('list').querySelector('.profile');
  if (!holder) return;
  holder.replaceChildren(avatar(40), h('div', { class: 'who' }, h('b', {}, state.displayName), h('small', {}, 'Hồ sơ của bạn')));
}

function drawSidebar() {
  const list = $('list');
  list.replaceChildren();
  if (!visible.length) {
    list.append(h('div', { class: 'empty' }, 'Không có kết quả'));
    return;
  }
  let group = null;
  for (const entry of catalog.pages) {
    if (!visible.includes(entry.id)) continue;
    if (group !== null && entry.group !== group) list.append(h('div', { class: 'gap' }));
    group = entry.group;
    const on = entry.id === page;
    if (entry.id === 'profile') {
      const row = h('button', { class: 'profile' + (on ? ' on' : ''), 'data-page': entry.id, onclick: () => go(entry.id) });
      list.append(row);
      row.append(avatar(40), h('div', { class: 'who' }, h('b', {}, state.displayName), h('small', {}, 'Hồ sơ của bạn')));
      continue;
    }
    const meta = PAGES[entry.id] || PAGES.general;
    const tile = h('span', { class: 'tile', html: svg(meta.icon, 15) });
    tile.style.background = meta.color;
    list.append(h('button', { class: 'row-link' + (on ? ' on' : ''), 'data-page': entry.id, onclick: () => go(entry.id) },
      tile, h('span', { class: 't' }, entry.title)));
  }
}

async function search(query) {
  const ticket = ++searchTicket;
  $('clear').hidden = !query;
  const ids = await call('settings.search', { q: query });
  if (ticket !== searchTicket || !ids) return;
  visible = ids;
  drawSidebar();
}

// ---- navigation ----

function go(id, remember = true) {
  if (!PAGES[id]) return;
  if (remember && id !== page) {
    trail.back.push(page);
    trail.forward.length = 0;
  }
  page = id;
  show();
}

function back() {
  if (!trail.back.length) return;
  trail.forward.push(page);
  page = trail.back.pop();
  show();
}

function forward() {
  if (!trail.forward.length) return;
  trail.back.push(page);
  page = trail.forward.pop();
  show();
}

function show() {
  const entry = catalog.pages.find((p) => p.id === page);
  $('heading').textContent = entry ? entry.title : '';
  $('back').disabled = !trail.back.length;
  $('forward').disabled = !trail.forward.length;
  drawSidebar();
  refreshers = [];
  $('page').replaceChildren(...BUILD[page]());
  $('scroll').scrollTop = 0;
}

// ---- building blocks ----

const section = (title, ...rows) => h('div', { class: 'section' }, title ? h('h3', {}, title) : null, h('div', { class: 'card' }, rows));
const note = (text) => h('div', { class: 'note' }, text);
const btn = (text, onclick, cls = '') => h('button', { class: 'btn ' + cls, onclick }, text);

function row(label, hint, control, extra) {
  const el = h('div', { class: 'row' },
    h('div', { class: 'text' }, h('div', { class: 'label' }, label), hint ? h('div', { class: 'hint' }, hint) : null),
    control ? h('div', { class: 'control' }, control) : null);
  if (extra) extra(el);
  return el;
}

/** An on/off switch bound to a key of `state`. `set` defaults to the generic settings.set. */
function toggle(key, set) {
  const el = h('button', { class: 'switch', role: 'switch', 'aria-checked': 'false' });
  const read = () => el.setAttribute('aria-checked', String(!!state[key]));
  el.addEventListener('click', () => (set ? set(!state[key]) : change(key, !state[key])));
  refreshers.push(read);
  read();
  return el;
}

/** Whole number field with - and + buttons, 0 to 1440. */
function minutes(key) {
  const input = h('input', { type: 'number', min: 0, max: 1440, step: 1, inputmode: 'numeric', 'aria-label': 'Số phút' });
  const read = () => { if (document.activeElement !== input) input.value = state[key]; };
  const commit = () => {
    const n = Math.round(Number(input.value));
    const v = Number.isFinite(n) ? Math.min(1440, Math.max(0, n)) : state[key];
    input.value = v;
    if (v !== state[key]) change(key, v);
  };
  const nudge = (d) => { input.value = Math.min(1440, Math.max(0, Number(input.value || 0) + d)); commit(); };
  input.addEventListener('change', commit);
  input.addEventListener('keydown', (e) => { if (e.key === 'Enter') { commit(); input.blur(); } });
  refreshers.push(read);
  read();
  return h('div', { class: 'stepper' },
    h('button', { 'aria-label': 'Giảm', onclick: () => nudge(-1) }, '−'), input,
    h('button', { 'aria-label': 'Tăng', onclick: () => nudge(1) }, '+'));
}

// ---- pages ----

const BUILD = {
  profile() {
    const head = h('div', { class: 'head' });
    const problem = h('div', { class: 'problem', hidden: true });
    const remove = btn('Xóa ảnh', async () => {
      problem.hidden = true;
      applyState(await call('profile.removeAvatar'));
    });
    const redraw = () => {
      head.replaceChildren(avatar(96), h('h2', {}, state.displayName), h('p', {}, 'Tài khoản Windows: ' + state.windowsUser));
      remove.disabled = !state.avatar;
    };
    refreshers.push(redraw);
    redraw();

    const pick = btn('Chọn ảnh…', async () => {
      const result = await call('profile.pickAvatar');
      if (!result) return;
      problem.textContent = result.problem || '';
      problem.hidden = !result.problem;
      applyState(result.state);
    });

    const name = h('input', { class: 'field', type: 'text', maxlength: 40, autocomplete: 'off', spellcheck: 'false', 'aria-label': 'Tên hiển thị' });
    name.placeholder = state.windowsUser;
    const readName = () => { if (document.activeElement !== name) name.value = state.userName; };
    refreshers.push(readName);
    readName();
    const commitName = async () => {
      if (name.value.trim().replace(/\s+/g, ' ') === state.userName) return;
      applyState(await call('profile.setName', { name: name.value }));
      readName();
    };
    name.addEventListener('blur', commitName);
    name.addEventListener('keydown', (e) => { if (e.key === 'Enter') name.blur(); });

    return [
      head,
      section('Ảnh đại diện', row('Ảnh', 'Chọn một ảnh từ bất kỳ thư mục nào (PNG, JPG, BMP, WebP, GIF). Ảnh được cắt vuông ở giữa và hiện hình tròn.',
        h('div', { class: 'control' }, pick, remove))),
      problem,
      section('Tên', row('Tên hiển thị', 'Hiện khi rê chuột lên ảnh ở góc trên bên trái. Để trống sẽ dùng tên tài khoản Windows.', name)),
    ];
  },

  general() {
    return [
      section(null,
        row('Tự khởi động khi Windows mở', 'web-untill chạy sau khi bạn đăng nhập Windows.',
          toggle('autostart', async (on) => { state = { ...state, autostart: on }; refreshers.forEach((f) => f()); applyState(await call('autostart.set', { on })); })),
        row('Toàn màn hình', 'Phủ cả thanh tác vụ của Windows. Phím tắt: F11.', toggle('fullScreen'))),
      section('Cập nhật',
        row('Tự kiểm tra bản mới khi mở', null, toggle('checkUpdates')),
        row(`Phiên bản ${state.version}`, 'Bản mới tải từ GitHub Releases, đối chiếu mã SHA-256 rồi cài đè. Web và đăng nhập được giữ nguyên.',
          btn('Kiểm tra ngay', () => call('app.checkUpdate')))),
    ];
  },

  desktop() {
    return [
      section('Stage Manager',
        row('Stage Manager', 'Gom cửa sổ thành nhóm; các nhóm khác nằm ở cạnh trái. Phím tắt: Ctrl+Alt+S.', toggle('stageManager'))),
      section('Hiệu năng',
        row('Tạm ngưng web bị ẩn sau (phút)', '0 là không bao giờ. Web đang phát nhạc không bị tạm ngưng.', minutes('suspendMinutes'))),
      note('Muốn một web luôn chạy nền (nhạc, thông báo): chuột phải vào web → Sửa… → Giữ chạy nền.'),
    ];
  },

  dock() {
    const choice = (value, text) => {
      const el = h('button', { class: 'choice', role: 'radio', onclick: () => change('dockAutoHide', value) },
        h('span', { class: 'radio' }), h('span', {}, text));
      const read = () => el.setAttribute('aria-checked', String(state.dockAutoHide === value));
      refreshers.push(read);
      read();
      return el;
    };
    return [
      section('Hiển thị', h('div', { role: 'radiogroup' },
        choice(false, 'Luôn hiện (cửa sổ không đè lên Dock)'),
        choice(true, 'Tự ẩn và hiện (rê chuột xuống mép dưới)'))),
      section(null, row('Ẩn Dock khi trang web toàn màn hình', 'Đẩy chuột xuống mép dưới và giữ một chút để gọi Dock lại.', toggle('dockHideInFullScreen'))),
      note('Ctrl+Alt+D đổi nhanh giữa hai kiểu. Ghim hoặc bỏ ghim web: chuột phải vào web trong Launchpad hoặc trên Dock.'),
    ];
  },

  wallpaper() {
    const preview = h('div', { class: 'preview' });
    const caption = h('div', { class: 'caption' });
    const folders = h('div', { class: 'card' });
    let shown = null;
    const redraw = () => {
      const url = state.wallpaper ? state.wallpaper.url : null;
      if (url !== shown) {
        shown = url;
        preview.style.backgroundImage = url ? `url("${url}")` : 'none';
      }
      caption.textContent = state.wallpaper ? state.wallpaper.name : 'Chưa có hình nền nào. Thêm một thư mục ảnh bên dưới.';
      folders.replaceChildren(
        ...state.wallpaperFolders.map((path) =>
          row(h('span', { class: 'path', title: path }, h('bdi', {}, path)), null,
            btn('Bỏ', async () => applyState(await call('wallpaper.removeFolder', { path }))))),
        row('Thêm thư mục hình nền…', 'Không chọn thư mục nào thì dùng Pictures\\web-untill, rồi tới ảnh có sẵn của Windows.',
          btn('Thêm…', async () => applyState(await call('wallpaper.addFolder')))));
    };
    refreshers.push(redraw);
    redraw();
    return [
      preview, caption,
      section(null,
        row('Đổi hình nền ngay', null, btn('Đổi', async () => applyState(await call('wallpaper.next')))),
        row('Tự đổi hình nền mỗi (phút)', '0 là không tự đổi.', minutes('wallpaperMinutes'))),
      h('div', { class: 'section' }, h('h3', {}, 'Thư mục hình nền'), folders),
    ];
  },

  effects() {
    const lamp = row('Magic Lamp khi thu nhỏ', 'Cửa sổ bị hút xuống Dock như đèn thần.', toggle('magicLamp'));
    const wobbly = row('Wobbly khi kéo cửa sổ', 'Cửa sổ lắc nhẹ như thạch khi kéo.', toggle('wobbly'));
    const dim = () => [lamp, wobbly].forEach((el) => el.classList.toggle('disabled', !state.effects));
    refreshers.push(dim);
    dim();
    return [
      section(null, row('Hiệu ứng chuyển động', 'Tắt thì mọi thứ hiện ra tức thì và Dock không phóng to. Nên tắt trên máy yếu.', toggle('effects'))),
      section('Chi tiết', lamp, wobbly),
    ];
  },

  shortcuts() {
    return [
      section(null, catalog.shortcuts.map((s) =>
        row(s.what, null, h('div', { class: 'keys' }, s.keys.split('+').map((k) => h('kbd', {}, k.trim())))))),
      note('Phím tắt chỉ chạy khi web-untill đang ở phía trước, nên không chiếm phím của chương trình khác.'),
    ];
  },

  about() {
    const icon = h('div', { class: 'appicon' });
    const fallback = () => {
      icon.className = 'appicon tile';
      icon.style.background = '#6e6e76';
      icon.style.borderRadius = '19px';
      icon.innerHTML = svg(PAGES.general.icon, 46);
    };
    const img = h('img', { src: 'https://asset.webuntill.local/settings.png', alt: '' });
    img.addEventListener('error', fallback);
    icon.append(img);
    return [
      h('div', { class: 'head' },
        icon,
        h('h2', {}, 'web-untill'),
        h('p', {}, 'Phiên bản ' + state.version),
        h('div', { class: 'tag' }, 'Màn hình desktop kiểu macOS cho các trang web.'),
        h('a', { role: 'link', tabindex: 0, onclick: () => call('app.openRepo'), onkeydown: (e) => { if (e.key === 'Enter') call('app.openRepo'); } },
          'github.com/vinhdubaii/web-untill')),
      section(null,
        row('Kiểm tra cập nhật', null, btn('Kiểm tra', () => call('app.checkUpdate'))),
        row('Thư mục dữ liệu', '%LOCALAPPDATA%\\web-untill: danh sách web, đăng nhập, ảnh đại diện, log.', btn('Mở', () => call('app.openData'))),
        row('Thoát web-untill', 'Đóng toàn bộ desktop và các cửa sổ đang mở.', btn('Thoát', () => call('app.quit')))),
    ];
  },
};

// ---- start ----

async function start() {
  app.dragRegion($('sideTop'));
  app.dragRegion($('bar'));
  $('back').addEventListener('click', back);
  $('forward').addEventListener('click', forward);

  const input = $('search');
  input.addEventListener('input', () => search(input.value.trim()));
  input.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') { input.value = ''; search(''); }
    if (e.key === 'Enter' && visible.length) go(visible[0]);
  });
  $('clear').addEventListener('click', () => { input.value = ''; search(''); input.focus(); });

  document.addEventListener('keydown', (e) => {
    if (e.altKey && e.key === 'ArrowLeft') { back(); e.preventDefault(); }
    else if (e.altKey && e.key === 'ArrowRight') { forward(); e.preventDefault(); }
    else if ((e.ctrlKey && e.key.toLowerCase() === 'f')) { input.focus(); input.select(); e.preventDefault(); }
  });

  const [cat, first] = await Promise.all([call('settings.catalog'), call('settings.get')]);
  if (!cat || !first) {
    $('page').replaceChildren(h('div', { class: 'note' }, 'Không kết nối được với web-untill. Đóng cửa sổ này rồi mở lại.'));
    return;
  }
  catalog = cat;
  state = first;
  visible = catalog.pages.map((p) => p.id);
  show();

  // Something else (a shortcut key, another window) may have changed the settings meanwhile.
  window.addEventListener('focus', async () => applyState(await call('settings.get')));
}

start();
