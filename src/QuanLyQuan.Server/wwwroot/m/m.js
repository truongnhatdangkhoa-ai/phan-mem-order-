// Trang khách gọi món qua QR – không cần cài app
const token = location.pathname.split('/').filter(Boolean)[1] || '';
const app = document.getElementById('app');
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const money = n => Math.round(n || 0).toString().replace(/\B(?=(\d{3})+(?!\d))/g, '.') + 'đ';
const hm = t => { const d = new Date(t); return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`; };
const ls = { get(k, d) { try { const v = localStorage.getItem(k); return v == null ? d : JSON.parse(v); } catch { return d; } }, set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch { } } };

let key = ls.get('qlq_ck', null);
if (!key) { key = Array.from(crypto.getRandomValues(new Uint8Array(12)), b => b.toString(16).padStart(2, '0')).join(''); ls.set('qlq_ck', key); }
const cartKey = 'qlq_cart_' + token;
let cart = ls.get(cartKey, []);
let menu = null, cat = 0, view = 'menu', myOrders = [], pollTimer = null;

async function api(path, body) {
  const r = await fetch(path, body === undefined ? {} : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  const d = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error(d.error || 'Có lỗi, vui lòng thử lại');
  return d;
}
function toast(m, err) { const t = document.createElement('div'); t.className = 'toast' + (err ? ' err' : ''); t.textContent = m; t.setAttribute('role', 'status'); document.body.appendChild(t); setTimeout(() => t.remove(), 3000); }
const saveCart = () => ls.set(cartKey, cart);
const linePrice = l => { const it = menu.items.find(i => i.id === l.menuItemId); if (!it) return 0; return it.price + (it.sizes.find(s => s.id === l.sizeId)?.extra || 0) + it.options.filter(o => l.optionIds.includes(o.id)).reduce((a, o) => a + o.extra, 0); };
const cartCount = () => cart.reduce((a, l) => a + l.qty, 0);
const cartTotal = () => cart.reduce((a, l) => a + linePrice(l) * l.qty, 0);
const sameLine = (a, b) => a.menuItemId === b.menuItemId && a.sizeId === b.sizeId && a.note === b.note && a.optionIds.slice().sort().join() === b.optionIds.slice().sort().join();

async function boot() {
  try { menu = await api('/api/m/' + token); }
  catch (e) { app.innerHTML = `<div class="wrap"><div class="empty"><b>${esc(e.message)}</b></div></div>`; return; }
  document.title = `${menu.shopName} · ${menu.tableName}`;
  cart = cart.filter(l => menu.items.some(i => i.id === l.menuItemId && !i.outOfStock));
  saveCart();
  try { myOrders = await api(`/api/m/${token}/orders?key=${key}`); } catch { }
  if (myOrders.some(o => ['pending', 'accepted'].includes(o.status)) && !cart.length) view = 'status';
  draw();
}

function draw() {
  clearInterval(pollTimer);
  if (view === 'status') return drawStatus();
  if (!menu.enabled) {
    app.innerHTML = `<div class="wrap">${head()}<div class="empty">Quán đang tạm tắt gọi món qua điện thoại.<br>Vui lòng gọi nhân viên.</div><div style="padding:0 14px"><button class="btn dark" style="width:100%" data-a="call">Gọi nhân viên</button></div></div>`;
    bind(); return;
  }
  const cats = menu.categories;
  const items = menu.items.filter(i => !cat || i.categoryId === cat);
  const n = cartCount();
  app.innerHTML = `<div class="wrap">${head()}
    <nav class="cats" aria-label="Nhóm món">${[[0, 'Tất cả'], ...cats.map(c => [c.id, c.name])].map(([k, l]) => `<button class="${k === cat ? 'on' : ''}" data-a="cat" data-k="${k}">${esc(l)}</button>`).join('')}</nav>
    <div class="list">${(cat ? [cats.find(c => c.id === cat)] : cats).map(c => {
      const its = items.filter(i => i.categoryId === c.id);
      if (!its.length) return '';
      return `${cat ? '' : `<div class="sec">${esc(c.name)}</div>`}${its.map(i => {
        const q = cart.filter(l => l.menuItemId === i.id).reduce((a, l) => a + l.qty, 0);
        const simple = i.sizes.length <= 1 && !i.options.length;
        return `<div class="item ${i.outOfStock ? 'out' : ''}">
          ${i.image ? `<img class="img" src="${esc(i.image)}" alt="" loading="lazy">` : '<div class="img" aria-hidden="true"></div>'}
          <div class="grow"><div class="nm">${esc(i.name)}</div><div class="pr">${i.outOfStock ? '<span style="color:#9A3412">Tạm hết</span>' : money(i.price)}</div></div>
          ${i.outOfStock ? '' : q && simple ? `<div class="qty"><button data-a="dec" data-id="${i.id}" aria-label="Bớt">−</button><span>${q}</span><button class="p" data-a="pick" data-id="${i.id}" aria-label="Thêm">+</button></div>`
          : `<button class="add" data-a="pick" data-id="${i.id}" aria-label="Thêm ${esc(i.name)}">${q ? q : '+'}</button>`}
        </div>`;
      }).join('')}`;
    }).join('')}</div>
    <div class="bar"><div class="in">
      ${myOrders.length ? '<button class="sbtn" data-a="status">Đơn đã gửi</button>' : ''}
      ${n ? `<button class="cartbtn" data-a="cart"><span class="n">${n}</span><span>Xem giỏ món</span><span class="sum">${money(cartTotal())}</span></button>` : `<button class="sbtn grow" data-a="call">Gọi nhân viên</button>`}
    </div></div></div>`;
  bind();
}
const head = () => `<header><span class="s">Chào mừng đến</span><span class="t">${esc(menu.shopName)}</span><span class="tb">Bạn đang ngồi ${esc(menu.tableName)}</span></header>`;

function sheet(html, onOpen) {
  const bg = document.createElement('div'); bg.className = 'sheet-bg';
  bg.innerHTML = `<div class="sheet" role="dialog" aria-modal="true">${html}</div>`;
  document.body.appendChild(bg);
  const close = () => bg.remove();
  bg.addEventListener('click', e => { if (e.target === bg) close(); });
  bg.querySelectorAll('[data-close]').forEach(b => b.onclick = close);
  onOpen?.(bg.firstElementChild, close);
}

function pick(item) {
  const simple = item.sizes.length <= 1 && !item.options.length;
  if (simple) { addLine({ menuItemId: item.id, sizeId: item.sizes[0]?.id ?? null, optionIds: [], qty: 1, note: '' }); draw(); return; }
  let sizeId = item.sizes[0]?.id ?? null; const opts = new Set(); let n = 1;
  sheet(`<h2>${esc(item.name)}</h2>
    ${item.sizes.length > 1 ? `<div><div class="b sm" style="margin-bottom:8px">Chọn size</div><div class="choice" id="sz">${item.sizes.map(s => `<button data-id="${s.id}">${esc(s.name)}${s.extra ? ' +' + money(s.extra) : ''}</button>`).join('')}</div></div>` : ''}
    ${item.options.length ? `<div><div class="b sm" style="margin-bottom:8px">Tuỳ chọn</div><div class="choice" id="op">${item.options.map(o => `<button data-id="${o.id}">${esc(o.name)}${o.extra ? ' +' + money(o.extra) : ''}</button>`).join('')}</div></div>` : ''}
    <label class="field">Ghi chú cho món<input id="note" placeholder="Ví dụ: ít ngọt" maxlength="120"></label>
    <div class="row"><span class="b grow">Số lượng</span><div class="qty"><button id="m" aria-label="Bớt">−</button><span id="n">1</span><button class="p" id="p" aria-label="Thêm">+</button></div></div>
    <button class="btn primary" id="ok">Thêm vào giỏ · <span id="pr"></span></button>`, (s, close) => {
    const upd = () => {
      s.querySelectorAll('#sz button').forEach(b => b.classList.toggle('on', +b.dataset.id === sizeId));
      s.querySelectorAll('#op button').forEach(b => b.classList.toggle('on', opts.has(+b.dataset.id)));
      s.querySelector('#n').textContent = n;
      s.querySelector('#pr').textContent = money(linePrice({ menuItemId: item.id, sizeId, optionIds: [...opts] }) * n);
    };
    s.querySelectorAll('#sz button').forEach(b => b.onclick = () => { sizeId = +b.dataset.id; upd(); });
    s.querySelectorAll('#op button').forEach(b => b.onclick = () => { const k = +b.dataset.id; opts.has(k) ? opts.delete(k) : opts.add(k); upd(); });
    s.querySelector('#m').onclick = () => { n = Math.max(1, n - 1); upd(); };
    s.querySelector('#p').onclick = () => { n = Math.min(50, n + 1); upd(); };
    s.querySelector('#ok').onclick = () => { addLine({ menuItemId: item.id, sizeId, optionIds: [...opts], qty: n, note: s.querySelector('#note').value.trim() }); close(); draw(); };
    upd();
  });
}
function addLine(l) { const e = cart.find(x => sameLine(x, l)); if (e) e.qty = Math.min(50, e.qty + l.qty); else cart.push(l); saveCart(); }

function cartSheet() {
  let pay = 'counter';
  const render = (s, close) => {
    if (!cart.length) { close(); draw(); return; }
    s.innerHTML = `<div class="row"><h2 class="grow">Giỏ món của bạn</h2><button class="btn" data-close style="height:40px">Đóng</button></div>
      <div class="sm muted">${esc(menu.tableName)}</div>
      <div class="card" style="padding:4px 14px;background:#FAFAF7">${cart.map((l, k) => {
        const it = menu.items.find(i => i.id === l.menuItemId);
        const extra = [it.sizes.find(x => x.id === l.sizeId && it.sizes.length > 1)?.name, ...it.options.filter(o => l.optionIds.includes(o.id)).map(o => o.name), l.note && `“${l.note}”`].filter(Boolean).join(' · ');
        return `<div class="line"><div class="grow"><div class="b">${esc(it.name)}</div>${extra ? `<div class="sm muted">${esc(extra)}</div>` : ''}<div class="sm">${money(linePrice(l) * l.qty)}</div></div>
          <div class="qty"><button data-k="${k}" data-d="-1" aria-label="Bớt">−</button><span>${l.qty}</span><button class="p" data-k="${k}" data-d="1" aria-label="Thêm">+</button></div></div>`;
      }).join('')}</div>
      <label class="field">Ghi chú cho quán<textarea id="note" rows="2" maxlength="300" placeholder="Ví dụ: mang nước trước, không cay…">${esc(ls.get('qlq_note_' + token, ''))}</textarea></label>
      <div class="card" style="background:#FAFAF7"><div class="b sm">Thanh toán</div>
        <label class="r"><input type="radio" name="pay" value="counter" ${pay === 'counter' ? 'checked' : ''}>Thanh toán tại quầy / khi về</label>
        ${menu.hasBank ? `<label class="r"><input type="radio" name="pay" value="transfer" ${pay === 'transfer' ? 'checked' : ''}>Chuyển khoản (hiện mã QR ngân hàng)</label>` : ''}</div>
      <div class="note">Không cần cài app. Order sẽ được gửi thẳng tới thu ngân và bếp.</div>
      <div class="row"><span class="grow">Tổng cộng</span><b style="font-size:22px">${money(cartTotal())}</b></div>
      <button class="btn primary" id="send">Gửi order</button>`;
    s.querySelectorAll('[data-close]').forEach(b => b.onclick = () => { close(); draw(); });
    s.querySelectorAll('[data-k]').forEach(b => b.onclick = () => { const l = cart[+b.dataset.k]; l.qty += +b.dataset.d; if (l.qty <= 0) cart.splice(+b.dataset.k, 1); saveCart(); render(s, close); });
    s.querySelectorAll('input[name=pay]').forEach(r => r.onchange = () => pay = r.value);
    s.querySelector('#note').oninput = e => ls.set('qlq_note_' + token, e.target.value);
    s.querySelector('#send').onclick = async e => {
      e.target.disabled = true; e.target.textContent = 'Đang gửi…';
      try {
        await api(`/api/m/${token}/orders`, { items: cart, note: s.querySelector('#note').value, payPref: pay, clientKey: key });
        cart = []; saveCart(); ls.set('qlq_note_' + token, '');
        close(); toast('Đã gửi order!'); view = 'status'; myOrders = await api(`/api/m/${token}/orders?key=${key}`); draw();
      } catch (er) { toast(er.message, true); e.target.disabled = false; e.target.textContent = 'Gửi order'; }
    };
  };
  sheet('', (s, close) => render(s, close));
}

function drawStatus() {
  const ST = { pending: 0, accepted: 1, done: 2 };
  app.innerHTML = `<div class="wrap"><header><span class="s">${esc(menu.shopName)} · ${esc(menu.tableName)}</span><span class="t">Đơn của bạn</span></header>
    <div style="padding:14px;display:flex;flex-direction:column;gap:14px">
    ${myOrders.map(o => {
      if (o.status === 'cancelled' || o.status === 'rejected') return `<div class="card"><div class="row"><b class="grow">${o.status === 'cancelled' ? 'Đã huỷ đơn' : 'Quán từ chối đơn'}</b><span class="sm muted">${esc(o.code)} · ${hm(o.createdAt)}</span></div>
        <div class="sm">${o.items.map(i => `${i.qty} × ${esc(i.name)}`).join(', ')}</div>${o.reason ? `<div class="sm muted">Lý do: ${esc(o.reason)}</div>` : ''}</div>`;
      const cur = ST[o.status] ?? 0;
      return `<div class="card">
        <div class="row sm muted"><span class="grow">Mã đơn: ${esc(o.code)}</span><span>Gửi lúc ${hm(o.createdAt)}</span></div>
        <ol class="steps" aria-label="Tiến trình đơn">${['Chờ xác nhận', 'Đang làm', 'Đã phục vụ'].map((l, i) => `<li class="${i <= cur ? 'on' : ''} ${i === cur ? 'cur' : ''}"><i></i>${l}</li>`).join('')}</ol>
        <div class="b">${['Đang chờ quán xác nhận…', 'Quán đang chuẩn bị món của bạn', 'Đã xong – chúc bạn ngon miệng!'][cur]}</div>
        <div>${o.items.map(i => `<div class="line"><b style="width:30px">${i.qty}×</b><span class="grow">${esc(i.name)}${i.size ? ' (' + esc(i.size) + ')' : ''}${i.options ? `<div class="sm muted">${esc(i.options)}</div>` : ''}${i.note ? `<div class="sm muted">“${esc(i.note)}”</div>` : ''}</span><span>${money(i.price * i.qty)}</span></div>`).join('')}
          <div class="line b"><span class="grow">Tổng</span><span>${money(o.total)}</span></div></div>
        ${o.qr ? `<div style="text-align:center"><img src="${o.qr}" alt="Mã QR chuyển khoản" style="width:220px;height:220px;image-rendering:pixelated"><div class="sm">${esc(o.bank?.bankName || '')} · ${esc(o.bank?.bankAccount || '')}<br>${esc(o.bank?.bankOwner || '')}</div><div class="sm muted">Quét bằng app ngân hàng – số tiền tự điền</div></div>` : ''}
        ${o.canCancel ? `<div class="sm muted">Bạn có thể huỷ khi quán chưa xác nhận đơn.</div><button class="btn danger" data-a="cancel" data-code="${esc(o.code)}">Huỷ đơn</button>` : o.status === 'accepted' ? '<div class="sm muted">Quán đã bắt đầu làm món nên không tự huỷ được. Cần đổi hoặc huỷ món, vui lòng gọi nhân viên.</div>' : ''}
      </div>`;
    }).join('') || '<div class="empty">Chưa có đơn nào</div>'}
    </div>
    <div class="bar"><div class="in"><button class="sbtn" data-a="call">Gọi nhân viên</button><button class="cartbtn" data-a="menu" style="justify-content:center;background:#1E6B52">Gọi thêm món</button></div></div></div>`;
  bind();
  pollTimer = setInterval(async () => {
    try {
      const n = await api(`/api/m/${token}/orders?key=${key}`);
      if (JSON.stringify(n.map(o => o.status)) !== JSON.stringify(myOrders.map(o => o.status))) { myOrders = n; drawStatus(); }
    } catch { }
  }, 5000);
}

function bind() {
  app.querySelectorAll('[data-a]').forEach(b => b.onclick = async () => {
    const a = b.dataset.a;
    if (a === 'cat') { cat = +b.dataset.k; draw(); }
    if (a === 'pick') pick(menu.items.find(i => i.id === +b.dataset.id));
    if (a === 'dec') { const id = +b.dataset.id; const k = cart.map(l => l.menuItemId).lastIndexOf(id); if (k >= 0) { cart[k].qty--; if (cart[k].qty <= 0) cart.splice(k, 1); saveCart(); } draw(); }
    if (a === 'cart') cartSheet();
    if (a === 'status') { view = 'status'; try { myOrders = await api(`/api/m/${token}/orders?key=${key}`); } catch { } draw(); }
    if (a === 'menu') { view = 'menu'; draw(); }
    if (a === 'call') {
      sheet(`<h2>Gọi nhân viên</h2><div class="choice" id="c">${['Gọi thanh toán', 'Cần thêm nước / đá', 'Đổi / huỷ món', 'Khác'].map(x => `<button>${x}</button>`).join('')}</div><button class="btn" data-close>Đóng</button>`, (s, close) => {
        s.querySelectorAll('#c button').forEach(x => x.onclick = async () => { try { await api(`/api/m/${token}/call`, { note: x.textContent }); toast('Đã báo nhân viên, vui lòng đợi chút'); } catch (e) { toast(e.message, true); } close(); });
      });
    }
    if (a === 'cancel') {
      const code = b.dataset.code;
      sheet(`<h2>Huỷ đơn này?</h2><div class="sm muted">Chọn lý do (không bắt buộc):</div><div class="choice" id="r">${['Gọi nhầm món', 'Đợi lâu quá', 'Đổi ý', 'Khác'].map(x => `<button>${x}</button>`).join('')}</div>
        <div class="row"><button class="btn grow" data-close>Không huỷ</button><button class="btn grow" id="ok" style="background:#9A3412;color:#fff;border:0">Xác nhận huỷ</button></div>`, (s, close) => {
        let reason = '';
        s.querySelectorAll('#r button').forEach(x => x.onclick = () => { reason = x.textContent; s.querySelectorAll('#r button').forEach(y => y.classList.toggle('on', y === x)); });
        s.querySelector('#ok').onclick = async () => {
          try { await api(`/api/m/${token}/orders/${code}/cancel`, { key, reason }); toast('Đã huỷ đơn'); } catch (e) { toast(e.message, true); }
          close(); myOrders = await api(`/api/m/${token}/orders?key=${key}`); draw();
        };
      });
    }
  });
}

boot();
