import { api, esc, money, num, qty, hm, dm, dmy, ymd, addDays, actions, toast, modal, mhead, parseMoney, parseNum, tabs, badge, exportXlsx, confirmBox } from '../core.js';

const STATUS = { ok: ['Đủ', 'ok'], low: ['Sắp hết', 'low'], out: ['Hết', 'out'] };
const MOVE = { receipt: 'Nhập kho', sale: 'Bán', waste: 'Huỷ', adjust: 'Kiểm kho / điều chỉnh' };

export async function render(el, params) {
  let tab = params.tab || 'stock';
  let ings = [], sups = [], receipts = [];
  let draft = null; // phiếu nhập đang soạn

  el.innerHTML = `<div class="row wrap"><h1>Kho nguyên liệu</h1><div id="tabs"></div><div class="row gap8 ml-auto" id="tools"></div></div><div id="body"></div>`;

  const newDraft = () => ({ id: null, supplierId: sups[0]?.id ?? null, lines: [], paid: 0, note: '' });

  async function load() {
    [ings, sups] = await Promise.all([api('/api/inv/ingredients'), api('/api/inv/suppliers')]);
    if (!draft) draft = newDraft();
    draw();
  }

  async function draw() {
    el.querySelector('#tabs').innerHTML = tabs([['stock', 'Tồn kho'], ['receipts', 'Nhập kho'], ['waste', 'Xuất huỷ'], ['count', 'Kiểm kho'], ['sup', 'Nhà cung cấp'], ['moves', 'Lịch sử kho']], tab);
    el.querySelector('#tools').innerHTML = tab === 'stock' ? '<button class="btn outline" data-act="xls">Xuất Excel</button><button class="btn primary" data-act="newIng">+ Thêm nguyên liệu</button>' : tab === 'sup' ? '<button class="btn primary" data-act="newSup">+ Thêm nhà cung cấp</button>' : '';
    const body = el.querySelector('#body');
    if (tab === 'stock') {
      const low = ings.filter(i => i.status === 'low').length, out = ings.filter(i => i.status === 'out').length;
      body.innerHTML = `<div class="split"><div class="grow col">
        <div class="kpis"><div class="kpi"><span class="l">Giá trị tồn kho</span><span class="v">${money(ings.reduce((a, i) => a + i.value, 0))}</span></div>
          <div class="kpi ${low ? 'warn' : ''}"><span class="l">Sắp hết (dưới mức tối thiểu)</span><span class="v">${low} nguyên liệu</span></div>
          <div class="kpi ${out ? 'bad' : ''}"><span class="l">Đã hết</span><span class="v">${out} nguyên liệu</span></div></div>
        <div class="card flush tbl-wrap"><table class="t"><thead><tr><th>Nguyên liệu</th><th class="n">Tồn hiện tại</th><th class="n">Tối thiểu</th><th class="n">Giá nhập gần nhất</th><th>Nhà cung cấp</th><th>Tình trạng</th></tr></thead><tbody>
        ${ings.map(i => `<tr class="click" data-act="editIng" data-id="${i.id}"><td><div class="b">${esc(i.name)}</div><div class="xs muted">${esc(i.group)}</div></td><td class="n b">${qty(i.stock)} ${esc(i.unit)}</td><td class="n muted">${qty(i.minStock)} ${esc(i.unit)}</td><td class="n">${money(i.lastPrice)}/${esc(i.unit)}</td><td class="sm">${esc(i.supplier)}</td><td>${badge(...STATUS[i.status])}</td></tr>`).join('')}
        </tbody></table></div></div>
        <aside class="side" id="rc" style="width:400px"></aside></div>`;
      drawReceiptForm(body.querySelector('#rc'));
    } else if (tab === 'receipts') {
      receipts = await api('/api/inv/receipts');
      body.innerHTML = `<div class="split"><div class="grow card flush tbl-wrap">${receipts.length ? `<table class="t"><thead><tr><th>Số phiếu</th><th>Ngày</th><th>Nhà cung cấp</th><th>Nguyên liệu</th><th class="n">Tổng</th><th class="n">Đã trả</th><th>Trạng thái</th></tr></thead><tbody>
        ${receipts.map(r => `<tr class="${r.status === 'draft' ? 'click warn' : ''}" ${r.status === 'draft' ? `data-act="openDraft" data-id="${r.id}"` : ''}><td class="b">${esc(r.code)}</td><td>${dm(r.date)} ${hm(r.date)}</td><td>${esc(r.supplierName) || '—'}</td><td class="sm">${r.lines.map(l => `${esc(l.name)} ${qty(l.qty)} ${esc(l.unit)}`).join(', ')}</td><td class="n b">${num(r.total)}</td><td class="n">${num(r.paid)}</td><td>${r.status === 'draft' ? badge('Nháp – bấm để nhập', 'low') : badge('Đã nhập kho', 'ok')}</td></tr>`).join('')}
        </tbody></table>` : '<div class="empty">Chưa có phiếu nhập</div>'}</div><aside class="side" id="rc" style="width:400px"></aside></div>`;
      drawReceiptForm(body.querySelector('#rc'));
    } else if (tab === 'waste') {
      const moves = await api(`/api/inv/moves?from=${ymd(addDays(new Date(), -30))}`);
      const w = moves.filter(m => m.type === 'waste');
      body.innerHTML = `<div class="split"><div class="grow card flush tbl-wrap"><div class="hd"><h2>Xuất huỷ 30 ngày gần nhất</h2></div>${w.length ? `<table class="t"><thead><tr><th>Ngày</th><th>Nguyên liệu</th><th class="n">Số lượng</th><th class="n">Giá trị</th><th>Lý do</th><th>Người huỷ</th></tr></thead><tbody>
        ${w.map(m => `<tr><td>${dm(m.time)} ${hm(m.time)}</td><td class="b">${esc(m.name)}</td><td class="n">${qty(-m.qty)} ${esc(m.unit)}</td><td class="n">${money(-m.qty * m.unitCost)}</td><td>${esc(m.ref)}</td><td>${esc(m.byName)}</td></tr>`).join('')}</tbody></table>` : '<div class="empty">Chưa có</div>'}</div>
        <aside class="side"><h2>Xuất huỷ nguyên liệu</h2><p class="sm muted" style="margin:0">Dùng khi nguyên liệu hư, đổ vỡ, hết hạn…</p>
          <label class="f">Nguyên liệu<select id="wi">${ings.map(i => `<option value="${i.id}">${esc(i.name)} (tồn ${qty(i.stock)} ${esc(i.unit)})</option>`).join('')}</select></label>
          <label class="f">Số lượng (đơn vị kho)<input id="wq" inputmode="decimal"></label>
          <label class="f">Lý do<input id="wr" placeholder="Ví dụ: sữa hết hạn"></label>
          <button class="btn danger fill big" data-act="waste">Xuất huỷ</button></aside></div>`;
    } else if (tab === 'count') {
      body.innerHTML = `<div class="col"><div class="note info">Đếm thực tế trong kho rồi nhập vào cột “Thực tế”. Chênh lệch sẽ được ghi vào hao hụt (hoặc dư) và tồn kho được cập nhật đúng thực tế.</div>
        <div class="card flush tbl-wrap"><table class="t"><thead><tr><th>Nguyên liệu</th><th class="n">Tồn trên sổ</th><th class="n">Thực tế</th><th class="n">Chênh lệch</th></tr></thead><tbody>
        ${ings.map(i => `<tr><td class="b">${esc(i.name)}</td><td class="n">${qty(i.stock)} ${esc(i.unit)}</td><td class="n"><input data-id="${i.id}" data-stock="${i.stock}" inputmode="decimal" placeholder="${qty(i.stock)}" style="width:110px;height:36px;text-align:right"> ${esc(i.unit)}</td><td class="n b" id="d${i.id}">—</td></tr>`).join('')}
        </tbody></table></div>
        <div class="row"><input id="cn" placeholder="Ghi chú (ví dụ: kiểm kho cuối ngày)" class="grow"><button class="btn primary big" data-act="count">Lưu kiểm kho</button></div></div>`;
      body.querySelectorAll('input[data-id]').forEach(inp => inp.oninput = () => {
        const d = inp.value.trim() === '' ? null : parseNum(inp.value) - +inp.dataset.stock;
        const c = body.querySelector('#d' + inp.dataset.id);
        c.textContent = d == null ? '—' : (d > 0 ? '+' : '') + qty(d);
        c.className = 'n b ' + (d < 0 ? 'red' : d > 0 ? 'green' : '');
      });
    } else if (tab === 'sup') {
      body.innerHTML = `<div class="card flush tbl-wrap"><table class="t"><thead><tr><th>Nhà cung cấp</th><th>Điện thoại</th><th>Ghi chú</th><th>Nguyên liệu</th></tr></thead><tbody>
        ${sups.map(s => `<tr class="click" data-act="editSup" data-id="${s.id}"><td class="b">${esc(s.name)}</td><td>${esc(s.phone)}</td><td>${esc(s.note)}</td><td class="sm">${ings.filter(i => i.supplierId === s.id).map(i => esc(i.name)).join(', ')}</td></tr>`).join('')}</tbody></table></div>`;
    } else if (tab === 'moves') {
      const moves = await api(`/api/inv/moves?from=${ymd(addDays(new Date(), -7))}`);
      body.innerHTML = `<div class="card flush tbl-wrap"><div class="hd"><h2>Biến động kho 7 ngày gần nhất</h2></div><table class="t"><thead><tr><th>Thời gian</th><th>Nguyên liệu</th><th>Loại</th><th class="n">Số lượng</th><th>Tham chiếu</th><th>Người</th></tr></thead><tbody>
        ${moves.map(m => `<tr><td>${dm(m.time)} ${hm(m.time)}</td><td>${esc(m.name)}</td><td>${MOVE[m.type] || m.type}</td><td class="n b ${m.qty < 0 ? 'red' : 'green'}">${m.qty > 0 ? '+' : ''}${qty(m.qty)} ${esc(m.unit)}</td><td class="sm">${esc(m.ref)}</td><td class="sm">${esc(m.byName)}</td></tr>`).join('') || '<tr><td colspan="6" class="empty">Chưa có</td></tr>'}</tbody></table></div>`;
    }
  }

  function drawReceiptForm(box) {
    const d = draft;
    const total = d.lines.reduce((a, l) => a + Math.round(l.qty * l.unitPrice), 0);
    box.innerHTML = `
      <h2>${d.id ? 'Phiếu nháp ' + esc(d.code) : 'Phiếu nhập kho mới'}</h2>
      <label class="f">Nhà cung cấp<select id="sup"><option value="">— Không chọn —</option>${sups.map(s => `<option value="${s.id}" ${s.id === d.supplierId ? 'selected' : ''}>${esc(s.name)}</option>`).join('')}</select></label>
      <div class="card flush" style="border:1px solid var(--line)"><table class="t"><thead><tr><th>Nguyên liệu</th><th class="n">SL</th><th class="n">Đơn giá</th><th></th></tr></thead><tbody>
        ${d.lines.map((l, k) => { const i = ings.find(x => x.id === l.ingredientId); return `<tr><td class="sm">${esc(i?.name)}<div class="xs muted">${money(Math.round(l.qty * l.unitPrice))}</div></td>
          <td class="n"><input data-k="${k}" data-f="qty" value="${qty(l.qty)}" inputmode="decimal" style="width:64px;height:34px;text-align:right"> <span class="xs">${esc(i?.unit)}</span></td>
          <td class="n"><input data-k="${k}" data-f="unitPrice" value="${num(l.unitPrice)}" inputmode="numeric" style="width:92px;height:34px;text-align:right"></td>
          <td><button class="btn sm ghost" data-act="rmLine" data-k="${k}" aria-label="Xoá dòng">×</button></td></tr>`; }).join('')}
      </tbody></table>
      <div style="padding:8px"><select id="addLine"><option value="">+ Thêm nguyên liệu…</option>${ings.map(i => `<option value="${i.id}">${esc(i.name)}</option>`).join('')}</select></div></div>
      <div class="total"><span>Tổng tiền phiếu</span><b style="font-size:22px">${money(total)}</b></div>
      <label class="f">Đã trả nhà cung cấp<input id="paid" inputmode="numeric" value="${num(d.paid || total)}"></label>
      <label class="f">Ghi chú<input id="rnote" value="${esc(d.note)}"></label>
      <div class="row gap8"><button class="btn primary big grow" data-act="saveReceipt">Lưu &amp; cộng vào kho</button><button class="btn" data-act="saveDraft">Lưu nháp</button></div>
      ${d.id ? '<div class="row gap8"><button class="btn sm danger" data-act="delDraft">Xoá phiếu nháp</button><button class="btn sm" data-act="clearDraft">Phiếu mới</button></div>' : ''}`;
    box.querySelector('#sup').onchange = e => d.supplierId = e.target.value ? +e.target.value : null;
    box.querySelector('#paid').oninput = e => d.paid = parseMoney(e.target.value);
    box.querySelector('#rnote').oninput = e => d.note = e.target.value;
    box.querySelectorAll('input[data-k]').forEach(i => i.onchange = () => { const l = d.lines[+i.dataset.k]; l[i.dataset.f] = i.dataset.f === 'qty' ? parseNum(i.value) : parseMoney(i.value); d.paid = 0; drawReceiptForm(box); });
    box.querySelector('#addLine').onchange = e => { const i = ings.find(x => x.id === +e.target.value); if (i) { d.lines.push({ ingredientId: i.id, qty: i.packSize || 1, unitPrice: i.lastPrice }); d.paid = 0; drawReceiptForm(box); } };
  }

  async function saveReceipt(isDraft) {
    const d = draft;
    if (!d.lines.length) { toast('Phiếu chưa có nguyên liệu', true); return; }
    const total = d.lines.reduce((a, l) => a + Math.round(l.qty * l.unitPrice), 0);
    const body = { supplierId: d.supplierId, lines: d.lines, paid: d.paid || (isDraft ? 0 : total), note: d.note, draft: isDraft };
    const r = d.id ? await api(`/api/inv/receipts/${d.id}`, { method: 'PUT', body }) : await api('/api/inv/receipts', { body });
    toast(isDraft ? `Đã lưu nháp ${r.code}` : `Đã nhập kho ${r.code}`);
    draft = newDraft();
    await load();
  }

  async function ingDialog(i) {
    const v = await modal(`${mhead(i ? 'Sửa nguyên liệu' : 'Thêm nguyên liệu')}
      <div class="row"><label class="f grow">Tên<input id="n" value="${esc(i?.name || '')}"></label><label class="f grow">Nhóm<input id="g" value="${esc(i?.group || '')}" placeholder="Pha chế / Bếp / Bao bì…"></label></div>
      <div class="row"><label class="f grow">Đơn vị kho<input id="u" value="${esc(i?.unit || 'kg')}" placeholder="kg, L, quả, chai…"></label>
        <label class="f grow">Đơn vị trong công thức<input id="ru" value="${esc(i?.recipeUnit || 'g')}" placeholder="g, ml…"></label>
        <label class="f grow">1 đơn vị kho = ? đơn vị công thức<input id="fa" inputmode="decimal" value="${qty(i?.factor ?? 1000)}"></label></div>
      <div class="row"><label class="f grow">Giá nhập / đơn vị kho<input id="p" inputmode="numeric" value="${num(i?.lastPrice || 0)}"></label><label class="f grow">Mức tối thiểu<input id="mn" inputmode="decimal" value="${qty(i?.minStock || 0)}"></label>
        ${i ? '' : '<label class="f grow">Tồn ban đầu<input id="st" inputmode="decimal" value="0"></label>'}</div>
      <div class="row"><label class="f grow">Mua theo bội số<input id="ps" inputmode="decimal" value="${qty(i?.packSize || 1)}"></label><label class="f grow">Quy cách<input id="pn" value="${esc(i?.packName || '')}" placeholder="gói 1kg, thùng 24 chai"></label>
        <label class="f grow">Nhà cung cấp<select id="s"><option value="">—</option>${sups.map(s => `<option value="${s.id}" ${s.id === i?.supplierId ? 'selected' : ''}>${esc(s.name)}</option>`).join('')}</select></label></div>
      <p class="xs muted" style="margin:0">Ví dụ cà phê: đơn vị kho “kg”, công thức “g”, 1 kg = 1000 g. Nếu dùng cùng đơn vị (quả, chai) thì ghi 1.</p>
      <div class="mf">${i ? '<button class="btn danger" id="hide">Ngưng dùng</button>' : ''}<button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
      {
        wide: true, onOpen: (bx, close) => {
          bx.querySelector('#ok').onclick = () => close({ name: bx.querySelector('#n').value, group: bx.querySelector('#g').value, unit: bx.querySelector('#u').value, recipeUnit: bx.querySelector('#ru').value, factor: parseNum(bx.querySelector('#fa').value), lastPrice: parseMoney(bx.querySelector('#p').value), minStock: parseNum(bx.querySelector('#mn').value), stock: bx.querySelector('#st') ? parseNum(bx.querySelector('#st').value) : null, packSize: parseNum(bx.querySelector('#ps').value), packName: bx.querySelector('#pn').value, supplierId: bx.querySelector('#s').value ? +bx.querySelector('#s').value : null, active: true });
          const h = bx.querySelector('#hide'); if (h) h.onclick = () => close('hide');
        }
      });
    if (!v) return;
    if (v === 'hide') {
      if (!await confirmBox(`Ngưng dùng “${i.name}”? Nguyên liệu sẽ ẩn khỏi kho và dự trù.`, 'Ngưng dùng', true)) return;
      await api(`/api/inv/ingredients/${i.id}`, { method: 'PUT', body: { ...i, active: false } });
    } else if (i) await api(`/api/inv/ingredients/${i.id}`, { method: 'PUT', body: v });
    else await api('/api/inv/ingredients', { body: v });
    toast('Đã lưu'); await load();
  }

  async function supDialog(s) {
    const v = await modal(`${mhead(s ? 'Sửa nhà cung cấp' : 'Thêm nhà cung cấp')}
      <label class="f">Tên<input id="n" value="${esc(s?.name || '')}"></label><label class="f">Điện thoại<input id="p" value="${esc(s?.phone || '')}"></label><label class="f">Ghi chú<input id="no" value="${esc(s?.note || '')}"></label>
      <div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
      { onOpen: (bx, close) => bx.querySelector('#ok').onclick = () => close({ name: bx.querySelector('#n').value, phone: bx.querySelector('#p').value, note: bx.querySelector('#no').value }) });
    if (!v) return;
    if (s) await api(`/api/inv/suppliers/${s.id}`, { method: 'PUT', body: v }); else await api('/api/inv/suppliers', { body: v });
    toast('Đã lưu'); await load();
  }

  actions(el, {
    tab: b => { tab = b.dataset.k; draw(); },
    newIng: () => ingDialog(null),
    editIng: b => ingDialog(ings.find(i => i.id === +b.dataset.id)),
    newSup: () => supDialog(null),
    editSup: b => supDialog(sups.find(s => s.id === +b.dataset.id)),
    rmLine: b => { draft.lines.splice(+b.dataset.k, 1); draw(); },
    saveReceipt: () => saveReceipt(false),
    saveDraft: () => saveReceipt(true),
    clearDraft: () => { draft = newDraft(); draw(); },
    delDraft: async () => { if (await confirmBox('Xoá phiếu nháp này?', 'Xoá', true)) { await api(`/api/inv/receipts/${draft.id}`, { method: 'DELETE' }); draft = newDraft(); await load(); } },
    openDraft: b => { const r = receipts.find(x => x.id === +b.dataset.id); draft = { id: r.id, code: r.code, supplierId: r.supplierId, lines: r.lines.map(l => ({ ingredientId: l.ingredientId, qty: l.qty, unitPrice: l.unitPrice })), paid: r.paid, note: r.note }; draw(); },
    waste: async () => {
      await api('/api/inv/waste', { body: { ingredientId: +el.querySelector('#wi').value, qty: parseNum(el.querySelector('#wq').value), reason: el.querySelector('#wr').value } });
      toast('Đã xuất huỷ'); await load();
    },
    count: async () => {
      const lines = [...el.querySelectorAll('input[data-id]')].filter(i => i.value.trim() !== '').map(i => ({ ingredientId: +i.dataset.id, actual: parseNum(i.value) }));
      if (!lines.length) { toast('Chưa nhập số thực tế', true); return; }
      const r = await api('/api/inv/stocktake', { body: { lines, note: el.querySelector('#cn').value } });
      toast(`Đã kiểm kho: ${r.changed} nguyên liệu có chênh lệch`); await load();
    },
    xls: () => exportXlsx(`Ton kho ${ymd()}`, [{ name: 'Ton kho', columns: ['Nguyên liệu', 'Nhóm', 'Tồn', 'Đơn vị', 'Tối thiểu', 'Giá nhập', 'Giá trị', 'Nhà cung cấp', 'Tình trạng'], rows: ings.map(i => [i.name, i.group, i.stock, i.unit, i.minStock, i.lastPrice, i.value, i.supplier, STATUS[i.status][0]]) }]),
  });
  await load();
}
