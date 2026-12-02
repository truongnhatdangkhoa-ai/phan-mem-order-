// Tiện ích dùng chung cho giao diện thu ngân / quản trị
export const P = { Order: 1, Pay: 2, CancelSent: 4, EditMenu: 8, ViewReports: 16, Admin: 32 };
export const state = { me: null, shopName: '' };
export const can = (p) => !!state.me && (state.me.perms & p) !== 0;

export function esc(s) {
  return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
export function money(n) {
  n = Math.round(Number(n) || 0);
  const s = Math.abs(n).toString().replace(/\B(?=(\d{3})+(?!\d))/g, '.');
  return (n < 0 ? '−' : '') + s + 'đ';
}
export function num(n) {
  n = Math.round(Number(n) || 0);
  return (n < 0 ? '−' : '') + Math.abs(n).toString().replace(/\B(?=(\d{3})+(?!\d))/g, '.');
}
export function qty(v, digits = 3) {
  const r = Math.round((Number(v) || 0) * 10 ** digits) / 10 ** digits;
  return r.toLocaleString('vi-VN', { maximumFractionDigits: digits });
}
export function pct(v, d = 1) { return (Number(v) || 0).toLocaleString('vi-VN', { maximumFractionDigits: d }) + '%'; }
export function parseMoney(s) { const d = String(s ?? '').replace(/[^\d-]/g, ''); return d ? parseInt(d, 10) : 0; }
export function parseNum(s) { const v = parseFloat(String(s ?? '').replace(/\s/g, '').replace(',', '.')); return isNaN(v) ? 0 : v; }

const pad2 = n => String(n).padStart(2, '0');
export function d(v) { return v instanceof Date ? v : new Date(v); }
export function ymd(v = new Date()) { v = d(v); return `${v.getFullYear()}-${pad2(v.getMonth() + 1)}-${pad2(v.getDate())}`; }
export function ym(v = new Date()) { v = d(v); return `${v.getFullYear()}-${pad2(v.getMonth() + 1)}`; }
export function hm(v) { v = d(v); return `${pad2(v.getHours())}:${pad2(v.getMinutes())}`; }
export function dm(v) { v = d(v); return `${pad2(v.getDate())}/${pad2(v.getMonth() + 1)}`; }
export function dmy(v) { v = d(v); return `${pad2(v.getDate())}/${pad2(v.getMonth() + 1)}/${v.getFullYear()}`; }
export function dayName(v) { return ['CN', 'Thứ 2', 'Thứ 3', 'Thứ 4', 'Thứ 5', 'Thứ 6', 'Thứ 7'][d(v).getDay()]; }
export function addDays(v, n) { const x = new Date(d(v)); x.setDate(x.getDate() + n); return x; }
export function localInput(v) { v = d(v); return `${ymd(v)}T${hm(v)}`; }

export async function api(path, opts = {}) {
  const o = { method: opts.method || (opts.body !== undefined ? 'POST' : 'GET'), headers: {}, credentials: 'same-origin' };
  if (opts.body instanceof FormData) o.body = opts.body;
  else if (opts.body !== undefined) { o.headers['Content-Type'] = 'application/json'; o.body = JSON.stringify(opts.body); }
  let res;
  try { res = await fetch(path, o); }
  catch { throw new Error('Mất kết nối tới máy chủ. Kiểm tra phần mềm trên máy quầy còn chạy không.'); }
  if (res.status === 401 && !opts.allow401) { location.hash = '#/login'; throw new Error('Phiên đăng nhập đã hết, vui lòng đăng nhập lại'); }
  const ct = res.headers.get('content-type') || '';
  const data = ct.includes('json') ? await res.json() : await res.text();
  if (!res.ok) { const e = new Error((data && data.error) || `Lỗi ${res.status}`); e.status = res.status; throw e; }
  return data;
}

let toastTimer;
export function toast(msg, err = false) {
  let t = document.querySelector('.toast');
  if (!t) { t = document.createElement('div'); t.className = 'toast'; t.setAttribute('role', 'status'); document.body.appendChild(t); }
  t.textContent = msg; t.className = 'toast' + (err ? ' err' : ''); t.hidden = false;
  clearTimeout(toastTimer); toastTimer = setTimeout(() => t.remove(), err ? 5000 : 2600);
}
export function fail(e) { console.error(e); toast(e.message || String(e), true); }

/** Gắn xử lý click cho các phần tử [data-act] trong el */
export function actions(el, handlers) {
  el.addEventListener('click', async ev => {
    const b = ev.target.closest('[data-act]');
    if (!b || !el.contains(b)) return;
    const fn = handlers[b.dataset.act];
    if (!fn) return;
    ev.preventDefault();
    if (b.dataset.busy) return;
    b.dataset.busy = '1';
    try { await fn(b, ev); } catch (e) { fail(e); } finally { delete b.dataset.busy; }
  });
}

/** Hộp thoại. build(box, close) trả về Promise kết quả khi close(value) */
export function modal(html, { wide = false, onOpen } = {}) {
  return new Promise(resolve => {
    const bg = document.createElement('div');
    bg.className = 'modal-bg';
    bg.innerHTML = `<div class="modal${wide ? ' wide' : ''}" role="dialog" aria-modal="true">${html}</div>`;
    document.body.appendChild(bg);
    const box = bg.firstElementChild;
    const close = v => { bg.remove(); document.removeEventListener('keydown', key); resolve(v); };
    const key = e => { if (e.key === 'Escape') close(null); };
    document.addEventListener('keydown', key);
    bg.addEventListener('mousedown', e => { if (e.target === bg) close(null); });
    box.querySelectorAll('[data-close]').forEach(b => b.addEventListener('click', () => close(null)));
    if (onOpen) onOpen(box, close);
    const f = box.querySelector('[autofocus]') || box.querySelector('input,select,textarea');
    if (f) setTimeout(() => f.focus(), 30);
  });
}
export const mhead = (title) => `<div class="mh"><h2>${esc(title)}</h2><button class="x" data-close aria-label="Đóng">×</button></div>`;

export async function confirmBox(text, okText = 'Đồng ý', danger = false) {
  return modal(`${mhead('Xác nhận')}<p style="margin:0">${esc(text)}</p><div class="mf"><button class="btn" data-close>Không</button><button class="btn ${danger ? 'danger fill' : 'primary'}" id="ok">${esc(okText)}</button></div>`,
    { onOpen: (b, close) => b.querySelector('#ok').onclick = () => close(true) });
}
export async function promptBox(title, label, value = '', type = 'text') {
  return modal(`${mhead(title)}<label class="f">${esc(label)}<input id="v" type="${type}" value="${esc(value)}"></label><div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">OK</button></div>`,
    { onOpen: (b, close) => { const i = b.querySelector('#v'); b.querySelector('#ok').onclick = () => close(i.value); i.onkeydown = e => { if (e.key === 'Enter') close(i.value); }; } });
}

export function openPrint(url) {
  if (!url) return;
  const w = window.open(url, '_blank', 'width=420,height=720');
  if (!w) toast('Trình duyệt chặn cửa sổ in – cho phép pop-up cho trang này', true);
}

/** Xuất Excel từ dữ liệu bảng */
export async function exportXlsx(title, sheets) {
  const res = await fetch('/api/export', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ title, sheets }) });
  if (!res.ok) throw new Error('Không xuất được Excel');
  const blob = await res.blob();
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = (res.headers.get('content-disposition')?.match(/filename=([^;]+)/)?.[1] || 'bao-cao.xlsx').replace(/"/g, '');
  document.body.appendChild(a); a.click(); a.remove();
  setTimeout(() => URL.revokeObjectURL(a.href), 2000);
}

