import { api, esc, qty, ymd, dmy, dayName, actions, exportXlsx, pct } from '../core.js';

export async function render(el) {
  let date = ymd(), data = null;
  el.innerHTML = `
  <div class="row wrap noprint"><h1>Sản lượng trong ngày</h1><input type="date" id="d" style="width:160px" aria-label="Ngày">
    <div class="row gap8 ml-auto"><button class="btn" data-act="print">In</button><button class="btn outline" data-act="xls">Xuất Excel</button><a class="btn primary" href="#/forecast">Xem dự trù ngày mai →</a></div></div>
  <div id="body"></div>`;
  const di = el.querySelector('#d'); di.value = date; di.onchange = () => { date = di.value; load(); };

  async function load() {
    data = await api(`/api/inv/usage?date=${date}`);
    const r = data;
    const over = r.rows.filter(x => x.over);
    el.querySelector('#body').innerHTML = `
      <div class="sm muted" style="margin-bottom:12px">${dayName(r.date)}, ${dmy(r.date)} · tính theo hoá đơn đã thanh toán</div>
      <div class="row gap16" style="align-items:flex-start;flex-wrap:wrap">
        <section class="card" style="width:400px;max-width:100%">
          <h2 style="margin-bottom:8px">Món đã bán</h2>
          <table class="t"><thead><tr><th>Món</th><th class="n">Số phần</th><th class="n">So ${dayName(r.date)} tuần trước</th></tr></thead><tbody>
          ${r.sold.map(s => { const d = s.qty - s.prevQty; return `<tr><td class="b">${esc(s.name)}</td><td class="n b">${qty(s.qty)}</td><td class="n ${d > 0 ? 'green' : d < 0 ? 'red' : 'muted'}">${d > 0 ? '+' : ''}${qty(d)}</td></tr>`; }).join('') || '<tr><td colspan="3" class="empty">Chưa bán món nào</td></tr>'}
          </tbody><tfoot><tr><td>Tổng số phần</td><td class="n">${qty(r.totalQty)}</td><td></td></tr></tfoot></table>
        </section>
        <section class="card flush grow" style="min-width:520px">
          <div class="hd"><h2>Nguyên liệu đã dùng</h2><span class="sm muted">Theo công thức so với thực tế · hao hụt cho phép ${pct(r.allowPct)}</span></div>
          <div class="tbl-wrap"><table class="t"><thead><tr><th>Nguyên liệu</th><th class="n">Theo công thức</th><th class="n">Thực tế dùng</th><th class="n">Chênh lệch</th><th class="n">Tồn cuối ngày</th></tr></thead><tbody>
          ${r.rows.map(x => `<tr class="${x.over ? 'warn' : ''}"><td class="b">${esc(x.name)}</td><td class="n">${qty(x.theory)} ${esc(x.unit)}</td><td class="n">${qty(x.actual)} ${esc(x.unit)}</td>
            <td class="n b ${x.over ? 'red' : 'muted'}">${x.diff === 0 ? '0' : (x.diff > 0 ? '+' : '') + qty(x.diff) + ' ' + esc(x.unit)}${x.diffPct != null && x.diff !== 0 ? ` (${pct(x.diffPct)})` : ''}</td><td class="n">${qty(x.left)} ${esc(x.unit)}</td></tr>`).join('') || '<tr><td colspan="5" class="empty">Chưa có nguyên liệu nào được dùng trong ngày</td></tr>'}
          </tbody></table></div>
          ${over.length ? `<div class="note bad" style="border-radius:0">${over.length} nguyên liệu hao hụt vượt mức cho phép: ${over.map(x => esc(x.name)).join(', ')}. Nên kiểm tra lại định lượng hoặc cách pha chế.</div>` : ''}
          <div class="note info" style="border-radius:0">“Thực tế dùng” = theo công thức + huỷ + chênh lệch khi <a href="#/inventory?tab=count">kiểm kho</a>. Kiểm kho cuối ngày để số này chính xác.</div>
        </section>
      </div>`;
  }

  actions(el, {
    print: () => window.print(),
    xls: () => exportXlsx(`San luong ${date}`, [
      { name: 'Mon da ban', columns: ['Món', 'Số phần', 'Tuần trước'], rows: data.sold.map(s => [s.name, s.qty, s.prevQty]) },
      { name: 'Nguyen lieu', columns: ['Nguyên liệu', 'Đơn vị', 'Theo công thức', 'Thực tế', 'Chênh lệch', '% chênh', 'Tồn cuối ngày'], rows: data.rows.map(x => [x.name, x.unit, x.theory, x.actual, x.diff, x.diffPct ?? '', x.left]) },
    ]),
  });
  await load();
}
