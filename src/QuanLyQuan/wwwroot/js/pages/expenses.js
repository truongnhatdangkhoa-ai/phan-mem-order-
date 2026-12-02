import { api, esc, money, num, ym, ymd, dm, actions, toast, modal, mhead, parseMoney, confirmBox, exportXlsx } from '../core.js';

const GROUPS = ['Sửa chữa', 'Quảng cáo', 'Dụng cụ', 'Vận chuyển', 'Khác'];

export async function render(el) {
  let month = ym(), data = null;
  el.innerHTML = `
  <div class="row wrap"><h1>Sổ chi phí</h1><input type="month" id="m" style="width:170px" aria-label="Tháng">
    <div class="row gap8 ml-auto"><button class="btn outline" data-act="xls">Xuất Excel</button><button class="btn" data-act="addFixed">+ Chi phí cố định</button><button class="btn primary" data-act="addExtra">+ Khoản chi phát sinh</button></div></div>
  <div id="body" class="col gap16"></div>`;
  const mi = el.querySelector('#m'); mi.value = month; mi.onchange = () => { month = mi.value; load(); };

  async function load() {
    data = await api(`/api/expenses?month=${month}`);
    const d = data;
    el.querySelector('#body').innerHTML = `
      <section class="card flush"><div class="hd"><h2>Chi phí cố định hàng tháng</h2><span class="sm muted">Tự chia đều theo ${d.days} ngày để tính lợi nhuận từng ngày</span></div>
        <div class="tbl-wrap"><table class="t"><thead><tr><th>Khoản chi</th><th>Cách nhập</th><th class="n">Mỗi tháng</th><th class="n">Mỗi ngày</th><th>Đang tính</th><th></th></tr></thead><tbody>
        ${d.fixedList.map(x => `<tr class="${x.active ? '' : 'warn'}"><td class="b">${esc(x.name)}</td><td>${esc(x.how)}</td><td class="n b">${money(x.amount)}</td><td class="n">${money(x.perDay)}</td><td>${x.active ? 'Có' : 'Tạm tắt'}</td><td class="r"><button class="btn sm" data-act="edit" data-id="${x.id}" data-k="fixed">Sửa</button></td></tr>`).join('') || '<tr><td colspan="6" class="empty">Chưa có</td></tr>'}
        </tbody><tfoot><tr><td colspan="2">Tổng cố định</td><td class="n">${money(d.fixedTotal)}</td><td class="n">${money(Math.round(d.fixedTotal / d.days))}</td><td colspan="2"></td></tr></tfoot></table></div></section>
      <section class="card flush"><div class="hd"><h2>Chi phát sinh</h2><span class="sm muted">Tính vào đúng ngày chi</span><b class="ml-auto">${money(d.extraTotal)}</b></div>
        <div class="tbl-wrap"><table class="t"><thead><tr><th>Ngày</th><th>Nội dung</th><th>Nhóm</th><th>Chi từ</th><th>Người nhập</th><th class="n">Số tiền</th><th></th></tr></thead><tbody>
        ${d.extra.map(x => `<tr><td>${dm(x.date)}</td><td class="b">${esc(x.name)}</td><td>${esc(x.group)}</td><td>${esc(x.source)}</td><td>${esc(x.byName)}</td><td class="n b">${money(x.amount)}</td><td class="r"><button class="btn sm" data-act="edit" data-id="${x.id}" data-k="extra">Sửa</button></td></tr>`).join('') || '<tr><td colspan="7" class="empty">Chưa có khoản chi phát sinh trong tháng</td></tr>'}
        </tbody></table></div></section>
      <div class="note info">Không cần nhập ở đây: <b>lương</b> (tự tính từ chấm công) và <b>tiền mua nguyên liệu</b> (đã có trong phiếu nhập kho, được tính vào giá vốn khi bán món).</div>`;
  }

  async function dialog(kind, x) {
    const fixed = kind === 'fixed';
    const v = await modal(`${mhead((x ? 'Sửa ' : 'Thêm ') + (fixed ? 'chi phí cố định' : 'khoản chi phát sinh'))}
      <label class="f">Nội dung<input id="n" value="${esc(x?.name || '')}" placeholder="${fixed ? 'Ví dụ: Mặt bằng' : 'Ví dụ: sửa máy xay'}"></label>
      <div class="row">
        <label class="f grow">Số tiền${fixed ? ' / tháng' : ''}<input id="a" inputmode="numeric" value="${x ? num(x.amount) : ''}"></label>
        ${fixed ? `<label class="f grow">Cách nhập<select id="h">${['Cố định', 'Theo hoá đơn tháng'].map(o => `<option ${x?.how === o ? 'selected' : ''}>${o}</option>`).join('')}</select></label>`
        : `<label class="f grow">Ngày chi<input type="date" id="d" value="${x ? ymd(x.date) : ymd()}"></label>`}
      </div>
      ${fixed ? `<label class="chk"><input type="checkbox" id="act" ${x?.active === false ? '' : 'checked'}>Đang tính vào lợi nhuận</label>` : `
      <div class="row"><label class="f grow">Nhóm<select id="g">${GROUPS.map(o => `<option ${x?.group === o ? 'selected' : ''}>${o}</option>`).join('')}</select></label>
      <label class="f grow">Chi từ<select id="s">${['Tiền mặt quầy', 'Chuyển khoản', 'Tiền riêng chủ quán'].map(o => `<option ${x?.source === o ? 'selected' : ''}>${o}</option>`).join('')}</select></label></div>`}
      <div class="mf">${x ? '<button class="btn danger" id="del">Xoá</button>' : ''}<button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
      {
        onOpen: (bx, close) => {
          bx.querySelector('#ok').onclick = () => close({ kind, name: bx.querySelector('#n').value, amount: parseMoney(bx.querySelector('#a').value), how: bx.querySelector('#h')?.value, date: bx.querySelector('#d')?.value, group: bx.querySelector('#g')?.value, source: bx.querySelector('#s')?.value, active: bx.querySelector('#act') ? bx.querySelector('#act').checked : true });
          const del = bx.querySelector('#del'); if (del) del.onclick = () => close('del');
        }
      });
    if (!v) return;
    if (v === 'del') { if (await confirmBox('Xoá khoản chi này?', 'Xoá', true)) { await api(`/api/expenses/${x.id}`, { method: 'DELETE' }); toast('Đã xoá'); load(); } return; }
    if (x) await api(`/api/expenses/${x.id}`, { method: 'PUT', body: v }); else await api('/api/expenses', { body: v });
    toast('Đã lưu'); load();
  }

  actions(el, {
    addFixed: () => dialog('fixed'),
    addExtra: () => dialog('extra'),
    edit: b => dialog(b.dataset.k, (b.dataset.k === 'fixed' ? data.fixedList : data.extra).find(x => x.id === +b.dataset.id)),
    xls: () => exportXlsx(`So chi phi ${month}`, [
      { name: 'Co dinh', columns: ['Khoản chi', 'Mỗi tháng', 'Mỗi ngày', 'Đang tính'], rows: data.fixedList.map(x => [x.name, x.amount, x.perDay, x.active]) },
      { name: 'Phat sinh', columns: ['Ngày', 'Nội dung', 'Nhóm', 'Chi từ', 'Người nhập', 'Số tiền'], rows: data.extra.map(x => [dm(x.date), x.name, x.group, x.source, x.byName, x.amount]) },
    ]),
  });
  await load();
}
