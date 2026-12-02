import { api, esc, money, num, qty, actions, toast, modal, mhead, parseNum, can, P } from '../core.js';
import { norm } from './order.js';

export async function render(el, params) {
  const [menu, ings] = await Promise.all([api('/api/admin/menu'), api('/api/inv/ingredients')]);
  let selId = params.item ? +params.item : null, sizeKey = 'base', rec = null, lines = [], q = '';
  el.innerHTML = `
  <div class="split">
    <section class="col" style="width:440px;flex-shrink:0">
      <h1>Định lượng món</h1>
      <div id="warn"></div>
      <input id="q" placeholder="Tìm món…">
      <div class="card flush tbl-wrap" id="list" style="max-height:calc(100vh - 220px);overflow:auto"></div>
    </section>
    <section class="card grow col" id="detail"></section>
  </div>`;
  el.querySelector('#q').oninput = e => { q = e.target.value; drawList(); };

  function drawList() {
    const items = menu.items.filter(i => i.active && (!q || norm(i.name).includes(norm(q))));
    const missing = menu.items.filter(i => i.active && !i.hasRecipe).length;
    el.querySelector('#warn').innerHTML = missing ? `<div class="note warn">${missing} món chưa có định lượng nên chưa tự trừ kho và chưa tính được giá vốn.</div>` : '';
    el.querySelector('#list').innerHTML = `<table class="t"><thead><tr><th>Món</th><th class="n">Giá vốn</th><th class="n">Giá bán</th><th class="n">Lãi</th></tr></thead><tbody>
      ${items.map(i => `<tr class="click ${i.id === selId ? 'sel' : ''}" data-act="sel" data-id="${i.id}"><td class="b">${esc(i.name)}</td>
        ${i.hasRecipe ? `<td class="n">${money(i.cost)}</td><td class="n">${money(i.price + (i.sizes[0]?.extra || 0))}</td><td class="n b green">${i.margin}%</td>` : '<td colspan="3" class="r"><span class="badge low">Chưa có định lượng</span></td>'}</tr>`).join('')}
      </tbody></table>`;
  }

  async function loadRecipe() {
    if (!selId) { el.querySelector('#detail').innerHTML = '<div class="empty">Chọn một món ở bên trái để nhập công thức.</div>'; return; }
    rec = await api(`/api/recipes/${selId}`);
    if (sizeKey !== 'base' && !rec.sizes.some(s => s.id === sizeKey)) sizeKey = 'base';
    setLines();
    drawDetail();
  }
  function setLines() {
    const src = sizeKey === 'base' ? rec.baseLines : rec.sizes.find(s => s.id === sizeKey).lines;
    lines = src.map(l => ({ ingredientId: l.ingredientId, qty: l.qty }));
  }

  function drawDetail() {
    const ingMap = Object.fromEntries(ings.map(i => [i.id, i]));
    const calc = l => { const i = ingMap[l.ingredientId]; return i ? Math.round(l.qty / i.factor * i.lastPrice) : 0; };
    const cur = lines.reduce((a, l) => a + calc(l), 0);
    const baseCost = sizeKey === 'base' ? cur : rec.baseCost;
    const size = rec.sizes.find(s => s.id === sizeKey);
    const firstSize = rec.sizes[0];
    const cost = sizeKey === 'base' ? cur + (firstSize ? (firstSize.cost - rec.baseCost) : 0) : baseCost + cur;
    const price = size ? size.price : rec.item.price + (firstSize?.extra || 0);
    const margin = price - cost;
    el.querySelector('#detail').innerHTML = `
      <div class="row wrap"><div class="col" style="gap:2px"><h2 style="font-size:21px">${esc(rec.item.name)}</h2><span class="sm muted">Định lượng cho 1 phần</span></div>
        ${rec.sizes.length ? `<div class="tabs ml-auto">${[['base', 'Công thức chung'], ...rec.sizes.map(s => [s.id, 'Thêm cho size ' + s.name])].map(([k, l]) => `<button class="${k === sizeKey ? 'on' : ''}" data-act="size" data-k="${k}">${esc(l)}</button>`).join('')}</div>` : ''}</div>
      ${sizeKey !== 'base' ? `<div class="note info">Nguyên liệu <b>dùng thêm</b> khi khách chọn size ${esc(size.name)} (cộng vào công thức chung).</div>` : ''}
      <div class="card flush" style="border:1px solid var(--line)"><table class="t"><thead><tr><th>Nguyên liệu</th><th class="n">Định lượng</th><th class="n">Đơn giá kho</th><th class="n">Thành tiền</th><th></th></tr></thead><tbody>
        ${lines.map((l, k) => { const i = ingMap[l.ingredientId]; return `<tr><td class="b">${esc(i?.name || '?')}</td>
          <td class="n"><input value="${qty(l.qty)}" data-k="${k}" aria-label="Định lượng ${esc(i?.name)}" style="width:80px;height:36px;text-align:right"> <span class="sm muted" style="display:inline-block;width:36px;text-align:left">${esc(i?.recipeUnit)}</span></td>
          <td class="n">${i ? money(i.lastPrice) + '/' + esc(i.unit) : ''}</td><td class="n b">${money(calc(l))}</td>
          <td><button class="btn sm ghost" data-act="rm" data-k="${k}" aria-label="Xoá dòng">×</button></td></tr>`; }).join('') || '<tr><td colspan="5" class="empty">Chưa có nguyên liệu</td></tr>'}
      </tbody></table>
      <div style="padding:10px"><select id="add"><option value="">+ Thêm nguyên liệu vào công thức…</option>${ings.filter(i => !lines.some(l => l.ingredientId === i.id)).map(i => `<option value="${i.id}">${esc(i.name)} (${esc(i.recipeUnit)})</option>`).join('')}</select></div></div>
      <div class="kpis">
        <div class="kpi"><span class="l">Giá vốn 1 phần${size ? ' size ' + esc(size.name) : firstSize ? ' (size ' + esc(firstSize.name) + ')' : ''}</span><span class="v">${money(cost)}</span></div>
        <div class="kpi"><span class="l">Giá bán</span><span class="v">${money(price)}</span></div>
        <div class="kpi" style="background:var(--green-l)"><span class="l">Lãi gộp 1 phần</span><span class="v green">${money(margin)} · ${price ? Math.round(margin * 100 / price) : 0}%</span></div>
      </div>
      <p class="sm muted" style="margin:0">Đơn giá lấy theo giá nhập kho gần nhất. Khi giá nhập thay đổi, giá vốn và % lãi tự cập nhật. Khi bán món, phần mềm tự trừ các nguyên liệu này khỏi kho.</p>
      ${can(P.EditMenu) ? `<div class="row gap8" style="justify-content:flex-end"><button class="btn" data-act="copy">Sao chép từ món khác</button><button class="btn primary big" data-act="save">Lưu định lượng</button></div>` : ''}`;
    const det = el.querySelector('#detail');
    det.querySelectorAll('input[data-k]').forEach(i => i.onchange = () => { lines[+i.dataset.k].qty = parseNum(i.value); drawDetail(); });
    det.querySelector('#add').onchange = e => { if (e.target.value) { lines.push({ ingredientId: +e.target.value, qty: 1 }); drawDetail(); } };
  }

  actions(el, {
    sel: async b => { selId = +b.dataset.id; sizeKey = 'base'; drawList(); await loadRecipe(); },
    size: b => { sizeKey = b.dataset.k === 'base' ? 'base' : +b.dataset.k; setLines(); drawDetail(); },
    rm: b => { lines.splice(+b.dataset.k, 1); drawDetail(); },
    save: async () => {
      await api(`/api/recipes/${selId}`, { method: 'PUT', body: { sizeId: sizeKey === 'base' ? null : sizeKey, lines } });
      toast('Đã lưu định lượng');
      const m = await api('/api/admin/menu'); menu.items = m.items;
      drawList(); await loadRecipe();
    },
    copy: async () => {
      const from = await modal(`${mhead('Sao chép công thức từ món khác')}<select id="v">${menu.items.filter(i => i.hasRecipe && i.id !== selId).map(i => `<option value="${i.id}">${esc(i.name)}</option>`).join('')}</select>
        <div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Sao chép</button></div>`, { onOpen: (bx, close) => bx.querySelector('#ok').onclick = () => close(+bx.querySelector('#v').value) });
      if (!from) return;
      await api(`/api/recipes/${selId}/copy-from/${from}`, { body: {} });
      toast('Đã sao chép – kiểm tra lại định lượng rồi lưu');
      const m = await api('/api/admin/menu'); menu.items = m.items; drawList(); await loadRecipe();
    },
  });
  drawList();
  await loadRecipe();
}
