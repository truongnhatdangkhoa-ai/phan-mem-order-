// Trang khách đặt bàn online
const app = document.getElementById('app');
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const pad = n => String(n).padStart(2, '0');
const ymd = d => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const DN = ['CN', 'Thứ 2', 'Thứ 3', 'Thứ 4', 'Thứ 5', 'Thứ 6', 'Thứ 7'];
const ls = { get(k, d) { try { const v = localStorage.getItem(k); return v == null ? d : JSON.parse(v); } catch { return d; } }, set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch { } } };
async function api(path, body) {
  const r = await fetch(path, body === undefined ? {} : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  const d = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error(d.error || 'Có lỗi, vui lòng thử lại');
  return d;
}
function toast(m, err) { const t = document.createElement('div'); t.className = 'toast' + (err ? ' err' : ''); t.textContent = m; document.body.appendChild(t); setTimeout(() => t.remove(), 3200); }

const days = [...Array(10)].map((_, k) => { const d = new Date(); d.setDate(d.getDate() + k); return d; });
let dayIdx = 0, time = null, people = 2, info = null;
const form = ls.get('qlq_bk_form', { name: '', phone: '', note: '' });
let mine = ls.get('qlq_bk_mine', null);

async function loadInfo() {
  info = await api(`/api/booking/info?date=${ymd(days[dayIdx])}`);
  if (time && info.slots.find(s => s.time === time && (s.full || s.past))) time = null;
}

async function draw() {
  if (mine) return drawMine();
  app.innerHTML = `<div class="wrap" style="padding-bottom:20px">
    <header><span class="s">${esc(info.shopName)}</span><span class="t">Đặt bàn trước</span></header>
    ${!info.enabled ? '<div class="empty">Quán đang tạm ngưng nhận đặt bàn online. Vui lòng gọi điện cho quán.</div>' : `
    <div style="padding:16px;display:flex;flex-direction:column;gap:16px">
      <section><div class="b sm" style="margin-bottom:8px">Ngày</div><div class="days">${days.map((d, k) => `<button class="${k === dayIdx ? 'on' : ''}" data-day="${k}"><b>${k === 0 ? 'Hôm nay' : DN[d.getDay()]}</b><span>${pad(d.getDate())}/${pad(d.getMonth() + 1)}</span></button>`).join('')}</div></section>
      <section><div class="b sm" style="margin-bottom:8px">Giờ đến</div><div class="slots">${info.slots.map(s => `<button class="${s.time === time ? 'on' : ''}" data-time="${s.time}" ${s.full || s.past ? 'disabled' : ''}>${s.time}${s.full && !s.past ? ' (kín)' : ''}</button>`).join('')}</div></section>
      <section class="row"><span class="b grow">Số người</span><div class="qty"><button id="m" aria-label="Bớt người">−</button><span id="pp">${people}</span><button class="p" id="p" aria-label="Thêm người">+</button></div></section>
      <label class="field">Họ tên<input id="name" value="${esc(form.name)}" autocomplete="name"></label>
      <label class="field">Số điện thoại<input id="phone" type="tel" value="${esc(form.phone)}" placeholder="Để quán gọi xác nhận" autocomplete="tel"></label>
      <label class="field">Ghi chú<input id="note" value="${esc(form.note)}" placeholder="Ví dụ: sinh nhật, cần ghế trẻ em…"></label>
      <button class="btn primary" id="send">Gửi yêu cầu đặt bàn</button>
      <button class="btn" id="lookup" style="height:44px;font-weight:400">Tôi đã đặt – xem lại / huỷ</button>
    </div>`}</div>`;
  app.querySelectorAll('[data-day]').forEach(b => b.onclick = async () => { dayIdx = +b.dataset.day; await loadInfo(); draw(); });
  app.querySelectorAll('[data-time]').forEach(b => b.onclick = () => { time = b.dataset.time; app.querySelectorAll('[data-time]').forEach(x => x.classList.toggle('on', x === b)); });
  const pp = app.querySelector('#pp');
  if (!pp) return;
  app.querySelector('#m').onclick = () => { people = Math.max(1, people - 1); pp.textContent = people; };
  app.querySelector('#p').onclick = () => { people = Math.min(100, people + 1); pp.textContent = people; };
  app.querySelector('#send').onclick = async e => {
    form.name = app.querySelector('#name').value.trim(); form.phone = app.querySelector('#phone').value.trim(); form.note = app.querySelector('#note').value.trim();
    ls.set('qlq_bk_form', form);
    if (!time) { toast('Chọn giờ đến', true); return; }
    e.target.disabled = true;
    try {
      const r = await api('/api/booking', { date: ymd(days[dayIdx]), time, people, name: form.name, phone: form.phone, note: form.note });
      mine = { code: r.code, phone: form.phone }; ls.set('qlq_bk_mine', mine);
      draw();
    } catch (er) { toast(er.message, true); e.target.disabled = false; }
  };
  app.querySelector('#lookup').onclick = async () => {
    const code = prompt('Nhập mã đặt bàn (ví dụ DB-0012)'); if (!code) return;
    const phone = prompt('Số điện thoại đã dùng khi đặt'); if (!phone) return;
    mine = { code: code.trim().toUpperCase(), phone }; ls.set('qlq_bk_mine', mine); draw();
  };
}

async function drawMine() {
  let r;
  try { r = await api(`/api/booking/${encodeURIComponent(mine.code)}?phone=${encodeURIComponent(mine.phone)}`); }
  catch (e) { toast(e.message, true); mine = null; ls.set('qlq_bk_mine', null); return draw(); }
  const d = new Date(r.time);
  const st = { pending: ['Chờ quán xác nhận', '#9A3412'], confirmed: ['Quán đã xác nhận', '#154D3B'], arrived: ['Đã đến', '#154D3B'], noshow: ['Không đến', '#5C5A54'], cancelled: ['Đã huỷ', '#5C5A54'] }[r.status];
  app.innerHTML = `<div class="wrap"><header><span class="s">${esc(info.shopName)}</span><span class="t">Đặt bàn của bạn</span></header>
    <div style="padding:16px;display:flex;flex-direction:column;gap:16px">
      ${r.status === 'pending' ? '<div class="card" style="align-items:center;text-align:center"><b style="font-size:19px">Đã gửi yêu cầu!</b><span class="sm muted">Quán sẽ xác nhận qua tin nhắn hoặc gọi điện trong ít phút.</span></div>' : ''}
      <div class="card" style="gap:0">
        <div class="line"><span class="grow muted">Mã đặt bàn</span><b>${esc(r.code)}</b></div>
        <div class="line"><span class="grow muted">Thời gian</span><b>${pad(d.getHours())}:${pad(d.getMinutes())} · ${DN[d.getDay()]} ${pad(d.getDate())}/${pad(d.getMonth() + 1)}</b></div>
        <div class="line"><span class="grow muted">Số người</span><b>${r.people} người</b></div>
        <div class="line"><span class="grow muted">Trạng thái</span><b style="color:${st[1]}">${st[0]}</b></div>
      </div>
      <p class="sm muted" style="margin:0">Quán giữ bàn tối đa ${info.holdMinutes} phút sau giờ hẹn. Ghi lại mã đặt bàn để xem lại hoặc huỷ.</p>
      ${['pending', 'confirmed'].includes(r.status) ? '<button class="btn danger" id="cancel">Huỷ đặt bàn</button>' : ''}
      <button class="btn" id="new">Đặt bàn khác</button>
    </div></div>`;
  const c = app.querySelector('#cancel');
  if (c) c.onclick = async () => { if (!confirm('Huỷ lượt đặt bàn này?')) return; try { await api(`/api/booking/${encodeURIComponent(r.code)}/cancel`, { phone: mine.phone }); toast('Đã huỷ'); drawMine(); } catch (e) { toast(e.message, true); } };
  app.querySelector('#new').onclick = () => { mine = null; ls.set('qlq_bk_mine', null); time = null; draw(); };
}

(async () => {
  try { await loadInfo(); draw(); } catch (e) { app.innerHTML = `<div class="empty">${esc(e.message)}</div>`; }
})();
