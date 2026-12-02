import { api, esc, money, num, actions, toast, modal, mhead, parseMoney, confirmBox, STATION, lsGet, lsSet } from '../core.js';
import { norm } from './order.js';

export async function render(el) {
  let data = null, cat = lsGet('qlq_admin_cat', 0), selId = null, q = '';
  el.innerHTML = `
  <div class="row wrap"><h1>Thực đơn &amp; giá</h1>
    <input id="q" placeholder="Tìm món…" style="width:220px">
    <div class="row gap8 ml-auto">
      <a class="btn" href="/api/admin/menu/export">Xuất Excel</a>
      <label class="btn" style="cursor:pointer">Nhập từ Excel<input type="file" id="imp" accept=".xlsx" class="hidden"></label>
      <button class="btn primary" data-act="new">+ Thêm món</button></div></div>
  <div class="row wrap gap8" id="cats"></div>
  <div class="split">
    <div class="grow card flush tbl-wrap" id="list"></div>
    <aside class="side" id="edit" style="width:400px"></aside>
  </div>`;
  el.querySelector('#q').oninput = e => { q = e.target.value; drawList(); };
  el.querySelector('#imp').onchange = async e => {
    const f = e.target.files[0]; if (!f) return;
    const fd = new FormData(); fd.append('file', f);
    try {
      const r = await api('/api/admin/menu/import', { body: fd });
      toast(`Đã nhập: thêm ${r.added}, cập nhật ${r.updated}${r.errors.length ? ` · ${r.errors.length} dòng lỗi` : ''}`, r.errors.length > 0);
      await load();
    } catch (er) { toast(er.message, true); }
    e.target.value = '';
  };

  function drawCats() {
    const total = data.items.filter(i => i.active).length;
    el.querySelector('#cats').innerHTML = `
      ${[[0, 'Tất cả', total], ...data.categories.map(c => [c.id, c.name, c.count])].map(([k, n, c]) =>
      `<button class="pill ${k === cat ? 'on' : ''}" data-act="cat" data-k="${k}">${esc(n)} <span class="xs">(${c})</span></button>`).join('')}
      <button class="btn sm" style="border-style:dashed" data-act="newcat">+ Thêm nhóm</button>
      ${cat ? '<button class="btn sm" data-act="editcat">Sửa / xoá nhóm này</button>' : ''}
      <button class="btn sm" data-act="inactive">${showInactive ? 'Ẩn món ngừng bán' : 'Xem món ngừng bán'}</button>`;
  }
  let showInactive = false;

  function drawList() {
    const s = norm(q.trim());
    let items = data.items.filter(i => showInactive ? !i.active : i.active);
    if (cat) items = items.filter(i => i.categoryId === cat);
    if (s) items = items.filter(i => norm(i.name).includes(s) || norm(i.code).startsWith(s));
    el.querySelector('#list').innerHTML = items.length ? `<table class="t"><thead><tr><th></th><th>Mã</th><th>Tên món</th><th class="n">Giá bán</th><th class="n">Giá vốn</th><th>Làm tại</th><th>Menu QR</th><th>Tình trạng</th></tr></thead><tbody>
      ${items.map(i => `<tr class="click ${i.id === selId ? 'sel' : ''}" data-act="sel" data-id="${i.id}">
        <td>${i.image ? `<img src="${esc(i.image)}" alt="" style="width:40px;height:40px;object-fit:cover;border-radius:8px">` : '<span style="display:inline-block;width:40px;height:40px;border-radius:8px;background:#E6E4DD"></span>'}</td>
        <td class="xs b muted">${esc(i.code)}</td><td class="b">${esc(i.name)}</td><td class="n b">${money(i.price)}</td>
        <td class="n">${i.hasRecipe ? `${money(i.cost)} <span class="xs green">${i.margin}% lãi</span>` : '<span class="badge low">Chưa định lượng</span>'}</td>
        <td>${STATION[i.station]}</td><td>${i.showOnQr ? 'Hiện' : '<span class="muted">Ẩn</span>'}</td>
        <td>${!i.active ? '<span class="badge gray">Ngừng bán</span>' : i.outOfStock ? '<span class="badge warn">Tạm hết</span>' : '<span class="badge ok">Đang bán</span>'}</td></tr>`).join('')}
      </tbody></table>` : '<div class="empty">Không có món</div>';
  }

  function drawEdit() {
    const box = el.querySelector('#edit');
    const i = selId === 'new' ? { id: 0, name: '', code: '', price: 0, categoryId: cat || data.categories[0]?.id, station: 'bar', showOnQr: true, takeaway: true, outOfStock: false, active: true, sizes: [], options: [] } : data.items.find(x => x.id === selId);
    if (!i) { box.innerHTML = '<div class="muted sm">Chọn một món để sửa, hoặc bấm “Thêm món”.</div>'; return; }
    box.innerHTML = `
      <div class="row between"><h2>${i.id ? 'Sửa món' : 'Thêm món'}</h2>${i.updatedBy ? `<span class="xs muted">Sửa lần cuối: ${esc(i.updatedBy)}</span>` : ''}</div>
      ${i.id ? `<div class="row"><span style="width:80px;height:80px;border-radius:12px;background:#E6E4DD;overflow:hidden;display:flex;align-items:center;justify-content:center" class="xs muted">${i.image ? `<img src="${esc(i.image)}" alt="" style="width:100%;height:100%;object-fit:cover">` : 'Ảnh món'}</span>
        <label class="btn sm" style="cursor:pointer">Tải ảnh lên<input type="file" accept="image/*" id="img" class="hidden"></label></div>` : ''}
      <div style="display:grid;grid-template-columns:2fr 1fr;gap:10px">
        <label class="f">Tên món<input id="name" value="${esc(i.name)}"></label>
        <label class="f">Mã<input id="code" value="${esc(i.code)}"></label>
        <label class="f">Nhóm<select id="cat">${data.categories.map(c => `<option value="${c.id}" ${c.id === i.categoryId ? 'selected' : ''}>${esc(c.name)}</option>`).join('')}</select></label>
        <label class="f">Giá bán<input id="price" inputmode="numeric" value="${num(i.price)}" style="font-weight:700;border:2px solid #1E6B52"></label>
      </div>
      ${i.id ? `<div class="sm">Giá vốn (tự tính từ định lượng): <b>${i.hasRecipe ? money(i.cost) : 'chưa có'}</b> · <a href="#/recipes?item=${i.id}">Sửa định lượng</a></div>` : ''}
      <div><div class="b sm">Size (cộng thêm vào giá)</div><div id="sizes" class="col gap4 mt8"></div><button class="btn sm mt8" data-act="addsize">+ Thêm size</button></div>
      <div><div class="b sm">Topping / tuỳ chọn khách chọn kèm</div><div id="opts" class="col gap4 mt8"></div><button class="btn sm mt8" data-act="addopt">+ Thêm tuỳ chọn</button></div>
      <div><div class="b sm" style="margin-bottom:6px">In phiếu làm món tới</div><div class="choice" id="st"><button data-k="bar" class="${i.station === 'bar' ? 'on' : ''}">Quầy pha chế</button><button data-k="kitchen" class="${i.station === 'kitchen' ? 'on' : ''}">Bếp</button></div></div>
      <div class="col" style="gap:0">
        <label class="chk"><input type="checkbox" id="qr" ${i.showOnQr ? 'checked' : ''}>Hiện trên menu điện thoại (QR)</label>
        <label class="chk"><input type="checkbox" id="tk" ${i.takeaway ? 'checked' : ''}>Bán mang về</label>
        <label class="chk"><input type="checkbox" id="out" ${i.outOfStock ? 'checked' : ''}>Tạm hết món (không gọi được)</label>
      </div>
      <div class="row gap8"><button class="btn primary big grow" data-act="save">Lưu món</button>${i.id ? `<button class="btn danger" data-act="toggle">${i.active ? 'Ngừng bán' : 'Bán lại'}</button>` : ''}</div>`;
    const sizes = i.sizes.map(s => ({ ...s })), opts = i.options.map(o => ({ ...o }));
    const rowHtml = (x, k, idx) => `<div class="row gap4"><input value="${esc(x.name)}" data-k="${k}" data-i="${idx}" data-f="name" placeholder="${k === 's' ? 'Tên size' : 'Tên tuỳ chọn'}" class="grow"><input value="${x.extra ? num(x.extra) : ''}" data-k="${k}" data-i="${idx}" data-f="extra" placeholder="+0đ" inputmode="numeric" style="width:100px"><button class="btn sm ghost" data-act="rm" data-k="${k}" data-i="${idx}" aria-label="Xoá">×</button></div>`;
    const drawRows = () => {
      box.querySelector('#sizes').innerHTML = sizes.map((x, k) => rowHtml(x, 's', k)).join('') || '<span class="xs muted">Không có size</span>';
      box.querySelector('#opts').innerHTML = opts.map((x, k) => rowHtml(x, 'o', k)).join('') || '<span class="xs muted">Không có tuỳ chọn</span>';
    };
    drawRows();
    box.oninput = e => {
      const t = e.target; if (!t.dataset.k) return;
      const arr = t.dataset.k === 's' ? sizes : opts;
      arr[+t.dataset.i][t.dataset.f] = t.dataset.f === 'extra' ? parseMoney(t.value) : t.value;
    };
    let station = i.station;
    box.querySelectorAll('#st button').forEach(b => b.onclick = () => { station = b.dataset.k; box.querySelectorAll('#st button').forEach(x => x.classList.toggle('on', x === b)); });
    const img = box.querySelector('#img');
    if (img) img.onchange = async () => {
      const fd = new FormData(); fd.append('file', img.files[0]);
      try { await api(`/api/admin/items/${i.id}/image`, { body: fd }); toast('Đã tải ảnh'); await load(); } catch (e) { toast(e.message, true); }
    };
    box._get = () => ({
      categoryId: +box.querySelector('#cat').value, code: box.querySelector('#code').value, name: box.querySelector('#name').value,
      price: parseMoney(box.querySelector('#price').value), station, showOnQr: box.querySelector('#qr').checked, takeaway: box.querySelector('#tk').checked,
      outOfStock: box.querySelector('#out').checked, active: i.active, sizes: sizes.filter(s => s.name.trim()), options: opts.filter(o => o.name.trim())
    });
    box._sizes = sizes; box._opts = opts; box._draw = drawRows; box._item = i;
  }

  async function load() {
    data = await api('/api/admin/menu');
    drawCats(); drawList(); drawEdit();
  }

  actions(el, {
    cat: b => { cat = +b.dataset.k; lsSet('qlq_admin_cat', cat); drawCats(); drawList(); },
    sel: b => { selId = +b.dataset.id; drawList(); drawEdit(); },
    new: () => { selId = 'new'; drawList(); drawEdit(); el.querySelector('#name')?.focus(); },
    inactive: () => { showInactive = !showInactive; drawCats(); drawList(); },
    addsize: () => { const b = el.querySelector('#edit'); b._sizes.push({ name: '', extra: 0 }); b._draw(); },
    addopt: () => { const b = el.querySelector('#edit'); b._opts.push({ name: '', extra: 0 }); b._draw(); },
    rm: btn => { const b = el.querySelector('#edit'); (btn.dataset.k === 's' ? b._sizes : b._opts).splice(+btn.dataset.i, 1); b._draw(); },
    save: async () => {
      const b = el.querySelector('#edit'); const body = b._get();
      if (b._item.id) await api(`/api/admin/items/${b._item.id}`, { method: 'PUT', body });
      else { const r = await api('/api/admin/items', { body }); selId = r.id; }
      toast('Đã lưu món'); await load();
    },
    toggle: async () => {
      const b = el.querySelector('#edit'); const body = b._get(); body.active = !b._item.active;
      if (!body.active && !await confirmBox(`Ngừng bán “${b._item.name}”? Món sẽ ẩn khỏi màn gọi món và menu QR.`, 'Ngừng bán', true)) return;
      await api(`/api/admin/items/${b._item.id}`, { method: 'PUT', body }); toast('Đã cập nhật'); await load();
    },
    newcat: async () => {
      const name = await modal(`${mhead('Thêm nhóm món')}<label class="f">Tên nhóm<input id="v"></label><div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Thêm</button></div>`,
        { onOpen: (bx, close) => bx.querySelector('#ok').onclick = () => close(bx.querySelector('#v').value) });
      if (!name) return;
      const c = await api('/api/admin/categories', { body: { name, sort: 0 } }); cat = c.id; await load();
    },
    editcat: async () => {
      const c = data.categories.find(x => x.id === cat);
      const r = await modal(`${mhead('Sửa nhóm món')}<label class="f">Tên nhóm<input id="v" value="${esc(c.name)}"></label><label class="f">Thứ tự hiển thị<input id="s" type="number" value="${c.sort}"></label>
        <div class="mf"><button class="btn danger" id="del">Xoá nhóm</button><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
        { onOpen: (bx, close) => { bx.querySelector('#ok').onclick = () => close({ name: bx.querySelector('#v').value, sort: +bx.querySelector('#s').value }); bx.querySelector('#del').onclick = () => close('del'); } });
      if (!r) return;
      if (r === 'del') { await api(`/api/admin/categories/${cat}`, { method: 'DELETE' }); cat = 0; }
      else await api(`/api/admin/categories/${cat}`, { method: 'PUT', body: r });
      await load();
    },
  });
  await load();
}
