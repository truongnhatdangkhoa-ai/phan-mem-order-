import { api, esc, money, num, hm, ymd, dmy, actions, tabs, PAY, openPrint, exportXlsx, badge, modal, mhead, qty, can, P } from '../core.js';

export async function render(el, params) {
  let tab = params.tab || 'paid';
  let from = ymd(), to = ymd();
  el.innerHTML = `
  <div class="row wrap"><h1>Hoá đơn</h1><div id="tabs"></div>
    <div class="row gap8 ml-auto"><label class="row gap4 sm">Từ<input type="date" id="f" style="width:150px"></label><label class="row gap4 sm">đến<input type="date" id="t" style="width:150px"></label><button class="btn outline" data-act="xls">Xuất Excel</button></div></div>
  <div id="kpis"></div>
  <div class="card flush tbl-wrap" id="body"></div>`;
  const fi = el.querySelector('#f'), ti = el.querySelector('#t');
  fi.value = from; ti.value = to;
  fi.onchange = () => { from = fi.value; if (to < from) { to = from; ti.value = to; } load(); };
  ti.onchange = () => { to = ti.value; load(); };
  let current = null;

  async function load() {
    el.querySelector('#tabs').innerHTML = tabs([['paid', 'Đã thanh toán'], ['open', 'Đang mở'], ['cancelled', 'Đã huỷ / gộp'], ['cancels', 'Nhật ký huỷ món']], tab);
    const body = el.querySelector('#body'), k = el.querySelector('#kpis');
    k.innerHTML = '';
    if (tab === 'cancels') {
      if (!can(P.ViewReports)) { body.innerHTML = '<div class="empty">Bạn không có quyền xem nhật ký huỷ.</div>'; return; }
      const r = await api(`/api/reports/cancels?from=${from}&to=${to}`);
      current = { title: 'Nhật ký huỷ món', cols: ['Thời gian', 'Bàn / hoá đơn', 'Món bị huỷ', 'Số tiền', 'Lý do', 'Người huỷ', 'Người duyệt', 'Đã gửi bếp', 'Nguồn'], rows: r.list.map(c => [`${hm(c.time)} ${dmy(c.time)}`, `${c.tableName} · ${c.orderCode}`, c.itemsText, c.amount, c.reason + (c.note ? ' – ' + c.note : ''), c.byName, c.approver || '—', c.wasSent, c.source === 'phone' ? 'Điện thoại' : 'Quầy']) };
      k.innerHTML = `<div class="kpis"><div class="kpi"><span class="l">Số lần huỷ</span><span class="v">${r.count}</span></div><div class="kpi"><span class="l">Tiền bị huỷ</span><span class="v">${money(r.amount)}</span></div><div class="kpi"><span class="l">Huỷ món đã gửi bếp</span><span class="v">${r.sentCount}</span></div><div class="kpi"><span class="l">Khách tự huỷ qua điện thoại</span><span class="v">${r.phoneCount}</span></div></div>`;
      body.innerHTML = r.list.length ? `<table class="t"><thead><tr><th>Giờ</th><th>Bàn / hoá đơn</th><th>Món bị huỷ</th><th class="n">Số tiền</th><th>Lý do</th><th>Người huỷ</th><th>Người duyệt</th></tr></thead><tbody>
        ${r.list.map(c => `<tr><td>${hm(c.time)}<div class="xs muted">${dmy(c.time)}</div></td><td>${esc(c.tableName)}<div class="xs muted">${esc(c.orderCode)}</div></td><td>${esc(c.itemsText)} ${c.wasSent ? badge('đã gửi bếp', 'warn') : ''}</td><td class="n b">${num(c.amount)}</td><td>${esc(c.reason)}${c.note ? `<div class="xs muted">${esc(c.note)}</div>` : ''}</td><td>${esc(c.byName)}</td><td>${esc(c.approver) || '—'}</td></tr>`).join('')}
        </tbody></table>` : '<div class="empty">Không có lần huỷ nào trong khoảng ngày này.</div>';
      return;
    }
    const list = await api(tab === 'open' ? '/api/orders?status=open' : `/api/orders?status=${tab}&from=${from}&to=${to}`);
    current = { title: tab === 'paid' ? 'Hoá đơn đã thanh toán' : tab === 'open' ? 'Hoá đơn đang mở' : 'Hoá đơn đã huỷ', cols: ['Số HĐ', 'Bàn', 'Giờ vào', 'Giờ ra', 'Khách', 'Tạm tính', 'Giảm giá', 'Tổng', 'Thanh toán', 'Thu ngân'], rows: list.map(o => [o.code, o.tableName, `${hm(o.openedAt)} ${dmy(o.openedAt)}`, o.closedAt ? hm(o.closedAt) : '', o.guests, o.subtotal, o.discount, o.total, PAY[o.payMethod] || '', o.cashier]) };
    if (tab === 'paid') {
      const sum = list.reduce((a, o) => a + o.total, 0);
      k.innerHTML = `<div class="kpis"><div class="kpi"><span class="l">Số hoá đơn</span><span class="v">${list.length}</span></div><div class="kpi"><span class="l">Tổng thu</span><span class="v">${money(sum)}</span></div>
        ${Object.entries(PAY).map(([m, l]) => `<div class="kpi"><span class="l">${l}</span><span class="v">${money(list.filter(o => o.payMethod === m).reduce((a, o) => a + o.total, 0))}</span></div>`).join('')}</div>`;
    }
    body.innerHTML = list.length ? `<table class="t"><thead><tr><th>Số HĐ</th><th>Bàn</th><th>Giờ</th><th>Khách</th><th class="n">Tổng</th><th>Thanh toán</th><th>Thu ngân / ghi chú</th><th></th></tr></thead><tbody>
      ${list.map(o => `<tr class="click" data-act="view" data-id="${o.id}"><td class="b">${esc(o.code)}</td><td>${esc(o.tableName)}</td><td>${hm(o.openedAt)}${o.closedAt ? ' – ' + hm(o.closedAt) : ''}<div class="xs muted">${dmy(o.openedAt)}</div></td><td>${o.guests || '—'}</td>
        <td class="n b">${tab === 'open' ? '' : num(o.total)}</td><td>${PAY[o.payMethod] || '—'}</td><td class="sm">${esc(o.cashier || o.openedBy)}${o.note ? ` · <i>${esc(o.note)}</i>` : ''}</td>
        <td>${tab === 'paid' ? `<button class="btn sm" data-act="print" data-id="${o.id}">In lại</button>` : tab === 'open' ? `<a class="btn sm" href="#/order/${o.id}">Mở</a>` : ''}</td></tr>`).join('')}
      </tbody></table>` : '<div class="empty">Không có hoá đơn.</div>';
  }

  actions(el, {
    tab: b => { tab = b.dataset.k; load(); },
    print: (b, ev) => { ev.stopPropagation(); openPrint(`/print/invoice/${b.dataset.id}`); },
    view: async b => {
      if (tab === 'open') { location.hash = `#/order/${b.dataset.id}`; return; }
      const o = await api(`/api/orders/${b.dataset.id}`);
      await modal(`${mhead(`Hoá đơn ${o.code} · ${o.tableName}`)}
        <div class="sm muted">Vào ${hm(o.openedAt)} ${dmy(o.openedAt)}${o.closedAt ? ` · Ra ${hm(o.closedAt)}` : ''} · ${esc(o.cashier || o.openedBy)}</div>
        <table class="t"><thead><tr><th>Món</th><th class="n">SL</th><th class="n">Đ.giá</th><th class="n">T.tiền</th></tr></thead><tbody>
        ${o.items.map(i => `<tr><td>${esc(i.name)}${i.sizeName ? ' (' + esc(i.sizeName) + ')' : ''}<div class="xs muted">${esc(i.options)}</div></td><td class="n">${qty(i.qty)}</td><td class="n">${num(i.unitPrice)}</td><td class="n">${num(i.amount)}</td></tr>`).join('')}
        </tbody></table>
        <div class="sumrow"><span>Tạm tính</span><span>${money(o.subtotal)}</span></div>
        ${o.discount ? `<div class="sumrow"><span>Giảm giá</span><span>−${money(o.discount)}</span></div>` : ''}
        <div class="total"><span>Tổng</span><b>${money(o.total)}</b></div>
        <div class="mf">${o.status === 'paid' ? `<button class="btn" id="pr">In lại</button>` : ''}<button class="btn primary" data-close>Đóng</button></div>`,
        { onOpen: bx => { const p = bx.querySelector('#pr'); if (p) p.onclick = () => openPrint(`/print/invoice/${o.id}`); } });
    },
    xls: () => exportXlsx(`${current.title} ${from === to ? from : from + ' den ' + to}`, [{ name: current.title, columns: current.cols, rows: current.rows }]),
  });
  await load();
}