export function tabs(list, active, attr = 'tab') {
  return `<div class="tabs" role="tablist">${list.map(([k, l]) => `<button role="tab" aria-selected="${k === active}" class="${k === active ? 'on' : ''}" data-act="${attr}" data-k="${esc(k)}">${esc(l)}</button>`).join('')}</div>`;
}

export function badge(text, cls) { return `<span class="badge ${cls}">${esc(text)}</span>`; }

export function beep() {
  try {
    const ctx = new (window.AudioContext || window.webkitAudioContext)();
    [0, 0.25].forEach(t => {
      const o = ctx.createOscillator(), g = ctx.createGain();
      o.frequency.value = 880; o.connect(g); g.connect(ctx.destination);
      g.gain.setValueAtTime(0.25, ctx.currentTime + t); g.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + t + 0.2);
      o.start(ctx.currentTime + t); o.stop(ctx.currentTime + t + 0.22);
    });
  } catch { }
}

export const lsGet = (k, def) => { try { const v = localStorage.getItem(k); return v == null ? def : JSON.parse(v); } catch { return def; } };
export const lsSet = (k, v) => { try { localStorage.setItem(k, JSON.stringify(v)); } catch { } };

export const STATION = { bar: 'Pha chế', kitchen: 'Bếp' };
export const PAY = { cash: 'Tiền mặt', transfer: 'Chuyển khoản', card: 'Thẻ' };
export const REASONS = ['Khách đổi ý', 'Hết món / hết nguyên liệu', 'Nhập nhầm', 'Món làm hỏng / khách phàn nàn', 'Khách đợi lâu', 'Khác'];
