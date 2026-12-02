import { api, state, can, P, esc, toast, fail, actions } from './core.js';

const routes = {
  tables: { title: 'Sơ đồ bàn', mod: () => import('./pages/tables.js'), perm: 0 },
  order: { title: 'Gọi món', mod: () => import('./pages/order.js'), perm: 0, hidden: true },
  reservations: { title: 'Đặt bàn', mod: () => import('./pages/reservations.js'), perm: 0 },
  invoices: { title: 'Hoá đơn', mod: () => import('./pages/invoices.js'), perm: 0 },
  sec1: { sec: 'QUẢN TRỊ' },
  menu: { title: 'Thực đơn & giá', mod: () => import('./pages/menu.js'), perm: P.EditMenu },
  inventory: { title: 'Nguyên liệu', mod: () => import('./pages/inventory.js'), perm: P.Admin },
  recipes: { title: 'Định lượng món', mod: () => import('./pages/recipes.js'), perm: P.EditMenu, sub: true },
  usage: { title: 'Sản lượng hôm nay', mod: () => import('./pages/usage.js'), perm: P.ViewReports, sub: true },
  forecast: { title: 'Dự trù ngày mai', mod: () => import('./pages/forecast.js'), perm: P.ViewReports, sub: true },
  reports: { title: 'Báo cáo doanh thu', mod: () => import('./pages/reports.js'), perm: P.ViewReports },
  profit: { title: 'Lợi nhuận', mod: () => import('./pages/profit.js'), perm: P.ViewReports },
  expenses: { title: 'Sổ chi phí', mod: () => import('./pages/expenses.js'), perm: P.Admin, sub: true },
  staff: { title: 'Nhân viên', mod: () => import('./pages/staff.js'), perm: P.Admin },
  settings: { title: 'Cài đặt quán', mod: () => import('./pages/settings.js'), perm: P.Admin },
};

const app = document.getElementById('app');
let cleanup = null;
let resvTimer = null;

async function boot() {
  try {
    const r = await api('/api/me', { allow401: true });
    state.me = r.staff; state.shopName = r.shopName; state.clockedIn = r.clockedIn;
  } catch { state.me = null; }
  window.addEventListener('hashchange', route);
  route();
}

