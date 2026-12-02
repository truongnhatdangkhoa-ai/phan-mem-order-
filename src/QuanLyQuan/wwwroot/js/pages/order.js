import { api, esc, money, num, qty, hm, actions, toast, fail, modal, mhead, openPrint, can, P, parseMoney, REASONS, STATION, lsGet, lsSet, confirmBox } from '../core.js';

let menuCache = null;
export const norm = s => String(s || '').toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd');

export async function render(el, { id }) {
  if (!id) { location.hash = '#/tables'; return; }
  let order = null;
  let cat = lsGet('qlq_cat', 0);
  let search = '';
  let payMethod = 'cash';
  menuCache = await api('/api/menu');
  const menu = menuCache;

  el.innerHTML = `
  <div class="order-layout">
    <div class="menu-col">
      <div class="row">
        <a class="btn" href="#/tables" aria-label="Về sơ đồ bàn">← Sơ đồ bàn</a>
        <label class="grow" style="position:relative">
          <span class="hidden">Tìm món</span>
          <input id="q" type="text" placeholder="Tìm món (gõ tên hoặc mã, ví dụ: cfsd)" autocomplete="off">
        </label>
      </div>
      <div class="pills" id="cats" role="tablist" aria-label="Nhóm món"></div>
      <div class="mgrid" id="grid"></div>
    </div>
    <aside class="bill" id="bill" aria-label="Hoá đơn"></aside>
  </div>`;

  const q = el.querySelector('#q');
  q.addEventListener('input', () => { search = q.value; drawGrid(); });
  q.addEventListener('keydown', e => {
    if (e.key === 'Enter') { const first = el.querySelector('#grid .mitem:not(.out)'); if (first) first.click(); }
  });

  function drawCats() {
    el.querySelector('#cats').innerHTML = [[0, 'Tất cả'], ...menu.categories.map(c => [c.id, c.name])]
      .map(([k, l]) => `<button class="pill ${k === cat ? 'on' : ''}" role="tab" aria-selected="${k === cat}" data-act="cat" data-k="${k}">${esc(l)}</button>`).join('');
  }
  function drawGrid() {
    const s = norm(search.trim());
    let items = menu.items;
    if (s) items = items.filter(i => norm(i.name).includes(s) || norm(i.code).startsWith(s));
    else if (cat) items = items.filter(i => i.categoryId === cat);
    el.querySelector('#grid').innerHTML = items.map(i => `
      <button class="mitem ${i.outOfStock ? 'out' : ''}" data-act="pick" data-id="${i.id}" ${i.outOfStock ? 'aria-disabled="true"' : ''}>
        <span class="code">${esc(i.code)}${i.outOfStock ? ' · HẾT' : ''}</span>
        <span class="nm">${esc(i.name)}</span>
        <span class="pr">${money(i.price)}</span>
      </button>`).join('') || '<div class="empty">Không tìm thấy món</div>';
  }

  function drawBill() {
    const o = order;
    const closed = o.status !== 'open';
    const unsent = o.items.filter(i => i.status === 'new').length;
    const lines = o.items.map(i => `
      <div class="bline">
        <div class="grow">
          <div class="nm">${esc(i.name)}${i.sizeName ? ` <span class="sub">(${esc(i.sizeName)})</span>` : ''}</div>
          <div class="sub">${[i.options, i.note && `“${i.note}”`].filter(Boolean).map(esc).join(' · ')}</div>
          <div class="sub">${i.status === 'new' ? '<span class="badge gray">Chưa gửi</span>' : `<span class="badge warn">Đã gửi ${STATION[i.station] || ''}</span>`}${i.source === 'qr' ? ' <span class="badge blue">QR</span>' : ''}</div>
        </div>
        ${closed ? `<span>${qty(i.qty)}</span>` : `<div class="qty">
          <button data-act="minus" data-id="${i.id}" aria-label="Bớt ${esc(i.name)}">−</button><span>${qty(i.qty)}</span><button data-act="plus" data-id="${i.id}" aria-label="Thêm ${esc(i.name)}">+</button>
        </div>`}
        <span class="r" style="width:84px;font-weight:600">${num(i.amount)}</span>
        ${!closed && i.status === 'new' ? `<button class="btn ghost sm" data-act="note" data-id="${i.id}" aria-label="Ghi chú">✎</button>` : ''}
      </div>`).join('');
    el.querySelector('#bill').innerHTML = `
      <div class="hd">
        <div class="row">
          <div class="col" style="gap:2px">
            <span style="font-size:21px;font-weight:700">${esc(o.tableName)}</span>
            <span class="sm muted">${esc(o.code)} · vào ${hm(o.openedAt)}${o.guests ? ` · ${o.guests} khách` : ''}${o.status !== 'open' ? ` · <b>${o.status === 'paid' ? 'ĐÃ THANH TOÁN' : 'ĐÃ HUỶ'}</b>` : ''}</span>
          </div>
        </div>
        ${closed ? '' : `<div class="row wrap gap8 mt8">
          <button class="btn sm" data-act="info">Số khách / ghi chú</button>
          <button class="btn sm" data-act="move">Chuyển / gộp bàn</button>
          <button class="btn sm" data-act="split">Tách món</button>
          <button class="btn sm danger" data-act="cancel">Huỷ</button>
        </div>`}
        ${o.note ? `<div class="sm mt8">Ghi chú: <i>${esc(o.note)}</i></div>` : ''}
      </div>
      <div class="lines">${lines || '<div class="empty">Chọn món bên trái để thêm vào hoá đơn</div>'}</div>
      <div class="ft">
        <div class="sumrow"><span>Tạm tính (${qty(o.itemCount)} món)</span><span>${money(o.subtotal)}</span></div>
        <div class="sumrow"><span>${closed ? 'Giảm giá' : '<a href="#" data-act="discount">Giảm giá</a>'}${o.member ? ' (thẻ thành viên ' + o.discountPct + '%)' : o.discountPct ? ` (${o.discountPct}%)` : ''}</span><span>${o.discount ? '−' + money(o.discount) : '0đ'}</span></div>
        ${o.serviceFee ? `<div class="sumrow"><span>Phí dịch vụ (${o.settings.servicePct}%)</span><span>${money(o.serviceFee)}</span></div>` : ''}
        ${o.vat ? `<div class="sumrow"><span>VAT (${o.settings.vatPct}%)</span><span>${money(o.vat)}</span></div>` : ''}
        ${o.rounding ? `<div class="sumrow"><span>Làm tròn</span><span>${o.rounding > 0 ? '+' : ''}${money(o.rounding)}</span></div>` : ''}
        <div class="total"><span style="font-weight:600">Khách cần trả</span><b>${money(o.total)}</b></div>
        ${closed ? `<div class="row gap8">${o.status === 'paid' ? `<button class="btn grow" data-act="reprint">In lại hoá đơn</button>` : ''}<a class="btn primary grow" href="#/tables">Về sơ đồ bàn</a></div>` : `
        <div class="choice" role="radiogroup" aria-label="Hình thức thanh toán" style="display:grid;grid-template-columns:repeat(3,1fr)">
          ${[['cash', 'Tiền mặt'], ['transfer', 'Chuyển khoản QR'], ['card', 'Thẻ']].map(([k, l]) => `<button role="radio" aria-checked="${k === payMethod}" class="${k === payMethod ? 'on' : ''}" data-act="method" data-k="${k}">${l}</button>`).join('')}
        </div>
        <div class="row gap8">
          <button class="btn outline big grow" data-act="send" ${unsent ? '' : 'disabled'}>Gửi bếp${unsent ? ` (${unsent})` : ''}</button>
          <button class="btn big" data-act="tempbill" title="In phiếu tạm tính">In tạm</button>
        </div>
        ${can(P.Pay) ? `<button class="btn primary big" data-act="pay" ${o.items.length ? '' : 'disabled'}>Thanh toán &amp; in hoá đơn</button>` : ''}`}
      </div>`;
  }

  async function load() {
    order = await api(`/api/orders/${id}`);
    drawBill();
  }

  async function addItem(item) {
    if (item.outOfStock) { toast('Món đang tạm hết', true); return; }
    let body = { menuItemId: item.id, sizeId: item.sizes[0]?.id ?? null, optionIds: [], qty: 1, note: '' };
    if (item.sizes.length > 1 || item.options.length) {
      body = await chooseOptions(item);
      if (!body) return;
    }
    order = await api(`/api/orders/${id}/items`, { body });
    drawBill();
  }

  actions(el, {
    cat: b => { cat = +b.dataset.k; lsSet('qlq_cat', cat); search = ''; q.value = ''; drawCats(); drawGrid(); },
    pick: b => addItem(menu.items.find(i => i.id === +b.dataset.id)),
    plus: async b => {
      const it = order.items.find(i => i.id === +b.dataset.id);
      order = await api(`/api/orders/${id}/items/${it.id}`, { method: 'PUT', body: { qty: it.qty + 1 } });
      drawBill();
    },
    minus: async b => {
      const it = order.items.find(i => i.id === +b.dataset.id);
      if (it.status !== 'new') { await cancelDialog([it.id]); return; }
      order = await api(`/api/orders/${id}/items/${it.id}`, { method: 'PUT', body: { qty: it.qty - 1 } });
      drawBill();
    },
    note: async b => {
      const it = order.items.find(i => i.id === +b.dataset.id);
      const v = await modal(`${mhead('Ghi chú món: ' + it.name)}
        <div class="choice" id="qk">${['Ít đường', 'Ít đá', 'Không đá', 'Không hành', 'Không cay', 'Mang về'].map(x => `<button data-v="${x}">${x}</button>`).join('')}</div>
        <label class="f">Ghi chú<input id="v" value="${esc(it.note)}"></label>
        <div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
        { onOpen: (bx, close) => { const i = bx.querySelector('#v'); bx.querySelectorAll('#qk button').forEach(x => x.onclick = () => { i.value = i.value ? i.value + ', ' + x.dataset.v : x.dataset.v; }); bx.querySelector('#ok').onclick = () => close(i.value); i.onkeydown = e => { if (e.key === 'Enter') close(i.value); }; } });
      if (v == null) return;
      order = await api(`/api/orders/${id}/items/${it.id}`, { method: 'PUT', body: { qty: it.qty, note: v } });
      drawBill();
    },
    method: b => { payMethod = b.dataset.k; drawBill(); },
    send: async () => {
      const r = await api(`/api/orders/${id}/send`, { body: {} });
      order = r.order; drawBill(); openPrint(r.printUrl); toast('Đã gửi bếp');
    },
    tempbill: async () => {
      if (order.items.some(i => i.status === 'new') && await confirmBox('Còn món chưa gửi bếp. Gửi bếp luôn rồi in tạm tính?', 'Gửi bếp & in')) {
        const r = await api(`/api/orders/${id}/send`, { body: {} }); openPrint(r.printUrl);
      }
      const r = await api(`/api/orders/${id}/request-bill`, { body: {} });
      openPrint(r.printUrl); await load();
    },
    pay: () => payDialog(),
    reprint: () => openPrint(`/print/invoice/${id}`),
    discount: () => discountDialog(),
    cancel: () => cancelDialog(null),
    info: async () => {
      const r = await modal(`${mhead('Số khách & ghi chú')}
        <label class="f">Số khách<input id="g" type="number" min="0" value="${order.guests}"></label>
        <label class="f">Ghi chú hoá đơn<input id="n" value="${esc(order.note)}"></label>
        <div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
        { onOpen: (bx, close) => bx.querySelector('#ok').onclick = () => close({ guests: +bx.querySelector('#g').value || 0, note: bx.querySelector('#n').value }) });
      if (!r) return;
      order = await api(`/api/orders/${id}/info`, { method: 'PUT', body: r }); drawBill();
    },
    move: () => moveDialog(false),
    split: () => moveDialog(true),
  });

  async function chooseOptions(item) {
    let sizeId = item.sizes[0]?.id ?? null, opts = new Set(), n = 1;
    return modal(`${mhead(item.name)}
      ${item.sizes.length > 1 ? `<div><div class="b sm" style="margin-bottom:6px">Size</div><div class="choice" id="sz">${item.sizes.map(s => `<button data-id="${s.id}">${esc(s.name)}${s.extra ? ' +' + num(s.extra) : ''}</button>`).join('')}</div></div>` : ''}
      ${item.options.length ? `<div><div class="b sm" style="margin-bottom:6px">Tuỳ chọn</div><div class="choice" id="op">${item.options.map(o => `<button data-id="${o.id}">${esc(o.name)}${o.extra ? ' +' + num(o.extra) : ''}</button>`).join('')}</div></div>` : ''}
      <label class="f">Ghi chú<input id="note" placeholder="Ví dụ: ít ngọt, mang về…"></label>
      <div class="row"><span class="b">Số lượng</span><div class="qty ml-auto"><button id="m">−</button><span id="n">1</span><button id="p">+</button></div></div>
      <div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary big" id="ok">Thêm – <span id="pr"></span></button></div>`,
      {
        onOpen: (bx, close) => {
          const draw = () => {
            bx.querySelectorAll('#sz button').forEach(b => b.classList.toggle('on', +b.dataset.id === sizeId));
            bx.querySelectorAll('#op button').forEach(b => b.classList.toggle('on', opts.has(+b.dataset.id)));
            bx.querySelector('#n').textContent = n;
            const price = item.price + (item.sizes.find(s => s.id === sizeId)?.extra || 0) + item.options.filter(o => opts.has(o.id)).reduce((a, o) => a + o.extra, 0);
            bx.querySelector('#pr').textContent = money(price * n);
          };
          bx.querySelectorAll('#sz button').forEach(b => b.onclick = () => { sizeId = +b.dataset.id; draw(); });
          bx.querySelectorAll('#op button').forEach(b => b.onclick = () => { const k = +b.dataset.id; opts.has(k) ? opts.delete(k) : opts.add(k); draw(); });
          bx.querySelector('#m').onclick = () => { n = Math.max(1, n - 1); draw(); };
          bx.querySelector('#p').onclick = () => { n++; draw(); };
          bx.querySelector('#ok').onclick = () => close({ menuItemId: item.id, sizeId, optionIds: [...opts], qty: n, note: bx.querySelector('#note').value });
          draw();
        }
      });
  }

  async function payDialog() {
    if (order.items.some(i => i.status === 'new') && !await confirmBox('Còn món chưa gửi bếp. Vẫn thanh toán (các món này coi như đã phục vụ)?', 'Vẫn thanh toán')) return;
    const total = order.total;
    let qr = null;
    if (payMethod === 'transfer') { try { qr = await api(`/api/orders/${id}/vietqr`); } catch { } }
    const quick = [...new Set([total, Math.ceil(total / 10000) * 10000, Math.ceil(total / 50000) * 50000, Math.ceil(total / 100000) * 100000, Math.ceil(total / 500000) * 500000])].filter(v => v >= total).slice(0, 5);
    const r = await modal(`${mhead('Thanh toán · ' + order.tableName)}
      <div class="total"><span>Khách cần trả</span><b>${money(total)}</b></div>
      <div class="choice" style="display:grid;grid-template-columns:repeat(3,1fr)" id="pm">${[['cash', 'Tiền mặt'], ['transfer', 'Chuyển khoản QR'], ['card', 'Thẻ']].map(([k, l]) => `<button data-k="${k}" class="${k === payMethod ? 'on' : ''}">${l}</button>`).join('')}</div>
      <div id="cash" class="${payMethod === 'cash' ? '' : 'hidden'} col">
        <label class="f">Tiền khách đưa<input id="given" inputmode="numeric" value="${num(total)}"></label>
        <div class="choice">${quick.map(v => `<button data-v="${v}">${num(v)}</button>`).join('')}</div>
        <div class="total"><span>Tiền thối lại</span><b id="chg">0đ</b></div>
      </div>
      <div id="tr" class="${payMethod === 'transfer' ? '' : 'hidden'} c">
        ${qr?.qr ? `<img src="${qr.qr}" alt="Mã QR chuyển khoản" style="width:220px;height:220px;image-rendering:pixelated"><div class="sm">${esc(qr.bankName)} · ${esc(qr.bankAccount)} · ${esc(qr.bankOwner)}</div><div class="sm muted">Khách quét bằng app ngân hàng, số tiền tự điền. Kiểm tra tiền đã vào tài khoản rồi bấm xác nhận.</div>`
        : '<div class="note warn">Chưa cài tài khoản ngân hàng (Cài đặt quán → Thanh toán chuyển khoản) nên chưa hiện được mã QR.</div>'}
      </div>
      <div class="mf"><button class="btn" data-close>Quay lại</button><button class="btn primary big" id="ok">Xác nhận đã thu &amp; in hoá đơn</button></div>`,
      {
        onOpen: (bx, close) => {
          const given = bx.querySelector('#given');
          const upd = () => { const g = parseMoney(given.value); const c = g - total; bx.querySelector('#chg').textContent = c >= 0 ? money(c) : 'Chưa đủ ' + money(-c); };
          given.addEventListener('input', upd);
          bx.querySelectorAll('#cash .choice button').forEach(b => b.onclick = () => { given.value = num(+b.dataset.v); upd(); });
          bx.querySelectorAll('#pm button').forEach(b => b.onclick = async () => {
            payMethod = b.dataset.k;
            close('switch');
          });
          upd();
          bx.querySelector('#ok').onclick = () => close({ method: payMethod, cashGiven: payMethod === 'cash' ? parseMoney(given.value) : 0 });
        }
      });
    if (r === 'switch') { drawBill(); return payDialog(); }
    if (!r) return;
    const res = await api(`/api/orders/${id}/pay`, { body: r });
    openPrint(res.printUrl);
    toast(r.method === 'cash' && res.change > 0 ? `Đã thanh toán · thối lại ${money(res.change)}` : 'Đã thanh toán');
    location.hash = '#/tables';
  }

  async function discountDialog() {
    const st = order.settings;
    const r = await modal(`${mhead('Giảm giá')}
      <label class="chk"><input type="checkbox" id="mem" ${order.member ? 'checked' : ''}>Khách có thẻ thành viên (giảm ${st.memberDiscountPct}%)</label>
      <div class="row"><label class="f grow">Giảm theo %<input id="pct" type="number" min="0" max="100" value="${order.member ? 0 : order.discountPct}"></label>
      <label class="f grow">Giảm số tiền<input id="amt" inputmode="numeric" value="${order.discountAmount ? num(order.discountAmount) : ''}" placeholder="0"></label></div>
      ${can(P.CancelSent) ? '' : '<label class="f">Mã PIN quản lý (bắt buộc khi giảm tuỳ chọn)<input id="pin" type="password" inputmode="numeric"></label>'}
      <div class="mf"><button class="btn" id="clr">Bỏ giảm giá</button><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Áp dụng</button></div>`,
      {
        onOpen: (bx, close) => {
          bx.querySelector('#ok').onclick = () => close({ member: bx.querySelector('#mem').checked, pct: +bx.querySelector('#pct').value || 0, amount: parseMoney(bx.querySelector('#amt').value), approverPin: bx.querySelector('#pin')?.value });
          bx.querySelector('#clr').onclick = () => close({ member: false, pct: 0, amount: 0 });
        }
      });
    if (!r) return;
    if (r.member) r.pct = 0;
    order = await api(`/api/orders/${id}/discount`, { body: r }); drawBill();
  }

  async function cancelDialog(preselect) {
    let all = false;
    const sel = new Map(order.items.map(i => [i.id, preselect ? (preselect.includes(i.id) ? 1 : 0) : 0]));
    const r = await modal(`${mhead('Huỷ món – ' + order.tableName + ' · ' + order.code)}
      <div class="choice" style="display:grid;grid-template-columns:1fr 1fr" id="mode"><button data-k="items" class="on">Huỷ món đã chọn</button><button data-k="all">Huỷ cả hoá đơn</button></div>
      <div class="card flush" style="border:1px solid var(--line)"><table class="t" id="its">
        <thead><tr><th></th><th>Món</th><th>Trạng thái</th><th class="n">Huỷ / có</th><th class="n">Tiền</th></tr></thead>
        <tbody>${order.items.map(i => `<tr data-id="${i.id}"><td><input type="checkbox" aria-label="Chọn ${esc(i.name)}" ${sel.get(i.id) ? 'checked' : ''}></td><td>${esc(i.name)}${i.sizeName ? ' (' + esc(i.sizeName) + ')' : ''}</td>
          <td>${i.status === 'sent' ? '<span class="badge warn">Đã gửi bếp</span>' : '<span class="badge gray">Chưa gửi</span>'}</td>
          <td class="n"><input type="number" min="0" max="${i.qty}" step="1" value="${sel.get(i.id) ? Math.min(1, i.qty) || i.qty : i.qty}" style="width:64px;height:34px"> / ${qty(i.qty)}</td><td class="n">${num(i.unitPrice)}</td></tr>`).join('')}</tbody>
      </table></div>
      <div><div class="b sm" style="margin-bottom:6px">Lý do huỷ (bắt buộc)</div><div class="choice" id="rs">${REASONS.map(x => `<button data-v="${x}">${x}</button>`).join('')}</div></div>
      <label class="f">Ghi chú thêm<input id="note"></label>
      <div id="pinbox" class="note bad hidden col" style="align-items:stretch"><b>Có món đã gửi bếp: cần mã PIN quản lý</b><input id="pin" type="password" inputmode="numeric" placeholder="Mã PIN quản lý"></div>
      <div class="row"><span class="sm">Tổng tiền bị huỷ</span><b class="red" id="amt" style="font-size:20px">0đ</b>
        <div class="ml-auto row gap8"><button class="btn" data-close>Quay lại</button><button class="btn danger fill big" id="ok">Xác nhận huỷ</button></div></div>`,
      {
        wide: true,
        onOpen: (bx, close) => {
          let reason = '';
          const rows = [...bx.querySelectorAll('#its tbody tr')];
          const picked = () => all ? order.items.map(i => ({ itemId: i.id, qty: i.qty, it: i })) :
            rows.filter(tr => tr.querySelector('input[type=checkbox]').checked).map(tr => { const it = order.items.find(i => i.id === +tr.dataset.id); return { itemId: it.id, qty: Math.min(it.qty, +tr.querySelector('input[type=number]').value || 0), it }; }).filter(x => x.qty > 0);
          const upd = () => {
            const p = picked();
            bx.querySelector('#amt').textContent = '−' + money(p.reduce((a, x) => a + x.it.unitPrice * x.qty, 0));
            const needPin = !can(P.CancelSent) && p.some(x => x.it.status === 'sent');
            bx.querySelector('#pinbox').classList.toggle('hidden', !needPin);
            rows.forEach(tr => tr.querySelectorAll('input').forEach(i => i.disabled = all));
          };
          bx.querySelectorAll('#mode button').forEach(b => b.onclick = () => { all = b.dataset.k === 'all'; bx.querySelectorAll('#mode button').forEach(x => x.classList.toggle('on', x === b)); upd(); });
          bx.querySelectorAll('#rs button').forEach(b => b.onclick = () => { reason = b.dataset.v; bx.querySelectorAll('#rs button').forEach(x => x.classList.toggle('on', x === b)); });
          bx.querySelectorAll('#its input').forEach(i => i.addEventListener('input', upd));
          bx.querySelector('#ok').onclick = () => {
            if (!reason) { toast('Chọn lý do huỷ', true); return; }
            const p = picked();
            if (!all && !p.length) { toast('Chọn món cần huỷ', true); return; }
            close({ all, lines: p.map(x => ({ itemId: x.itemId, qty: x.qty })), reason, note: bx.querySelector('#note').value, approverPin: bx.querySelector('#pin').value });
          };
          upd();
        }
      });
    if (!r) return;
    const res = await api(`/api/orders/${id}/cancel`, { body: r });
    if (res.printUrl) openPrint(res.printUrl);
    toast('Đã huỷ');
    if (res.closed) { location.hash = '#/tables'; return; }
    order = res.order; drawBill();
  }

  async function moveDialog(split) {
    const map = await api('/api/tables/map');
    const areas = Object.fromEntries(map.areas.map(a => [a.id, a.name]));
    const choose = map.tables.filter(t => t.id !== order.tableId);
    const r = await modal(`${mhead(split ? 'Tách món sang bàn khác' : 'Chuyển / gộp bàn')}
      ${split ? `<div class="card flush" style="border:1px solid var(--line)"><table class="t" id="its"><thead><tr><th></th><th>Món</th><th class="n">Số lượng tách</th></tr></thead><tbody>
        ${order.items.map(i => `<tr data-id="${i.id}"><td><input type="checkbox" aria-label="Chọn ${esc(i.name)}"></td><td>${esc(i.name)}${i.sizeName ? ' (' + esc(i.sizeName) + ')' : ''}</td><td class="n"><input type="number" min="1" max="${i.qty}" value="${i.qty}" style="width:64px;height:34px"> / ${qty(i.qty)}</td></tr>`).join('')}
      </tbody></table></div>` : '<p class="sm muted" style="margin:0">Chọn bàn trống để chuyển, hoặc bàn đang có khách để <b>gộp</b> hoá đơn.</p>'}
      <div class="tmap" id="tb" style="grid-template-columns:repeat(auto-fill,minmax(120px,1fr))">
        ${split ? `<button class="tcard" data-id="" style="min-height:70px"><span class="nm" style="font-size:15px">Mang về (đơn mới)</span></button>` : ''}
        ${choose.map(t => `<button class="tcard ${t.status}" data-id="${t.id}" style="min-height:70px"><span class="nm" style="font-size:16px">${esc(t.name)}</span><span class="inf">${esc(areas[t.areaId] || '')}${t.order ? ' · ' + money(t.order.total) : ''}</span></button>`).join('')}
      </div>
      <div class="mf"><button class="btn" data-close>Huỷ</button></div>`,
      {
        wide: true,
        onOpen: (bx, close) => bx.querySelectorAll('#tb button').forEach(b => b.onclick = () => {
          const lines = split ? [...bx.querySelectorAll('#its tbody tr')].filter(tr => tr.querySelector('input[type=checkbox]').checked).map(tr => ({ itemId: +tr.dataset.id, qty: +tr.querySelector('input[type=number]').value || 0 })) : null;
          if (split && !lines.length) { toast('Chọn món cần tách', true); return; }
          close({ tableId: b.dataset.id ? +b.dataset.id : null, lines });
        })
      });
    if (!r) return;
    if (split) {
      const res = await api(`/api/orders/${id}/split`, { body: { lines: r.lines, tableId: r.tableId } });
      toast('Đã tách món'); await load().catch(() => { });
      if (order.status !== 'open') location.hash = `#/order/${res.orderId}`;
    } else {
      const res = await api(`/api/orders/${id}/move`, { body: { tableId: r.tableId } });
      toast(res.merged ? 'Đã gộp bàn' : 'Đã chuyển bàn');
      location.hash = `#/order/${res.orderId}`;
      if (res.orderId === +id) await load();
    }
  }

  drawCats(); drawGrid();
  await load();
  if (order.status === 'open') q.focus();
  const t = setInterval(() => { if (!document.querySelector('.modal-bg')) load().catch(() => { }); }, 8000);
  return () => clearInterval(t);
}
