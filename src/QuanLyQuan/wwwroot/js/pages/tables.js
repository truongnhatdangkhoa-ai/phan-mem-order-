import { api, esc, money, hm, actions, toast, fail, lsGet, lsSet, beep, openPrint, modal, mhead, can, P } from '../core.js';

export async function render(el) {
  let area = lsGet('qlq_area', null);
  let data = null, phone = { orders: [], calls: [] };
  let seen = new Set(lsGet('qlq_seen_phone', []));
  let first = true;

  el.innerHTML = `
  <div class="split">
    <div class="grow col">
      <div class="row wrap">
        <h1>Sơ đồ bàn</h1>
        <div id="areas"></div>
        <div class="legend ml-auto" id="legend"></div>
      </div>
      <div id="map"></div>
    </div>
    <aside class="side" aria-label="Order từ điện thoại" id="phone"></aside>
  </div>`;

  function drawMap() {
    if (!data) return;
    if (area == null || (area !== 'take' && !data.areas.some(a => a.id === area))) area = data.areas[0]?.id ?? 'take';
    const tabs = [...data.areas.map(a => [a.id, a.name]), ['take', `Mang về${data.takeaway.length ? ` (${data.takeaway.length})` : ''}`]];
    el.querySelector('#areas').innerHTML = `<div class="tabs">${tabs.map(([k, l]) => `<button class="${k === area ? 'on' : ''}" data-act="area" data-k="${k}">${esc(l)}</button>`).join('')}</div>`;
    const cnt = s => data.tables.filter(t => t.status === s).length;
    el.querySelector('#legend').innerHTML = `
      <span><i style="background:#fff;border:1px solid #B5B2A8"></i>Trống (${cnt('free')})</span>
      <span><i style="background:#EAF0FA;border:2px dashed #2F5DA8"></i>Đặt trước (${cnt('res')})</span>
      <span><i style="background:#1E6B52"></i>Có khách (${cnt('busy')})</span>
      <span><i style="background:#F2B84B"></i>Chờ tính tiền (${cnt('pay')})</span>`;
    const map = el.querySelector('#map');
    if (area === 'take') {
      map.innerHTML = `<div class="tmap">
        <button class="tcard" data-act="newtake" style="border:2px dashed #B5B2A8;align-items:center;justify-content:center"><span class="nm">+ Đơn mang về</span></button>
        ${data.takeaway.map(o => `<button class="tcard ${o.printRequested ? 'pay' : 'busy'}" data-act="open" data-order="${o.orderId}">
          <span class="nm">${esc(o.tableName)}</span><span class="inf">${o.itemCount} món · ${o.minutes} phút</span><span class="tot">${money(o.total)}</span></button>`).join('')}
      </div>`;
      return;
    }
    const ts = data.tables.filter(t => t.areaId === area);
    map.innerHTML = ts.length ? `<div class="tmap">${ts.map(t => {
      const o = t.order, r = t.reservation;
      const label = { free: 'Trống', busy: 'Có khách', pay: 'Chờ tính tiền', res: 'Đặt trước' }[t.status];
      let info = `${t.seats} chỗ`;
      if (o) info = `${o.guests ? o.guests + ' khách · ' : ''}${fmtMin(o.minutes)}${o.unsent ? ` · <b>${o.unsent} món chưa gửi</b>` : ''}`;
      else if (r) info = `${hm(r.time)} · ${esc(r.name)} · ${r.people} người`;
      return `<button class="tcard ${t.status}" data-act="table" data-id="${t.id}">
        <span class="row between"><span class="nm">${esc(t.name)}</span><span class="badge ${t.status === 'busy' ? '' : t.status === 'res' ? 'blue' : t.status === 'pay' ? 'dark' : 'gray'}" style="${t.status === 'busy' ? 'background:#fff;color:#154D3B' : ''}">${label}</span></span>
        <span class="inf">${info}</span>
        <span class="tot">${o ? money(o.total) : ''}</span>
      </button>`;
    }).join('')}</div>` : '<div class="card empty">Khu vực này chưa có bàn. Thêm bàn trong Cài đặt quán.</div>';
  }

  function drawPhone() {
    const pend = phone.orders.filter(o => o.status === 'pending');
    const rest = phone.orders.filter(o => o.status !== 'pending').slice(0, 6);
    const stName = { accepted: 'Đã xác nhận', rejected: 'Đã từ chối', cancelled: 'Khách đã huỷ', done: 'Đã xong' };
    el.querySelector('#phone').innerHTML = `
      <div class="row"><h2>Order từ điện thoại</h2>${pend.length ? `<span class="badge" style="background:#C2410C;color:#fff;margin-left:auto">${pend.length} mới</span>` : ''}</div>
      <p class="sm muted" style="margin:0">Khách quét QR trên bàn và tự gọi món. Xác nhận để gửi xuống bếp.</p>
      ${phone.calls.map(c => `<div class="note warn"><b>${esc(c.tableName)}</b> gọi nhân viên ${hm(c.time)}${c.note ? ' – ' + esc(c.note) : ''}<button class="btn sm ml-auto" data-act="calldone" data-id="${c.id}">Đã xử lý</button></div>`).join('')}
      ${pend.map(o => `<div class="porder">
        <div class="row between b"><span>${esc(o.tableName)}</span><span class="sm" style="color:#9A3412">${ago(o.createdAt)}</span></div>
        <div class="sm" style="line-height:1.6">${o.items.map(i => `${i.qty} × ${esc(i.name)}${i.size ? ' (' + esc(i.size) + ')' : ''}${i.options ? ' – ' + esc(i.options) : ''}${i.note ? ' <i>(' + esc(i.note) + ')</i>' : ''}`).join('<br>')}</div>
        ${o.note ? `<div class="sm">Ghi chú: <i>${esc(o.note)}</i></div>` : ''}
        <div class="row between sm"><span>${o.payPref === 'transfer' ? 'Khách muốn chuyển khoản' : 'Trả tại quầy'}</span><b>${money(o.total)}</b></div>
        ${can(P.Order) ? `<div class="row gap8"><button class="btn primary grow" data-act="accept" data-id="${o.id}">Xác nhận</button><button class="btn" data-act="reject" data-id="${o.id}">Từ chối</button></div>` : ''}
      </div>`).join('')}
      ${!pend.length && !phone.calls.length ? '<div class="sm muted">Chưa có order mới.</div>' : ''}
      ${rest.map(o => `<div class="porder done"><div class="row between"><b>${esc(o.tableName)}</b><span class="sm ${o.status === 'accepted' || o.status === 'done' ? 'green' : 'red'}">${stName[o.status] || o.status}</span></div><div class="xs muted">${o.items.length} món · ${ago(o.createdAt)}${o.reason && o.status !== 'accepted' ? ' · ' + esc(o.reason) : ''}</div></div>`).join('')}
    `;
  }

  async function load() {
    try {
      const [m, p] = await Promise.all([api('/api/tables/map'), api('/api/phone-orders')]);
      data = m; phone = p;
      const newOnes = p.orders.filter(o => o.status === 'pending' && !seen.has(o.id));
      if (newOnes.length && !first) { beep(); toast(`Có ${newOnes.length} order mới từ điện thoại`); }
      newOnes.forEach(o => seen.add(o.id)); lsSet('qlq_seen_phone', [...seen].slice(-200));
      first = false;
      drawMap(); drawPhone();
    } catch (e) { if (e.status !== 401) console.warn(e); }
  }

  actions(el, {
    area: b => { area = b.dataset.k === 'take' ? 'take' : +b.dataset.k; lsSet('qlq_area', area); drawMap(); },
    table: async b => {
      const t = data.tables.find(x => x.id === +b.dataset.id);
      if (t.order) { location.hash = `#/order/${t.order.orderId}`; return; }
      if (!can(P.Order)) { toast('Bạn không có quyền mở bàn', true); return; }
      if (t.reservation) {
        const r = t.reservation;
        const ans = await modal(`${mhead(t.name + ' đã được đặt trước')}
          <p style="margin:0">${hm(r.time)} · <b>${esc(r.name)}</b> · ${r.people} người (${r.code})</p>
          <div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn" id="other">Khách khác ngồi</button><button class="btn primary" id="arr">Khách đặt đã đến</button></div>`,
          { onOpen: (bx, close) => { bx.querySelector('#arr').onclick = () => close('arr'); bx.querySelector('#other').onclick = () => close('other'); } });
        if (!ans) return;
        if (ans === 'arr') { const x = await api(`/api/reservations/${r.id}/arrive`, { body: {} }); location.hash = `#/order/${x.orderId}`; return; }
      }
      const o = await api('/api/orders/open', { body: { tableId: t.id, guests: 0 } });
      location.hash = `#/order/${o.id}`;
    },
    open: b => { location.hash = `#/order/${b.dataset.order}`; },
    newtake: async () => { const o = await api('/api/orders/open', { body: { tableId: null, guests: 0 } }); location.hash = `#/order/${o.id}`; },
    accept: async b => {
      const r = await api(`/api/phone-orders/${b.dataset.id}/accept`, { body: {} });
      toast('Đã xác nhận, đang in phiếu bếp');
      openPrint(r.printUrl);
      load();
    },
    reject: async b => {
      const reason = await modal(`${mhead('Từ chối order')}
        <div class="choice" id="c">${['Hết món', 'Quán sắp đóng cửa', 'Gọi nhầm bàn', 'Khác'].map(x => `<button data-v="${x}">${x}</button>`).join('')}</div>
        <div class="mf"><button class="btn" data-close>Quay lại</button></div>`,
        { onOpen: (bx, close) => bx.querySelectorAll('#c button').forEach(x => x.onclick = () => close(x.dataset.v)) });
      if (!reason) return;
      await api(`/api/phone-orders/${b.dataset.id}/reject`, { body: { reason } });
      load();
    },
    calldone: async b => { await api(`/api/calls/${b.dataset.id}/done`, { body: {} }); load(); },
  });

  await load();
  const timer = setInterval(load, 4000);
  return () => clearInterval(timer);
}

function fmtMin(m) { return m < 60 ? `${m} phút` : `${Math.floor(m / 60)} giờ ${m % 60}`; }
function ago(t) {
  const m = Math.round((Date.now() - new Date(t)) / 60000);
  return m < 1 ? 'vừa xong' : m < 60 ? `${m} phút` : hm(t);
}
