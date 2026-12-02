import { api, esc, money, num, hm, ymd, dmy, dayName, addDays, actions, toast, modal, mhead, parseMoney, can, P, badge, openPrint } from '../core.js';

const ST = { pending: ['Chờ xác nhận', 'warn'], confirmed: ['Đã xác nhận', 'ok'], arrived: ['Đã đến', 'dark'], noshow: ['Không đến', 'gray'], cancelled: ['Đã huỷ', 'gray'] };

export async function render(el, params) {
  let day = params.date ? new Date(params.date) : new Date();
  let filter = 'all';
  let data = null, selId = null, tables = null;

  el.innerHTML = `
  <div class="row wrap">
    <h1>Đặt bàn</h1>
    <div class="row gap4"><button class="btn sm" data-act="prev" aria-label="Ngày trước">‹</button><input type="date" id="day" style="width:160px"><button class="btn sm" data-act="next" aria-label="Ngày sau">›</button><button class="btn sm" data-act="today">Hôm nay</button></div>
    <div class="row gap8 ml-auto"><button class="btn outline" data-act="link">Link / QR đặt bàn</button>${can(P.Order) ? '<button class="btn primary" data-act="new">+ Đặt bàn cho khách gọi điện</button>' : ''}</div>
  </div>
  <div id="filters"></div>
  <div class="split"><div class="grow card flush tbl-wrap" id="list"></div><aside class="side" id="detail"></aside></div>`;
  const dayInput = el.querySelector('#day');
  dayInput.addEventListener('change', () => { day = new Date(dayInput.value); load(); });

  function draw() {
    dayInput.value = ymd(day);
    const list = data.list;
    const c = s => list.filter(r => s.includes(r.status)).length;
    const fl = [['all', `Tất cả (${list.length})`], ['pending', `Chờ xác nhận (${c(['pending'])})`], ['confirmed', `Đã xác nhận (${c(['confirmed'])})`], ['arrived', `Đã đến (${c(['arrived'])})`], ['closed', `Không đến / huỷ (${c(['noshow', 'cancelled'])})`]];
    el.querySelector('#filters').innerHTML = `<div class="pills">${fl.map(([k, l]) => `<button class="pill ${k === filter ? 'on' : ''}" data-act="filter" data-k="${k}">${l}</button>`).join('')}</div>`;
    const shown = list.filter(r => filter === 'all' || (filter === 'closed' ? ['noshow', 'cancelled'].includes(r.status) : r.status === filter));
    el.querySelector('#list').innerHTML = shown.length ? `<table class="t"><thead><tr><th>Giờ</th><th>Khách</th><th>Số người</th><th>Bàn</th><th>Ghi chú</th><th>Nguồn</th><th>Trạng thái</th></tr></thead><tbody>
      ${shown.map(r => `<tr class="click ${r.id === selId ? 'sel' : ''}" data-act="sel" data-id="${r.id}">
        <td class="b">${hm(r.time)}</td><td><div class="b">${esc(r.name)}</div><div class="xs muted">${esc(r.phone)} · ${esc(r.code)}</div></td>
        <td>${r.people} người</td><td class="${r.tables ? '' : 'red b'}">${r.tables ? esc(r.tables) : 'Chưa gán'}</td><td class="sm">${esc(r.note) || '—'}</td><td class="sm">${esc(r.source)}</td>
        <td>${badge(...ST[r.status])}</td></tr>`).join('')}</tbody></table>` : `<div class="empty">Không có lượt đặt bàn nào ${filter === 'all' ? `ngày ${dmy(day)}` : 'ở mục này'}.</div>`;
    drawDetail();
  }

  async function drawDetail() {
    const box = el.querySelector('#detail');
    const r = data.list.find(x => x.id === selId);
    if (!r) { box.innerHTML = '<div class="muted sm">Chọn một lượt đặt bàn để xem chi tiết, gán bàn và xác nhận.</div>'; return; }
    if (!tables || tables.id !== r.id) tables = { id: r.id, list: await api(`/api/reservations/${r.id}/tables`) };
    const sel = new Set(r.tableIds);
    const open = ['pending', 'confirmed'].includes(r.status);
    box.innerHTML = `
      <div class="col" style="gap:4px"><span class="sm muted">${esc(r.code)} · ${esc(r.source)} · đặt lúc ${hm(r.createdAt)} ${dmy(r.createdAt)}</span>
        <span style="font-size:21px;font-weight:700">${esc(r.name)} · ${r.people} người</span>
        <span>${hm(r.time)} ${dayName(r.time)} ${dmy(r.time)} · ${esc(r.phone)}</span>
        <span>${badge(...ST[r.status])}</span></div>
      ${r.note ? `<div class="note warn">Ghi chú của khách: “${esc(r.note)}”</div>` : ''}
      ${open ? `<div class="b sm">Gán bàn (chọn nhiều bàn để ghép)</div>
      <div id="tb" class="col gap8">
        ${[...new Set(tables.list.map(t => t.area))].map(area => `<div><div class="xs muted b" style="margin-bottom:4px">${esc(area)}</div>
          <div style="display:grid;grid-template-columns:repeat(auto-fill,minmax(78px,1fr));gap:6px">
          ${tables.list.filter(t => t.area === area).map(t => `<button class="btn sm ${sel.has(t.id) ? 'on' : ''}" data-act="tb" data-id="${t.id}" ${t.taken && !sel.has(t.id) ? 'disabled title="Đã có khách đặt gần giờ này"' : ''} style="flex-direction:column;min-height:46px;gap:0;padding:0 4px"><b>${esc(t.name.replace('Bàn ', 'B'))}</b><span class="xs">${t.taken && !sel.has(t.id) ? 'đã đặt' : t.seats + ' chỗ'}</span></button>`).join('')}
          </div></div>`).join('')}
      </div>
      <label class="f">Tiền cọc<input id="dep" inputmode="numeric" value="${r.deposit ? num(r.deposit) : ''}" placeholder="0đ"></label>
      <button class="btn" data-act="save">Lưu bàn & tiền cọc</button>` : `<div class="sm">Bàn: ${esc(r.tables) || '—'}${r.deposit ? ' · Cọc ' + money(r.deposit) : ''}</div>`}
      ${can(P.Order) && open ? `<div class="col gap8" style="margin-top:auto">
        ${r.status === 'pending' ? '<button class="btn primary big" data-act="confirm">Xác nhận & soạn tin nhắn cho khách</button>' : ''}
        <div class="row gap8"><button class="btn outline grow" data-act="arrive">Khách đã đến</button><button class="btn grow" data-act="noshow">Không đến</button></div>
        <button class="btn ghost red" data-act="cancelR">Huỷ đặt bàn</button>
        <button class="btn sm" data-act="edit">Sửa ngày giờ / số người</button></div>` : ''}
      ${r.orderId ? `<a class="btn" href="#/order/${r.orderId}">Xem hoá đơn của bàn</a>` : ''}`;
  }

  async function load() {
    data = await api(`/api/reservations?date=${ymd(day)}`);
    if (!data.list.some(r => r.id === selId)) selId = data.list.find(r => r.status === 'pending')?.id ?? data.list[0]?.id ?? null;
    draw();
  }

  async function setStatus(status) {
    const res = await api(`/api/reservations/${selId}/status`, { body: { status } });
    if (res.message) await showMessage(res.message, res.phone);
    await load();
  }

  actions(el, {
    prev: () => { day = addDays(day, -1); load(); },
    next: () => { day = addDays(day, 1); load(); },
    today: () => { day = new Date(); load(); },
    filter: b => { filter = b.dataset.k; draw(); },
    sel: b => { selId = +b.dataset.id; draw(); },
    tb: b => {
      const r = data.list.find(x => x.id === selId);
      const id = +b.dataset.id;
      r.tableIds = r.tableIds.includes(id) ? r.tableIds.filter(x => x !== id) : [...r.tableIds, id];
      b.classList.toggle('on');
    },
    save: async () => {
      const r = data.list.find(x => x.id === selId);
      await api(`/api/reservations/${r.id}`, { method: 'PUT', body: { tableIds: r.tableIds, deposit: parseMoney(el.querySelector('#dep').value) } });
      toast('Đã lưu'); tables = null; await load();
    },
    confirm: async () => {
      const r = data.list.find(x => x.id === selId);
      if (r.tableIds.length) await api(`/api/reservations/${r.id}`, { method: 'PUT', body: { tableIds: r.tableIds, deposit: parseMoney(el.querySelector('#dep')?.value) } });
      await setStatus('confirmed');
    },
    arrive: async () => {
      const r = data.list.find(x => x.id === selId);
      if (r.tableIds.length) await api(`/api/reservations/${r.id}`, { method: 'PUT', body: { tableIds: r.tableIds } });
      const x = await api(`/api/reservations/${selId}/arrive`, { body: {} });
      location.hash = `#/order/${x.orderId}`;
    },
    noshow: () => setStatus('noshow'),
    cancelR: () => setStatus('cancelled'),
    new: () => editDialog(null),
    edit: () => editDialog(data.list.find(x => x.id === selId)),
    link: async () => {
      const s = await api('/api/settings');
      const url = `${s.baseUrl}/dat-ban`;
      await modal(`${mhead('Link đặt bàn online')}
        <p class="sm" style="margin:0">Gửi link này cho khách hoặc dán lên Facebook / Zalo. Khách phải dùng Wi-Fi của quán (hoặc bạn cấu hình tên miền trong Cài đặt) mới mở được.</p>
        <input readonly value="${esc(url)}" id="u">
        <div class="c"><img src="/api/qr?text=${encodeURIComponent(url)}" alt="QR đặt bàn" style="width:200px;image-rendering:pixelated"></div>
        <div class="mf"><button class="btn" id="cp">Sao chép link</button><button class="btn" id="pr">In mã QR</button><button class="btn primary" data-close>Xong</button></div>`,
        { onOpen: bx => { bx.querySelector('#cp').onclick = () => { bx.querySelector('#u').select(); navigator.clipboard?.writeText(url); toast('Đã sao chép'); }; bx.querySelector('#pr').onclick = () => openPrint('/print/booking-qr'); } });
    },
  });

  async function editDialog(r) {
    const t = r ? new Date(r.time) : new Date(Date.now() + 3600e3);
    const v = await modal(`${mhead(r ? 'Sửa đặt bàn ' + r.code : 'Đặt bàn cho khách gọi điện')}
      <div class="row"><label class="f grow">Ngày<input type="date" id="d" value="${ymd(r ? t : day)}"></label><label class="f grow">Giờ<input type="time" id="t" value="${hm(t)}"></label><label class="f" style="width:110px">Số người<input type="number" id="p" min="1" value="${r?.people || 2}"></label></div>
      <div class="row"><label class="f grow">Tên khách<input id="n" value="${esc(r?.name || '')}"></label><label class="f grow">Số điện thoại<input id="ph" type="tel" value="${esc(r?.phone || '')}"></label></div>
      <label class="f">Ghi chú<input id="no" value="${esc(r?.note || '')}"></label>
      ${r ? '' : `<label class="f">Nguồn<select id="src"><option>Điện thoại</option><option>Zalo</option><option>Facebook</option><option>Khách đến hẹn</option></select></label>`}
      <div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
      { onOpen: (bx, close) => bx.querySelector('#ok').onclick = () => close({ date: bx.querySelector('#d').value, time: bx.querySelector('#t').value, people: +bx.querySelector('#p').value, name: bx.querySelector('#n').value, phone: bx.querySelector('#ph').value, note: bx.querySelector('#no').value, source: bx.querySelector('#src')?.value }) });
    if (!v) return;
    if (r) await api(`/api/reservations/${r.id}`, { method: 'PUT', body: v });
    else { const x = await api('/api/reservations', { body: v }); selId = x.id; }
    day = new Date(v.date); tables = null;
    toast('Đã lưu'); await load();
  }

  await load();
}

async function showMessage(text, phone) {
  await modal(`${mhead('Tin nhắn gửi khách')}
    <p class="sm muted" style="margin:0">Sao chép rồi gửi qua Zalo / SMS cho khách${phone ? ' (' + esc(phone) + ')' : ''}.</p>
    <textarea id="m" rows="4">${esc(text)}</textarea>
    <div class="mf">${phone ? `<a class="btn" href="sms:${esc(phone)}?body=${encodeURIComponent(text)}">Mở SMS</a>` : ''}<button class="btn" id="cp">Sao chép</button><button class="btn primary" data-close>Xong</button></div>`,
    { onOpen: bx => bx.querySelector('#cp').onclick = () => { bx.querySelector('#m').select(); navigator.clipboard?.writeText(text); toast('Đã sao chép'); } });
}