function parseHash() {
  const h = location.hash.replace(/^#\/?/, '');
  const [path, query] = h.split('?');
  const parts = path.split('/').filter(Boolean);
  const params = Object.fromEntries(new URLSearchParams(query || ''));
  return { name: parts[0] || 'tables', id: parts[1], params };
}

async function route() {
  if (cleanup) { try { cleanup(); } catch { } cleanup = null; }
  const { name, id, params } = parseHash();
  if (!state.me || name === 'login') { renderLogin(); return; }
  const r = routes[name];
  if (!r || r.sec) { location.hash = '#/tables'; return; }
  if (r.perm && !can(r.perm)) { renderShell(name); document.getElementById('page').innerHTML = `<div class="card empty">Bạn không có quyền xem mục này.</div>`; return; }
  renderShell(name);
  // phần tử trang mới cho mỗi lần chuyển màn (bỏ hết sự kiện của màn cũ)
  const old = document.getElementById('page');
  const page = old.cloneNode(false);
  old.replaceWith(page);
  page.innerHTML = '<div class="empty">Đang tải…</div>';
  document.title = `${r.title} · ${state.shopName}`;
  try {
    const m = await r.mod();
    const c = await m.render(page, { id, ...params });
    if (typeof c === 'function') cleanup = c;
  } catch (e) {
    fail(e);
    page.innerHTML = `<div class="card empty">Không tải được trang: ${esc(e.message)}</div>`;
  }
}

function renderShell(active) {
  if (document.getElementById('page') && app.dataset.shell === state.me.id + '') {
    app.querySelectorAll('.nav a[data-r]').forEach(a => a.classList.toggle('on', a.dataset.r === active || (active === 'order' && a.dataset.r === 'tables')));
    app.querySelector('.nav')?.classList.remove('open');
    return;
  }
  app.dataset.shell = state.me.id;
  const links = Object.entries(routes).map(([k, r]) => {
    if (r.sec) return can(P.EditMenu | P.ViewReports | P.Admin) ? `<div class="sec">${r.sec}</div>` : '';
    if (r.hidden || (r.perm && !can(r.perm))) return '';
    const on = k === active || (active === 'order' && k === 'tables');
    return `<a href="#/${k}" data-r="${k}" class="${on ? 'on' : ''}${r.sub ? ' sub' : ''}">${esc(r.title)}${k === 'reservations' ? '<span class="cnt hidden" id="resv-cnt"></span>' : ''}</a>`;
  }).join('');
  app.innerHTML = `
  <div class="topbar noprint"><button aria-label="Mở menu" id="menu-btn">☰</button><b>${esc(state.shopName)}</b></div>
  <div class="layout">
    <nav class="nav noprint" aria-label="Menu chính">
      <div class="shop">${esc(state.shopName)}</div>
      ${links}
      <div class="me">
        <span>Đăng nhập: <b style="color:#fff">${esc(state.me.name)}</b><br>${esc(state.me.role)}</span>
        <button data-act="clock">Chấm công vào / ra ca</button>
        <button data-act="logout">Đăng xuất</button>
      </div>
    </nav>
    <main class="main" id="page"></main>
  </div>`;
  app.querySelector('#menu-btn').onclick = () => app.querySelector('.nav').classList.toggle('open');
  actions(app.querySelector('.nav'), {
    logout: async () => { await api('/api/logout', { body: {} }); state.me = null; location.hash = '#/login'; route(); },
    clock: () => clockDialog(),
  });
  clearInterval(resvTimer);
  const upd = async () => {
    try {
      const r = await api('/api/reservations/pending-count');
      const el = document.getElementById('resv-cnt');
      if (el) { el.textContent = r.count; el.classList.toggle('hidden', !r.count); }
    } catch { }
  };
  upd(); resvTimer = setInterval(upd, 30000);
}

function renderLogin() {
  clearInterval(resvTimer);
  app.dataset.shell = '';
  document.title = 'Đăng nhập';
  let pin = '';
  app.innerHTML = `
  <div class="login">
    <div class="box">
      <h1 id="shop">Đăng nhập</h1>
      <div class="muted sm">Nhập mã PIN nhân viên</div>
      <div class="pin-dots" aria-live="polite" id="dots"></div>
      <input type="password" inputmode="numeric" autocomplete="off" id="pinInput" aria-label="Mã PIN" style="position:absolute;left:-9999px">
      <div class="pad">${[1, 2, 3, 4, 5, 6, 7, 8, 9].map(n => `<button data-n="${n}">${n}</button>`).join('')}<button data-n="c" aria-label="Xoá">⌫</button><button data-n="0">0</button><button data-n="ok" style="background:#1E6B52;color:#fff;font-size:18px">Vào</button></div>
      <div class="row gap8"><button class="btn grow" id="cin">Vào ca</button><button class="btn grow" id="cout">Ra ca</button></div>
      <div class="xs muted" id="hint">Lần đầu dùng: PIN chủ quán là <b>1234</b> – hãy đổi trong mục Nhân viên.</div>
    </div>
  </div>`;
  const dots = app.querySelector('#dots');
  const draw = () => dots.innerHTML = Array.from({ length: Math.max(4, pin.length) }, (_, i) => `<i class="${i < pin.length ? 'f' : ''}"></i>`).join('');
  draw();
  const submit = async () => {
    if (!pin) return;
    try {
      const r = await api('/api/login', { body: { pin }, allow401: true });
      state.me = r.staff;
      const me = await api('/api/me');
      state.shopName = me.shopName;
      if (!location.hash || location.hash.startsWith('#/login')) location.hash = '#/tables';
      route();
    } catch (e) { pin = ''; draw(); fail(e); }
  };
  const clock = async (action) => {
    if (!pin) { toast('Nhập mã PIN trước rồi bấm Vào ca / Ra ca', true); return; }
    try { const r = await api('/api/clock', { body: { pin, action } }); toast(r.message); pin = ''; draw(); } catch (e) { fail(e); }
  };
  app.querySelectorAll('.pad button').forEach(b => b.onclick = () => {
    const n = b.dataset.n;
    if (n === 'c') pin = pin.slice(0, -1); else if (n === 'ok') return submit(); else if (pin.length < 8) pin += n;
    draw();
  });
  app.querySelector('#cin').onclick = () => clock('in');
  app.querySelector('#cout').onclick = () => clock('out');
  const onKey = e => {
    if (!document.querySelector('.login')) { document.removeEventListener('keydown', onKey); return; }
    if (/^\d$/.test(e.key) && pin.length < 8) { pin += e.key; draw(); }
    else if (e.key === 'Backspace') { pin = pin.slice(0, -1); draw(); }
    else if (e.key === 'Enter') submit();
  };
  document.addEventListener('keydown', onKey);
}

async function clockDialog() {
  const { modal, mhead } = await import('./core.js');
  modal(`${mhead('Chấm công')}
    <p class="sm muted" style="margin:0">Nhân viên nhập mã PIN của mình rồi chọn Vào ca hoặc Ra ca.</p>
    <label class="f">Mã PIN<input id="p" type="password" inputmode="numeric" autocomplete="off"></label>
    <div class="mf"><button class="btn" id="in">Vào ca</button><button class="btn primary" id="out">Ra ca</button></div>`,
    {
      onOpen: (b, close) => {
        const go = async (action) => {
          try { const r = await api('/api/clock', { body: { pin: b.querySelector('#p').value, action } }); toast(r.message); close(true); } catch (e) { fail(e); }
        };
        b.querySelector('#in').onclick = () => go('in');
        b.querySelector('#out').onclick = () => go('out');
      }
    });
}

boot();
