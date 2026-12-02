import { api, esc, money, ymd, ym, actions, exportXlsx, pct } from '../core.js';

export async function render(el) {
  let mode = 'day', date = ymd(), month = ym(), data = null;
  el.innerHTML = `
  <div class="row wrap noprint"><h1>Lợi nhuận</h1><div id="tabs"></div><span id="pick"></span>
    <div class="row gap8 ml-auto"><button class="btn" data-act="print">In</button><button class="btn outline" data-act="xls">Xuất Excel</button></div></div>
  <div id="body" class="col gap16"></div>`;

  function head() {
    el.querySelector('#tabs').innerHTML = `<div class="tabs">${[['day', 'Theo ngày'], ['month', 'Theo tháng']].map(([k, l]) => `<button class="${k === mode ? 'on' : ''}" data-act="mode" data-k="${k}">${l}</button>`).join('')}</div>`;
    el.querySelector('#pick').innerHTML = mode === 'day' ? `<input type="date" id="dt" value="${date}" style="width:160px" aria-label="Chọn ngày">` : `<input type="month" id="dt" value="${month}" style="width:160px" aria-label="Chọn tháng">`;
    el.querySelector('#dt').onchange = e => { if (mode === 'day') date = e.target.value; else month = e.target.value; load(); };
  }

  async function load() {
    head();
    data = await api(`/api/reports/profit?mode=${mode}&date=${mode === 'day' ? date : month + '-01'}`);
    const r = data, R = r.revenue;
    const p = v => R ? pct(v * 100 / R) : '—';
    let sr = 0, sc = 0, sp = 0;
    el.querySelector('#body').innerHTML = `
      <div class="kpis">
        <div class="kpi"><span class="l">Doanh thu</span><span class="v">${money(r.revenue)}</span></div>
        <div class="kpi"><span class="l">Tổng chi phí</span><span class="v">${money(r.totalCost)}</span></div>
        <div class="kpi dark"><span class="l">Lợi nhuận ròng</span><span class="v">${money(r.net)}</span></div>
        <div class="kpi"><span class="l">Tỷ suất lợi nhuận</span><span class="v">${pct(r.marginPct)}</span></div>
      </div>
      <div class="row gap16" style="align-items:flex-start;flex-wrap:wrap">
        <section class="card grow" style="min-width:420px">
          <h2 style="margin-bottom:10px">Kết quả kinh doanh · ${esc(r.period)}</h2>
          <div class="pl-line xs muted" style="font-weight:600"><span class="grow">Khoản mục</span><span style="width:130px" class="r">Số tiền</span><span style="width:70px" class="r">% DT</span></div>
          ${r.lines.map(l => `<div class="pl-line ${l.kind}"><span class="grow">${esc(l.label)}</span><span style="width:130px" class="r">${money(l.value)}</span><span style="width:70px" class="r">${p(l.value)}</span></div>`).join('')}
        </section>
        <section class="card flush grow" style="min-width:420px"><div class="hd"><h2>${mode === 'day' ? '14 ngày gần nhất' : '6 tháng gần nhất'}</h2></div>
          <div class="tbl-wrap"><table class="t"><thead><tr><th>${mode === 'day' ? 'Ngày' : 'Tháng'}</th><th class="n">Doanh thu</th><th class="n">Chi phí</th><th class="n">Lợi nhuận</th><th class="n">%</th></tr></thead><tbody>
          ${r.history.map((h, i) => { sr += h.revenue; sc += h.cost; sp += h.profit; return `<tr class="${i === r.history.length - 1 ? 'sel' : h.profit < 0 ? 'warn' : ''}"><td>${esc(h.label)}</td><td class="n">${money(h.revenue)}</td><td class="n">${money(h.cost)}</td><td class="n b ${h.profit < 0 ? 'red' : 'green'}">${money(h.profit)}</td><td class="n">${h.revenue ? pct(h.profit * 100 / h.revenue) : '—'}</td></tr>`; }).join('')}
          </tbody><tfoot><tr><td>Cộng</td><td class="n">${money(sr)}</td><td class="n">${money(sc)}</td><td class="n">${money(sp)}</td><td class="n">${sr ? pct(sp * 100 / sr) : '—'}</td></tr></tfoot></table></div></section>
      </div>
      <div class="note info noprint">Giá vốn tính theo định lượng món × giá nhập kho gần nhất. Lương lấy từ chấm công. Chi phí cố định (mặt bằng, điện nước…) chia đều theo ngày, tính từ ngày đầu tiên bán hàng trên phần mềm – sửa trong <a href="#/expenses">Sổ chi phí</a>.</div>`;
  }

  actions(el, {
    mode: b => { mode = b.dataset.k; load(); },
    print: () => window.print(),
    xls: () => exportXlsx(`Loi nhuan ${data.period}`, [
      { name: 'Ket qua kinh doanh', columns: ['Khoản mục', 'Số tiền', '% doanh thu'], rows: data.lines.map(l => [l.label, l.value, data.revenue ? Math.round(l.value * 1000 / data.revenue) / 10 : 0]) },
      { name: mode === 'day' ? '14 ngay' : '6 thang', columns: ['Kỳ', 'Doanh thu', 'Chi phí', 'Lợi nhuận'], rows: data.history.map(h => [h.label, h.revenue, h.cost, h.profit]) },
    ]),
  });
  await load();
}
