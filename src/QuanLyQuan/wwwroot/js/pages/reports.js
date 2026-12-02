import { api, esc, money, num, qty, ymd, dmy, addDays, actions, exportXlsx, pct } from '../core.js';

export async function render(el) {
  let mode = 'today', from = ymd(), to = ymd(), data = null;
  el.innerHTML = `
  <div class="row wrap noprint"><h1>Báo cáo doanh thu</h1>
    <div class="pills" id="modes"></div>
    <div class="row gap4 hidden" id="custom"><input type="date" id="f" style="width:150px"><span>–</span><input type="date" id="t" style="width:150px"></div>
    <div class="row gap8 ml-auto"><button class="btn" data-act="print">In</button><button class="btn outline" data-act="xls">Xuất Excel</button></div></div>
  <div id="body" class="col gap16"></div>`;
  const f = el.querySelector('#f'), t = el.querySelector('#t');
  f.onchange = t.onchange = () => { from = f.value; to = t.value < f.value ? f.value : t.value; load(); };

  function setMode(m) {
    mode = m;
    const now = new Date();
    if (m === 'today') from = to = ymd(now);
    if (m === 'yesterday') from = to = ymd(addDays(now, -1));
    if (m === '7d') { from = ymd(addDays(now, -6)); to = ymd(now); }
    if (m === 'month') { from = ymd(new Date(now.getFullYear(), now.getMonth(), 1)); to = ymd(now); }
    if (m === 'lastmonth') { from = ymd(new Date(now.getFullYear(), now.getMonth() - 1, 1)); to = ymd(new Date(now.getFullYear(), now.getMonth(), 0)); }
    f.value = from; t.value = to;
    el.querySelector('#custom').classList.toggle('hidden', m !== 'custom');
    el.querySelector('#modes').innerHTML = [['today', 'Hôm nay'], ['yesterday', 'Hôm qua'], ['7d', '7 ngày'], ['month', 'Tháng này'], ['lastmonth', 'Tháng trước'], ['custom', 'Tuỳ chọn…']]
      .map(([k, l]) => `<button class="pill ${k === mode ? 'on' : ''}" data-act="mode" data-k="${k}">${l}</button>`).join('');
  }

  async function load() {
    data = await api(`/api/reports/revenue?from=${from}&to=${to}`);
    const r = data, T = r.revenue || 1;
    const p = v => pct(v * 100 / T);
    const cmp = r.changePct == null ? 'Chưa có số liệu kỳ trước' : `${r.changePct >= 0 ? '+' : ''}${pct(r.changePct)} so với ${from === to ? 'cùng thứ tuần trước' : 'kỳ trước'}`;
    el.querySelector('#body').innerHTML = `
      <div class="sm muted">Từ ${dmy(r.from)} đến ${dmy(r.to)}</div>
      <div class="kpis">
        <div class="kpi"><span class="l">Doanh thu</span><span class="v">${money(r.revenue)}</span><span class="s ${r.changePct < 0 ? 'red' : 'green'}">${cmp}</span></div>
        <div class="kpi"><span class="l">Số hoá đơn</span><span class="v">${num(r.bills)}</span><span class="s">Khách: ${num(r.guests)} người</span></div>
        <div class="kpi"><span class="l">Trung bình / hoá đơn</span><span class="v">${money(r.avgBill)}</span><span class="s">${r.guests ? money(r.avgGuest) + ' / khách' : ''}</span></div>
        <div class="kpi"><span class="l">Order qua điện thoại</span><span class="v">${r.phoneBills} / ${r.bills}</span><span class="s">${r.bills ? pct(r.phoneBills * 100 / r.bills) + ' số hoá đơn' : ''}</span></div>
      </div>
      <div class="row gap16" style="align-items:flex-start;flex-wrap:wrap">
        <div class="col gap16 grow" style="min-width:340px">
          <section class="card flush"><div class="hd"><h2>Theo khung giờ</h2></div><table class="t"><thead><tr><th>Khung giờ</th><th class="n">Hoá đơn</th><th class="n">Doanh thu</th><th class="n">%</th></tr></thead><tbody>
            ${r.byHour.map(h => `<tr><td>${h.label}</td><td class="n">${h.bills}</td><td class="n b">${money(h.revenue)}</td><td class="n">${p(h.revenue)}</td></tr>`).join('')}
            </tbody><tfoot><tr><td>Cộng</td><td class="n">${r.bills}</td><td class="n">${money(r.revenue)}</td><td class="n">100%</td></tr></tfoot></table></section>
          <section class="card flush"><div class="hd"><h2>Theo hình thức thanh toán</h2></div><table class="t"><thead><tr><th>Hình thức</th><th class="n">Hoá đơn</th><th class="n">Số tiền</th><th class="n">%</th></tr></thead><tbody>
            ${r.byPay.map(h => `<tr><td>${h.label}</td><td class="n">${h.bills}</td><td class="n b">${money(h.revenue)}</td><td class="n">${p(h.revenue)}</td></tr>`).join('')}</tbody></table></section>
          <section class="card"><div class="row between"><span>Món bị huỷ trong kỳ</span><b>${r.cancelCount} lần · ${money(r.cancelAmount)}</b></div></section>
        </div>
        <section class="card flush grow" style="min-width:380px"><div class="hd"><h2>Theo món</h2></div><div class="tbl-wrap"><table class="t"><thead><tr><th>Món</th><th class="n">SL bán</th><th class="n">Đơn giá</th><th class="n">Thành tiền</th><th class="n">%</th></tr></thead><tbody>
          ${r.byItem.map(i => `<tr><td>${esc(i.name)}</td><td class="n">${qty(i.qty)}</td><td class="n">${num(i.price)}</td><td class="n b">${num(i.amount)}</td><td class="n">${p(i.amount)}</td></tr>`).join('') || '<tr><td colspan="5" class="empty">Chưa bán món nào</td></tr>'}
          ${r.discount ? `<tr><td class="red">Giảm giá (thẻ thành viên, khuyến mãi)</td><td></td><td></td><td class="n red">−${num(r.discount)}</td><td class="n red">−${p(r.discount)}</td></tr>` : ''}
          ${r.fees ? `<tr><td>Phí dịch vụ, VAT, làm tròn</td><td></td><td></td><td class="n">${num(r.fees)}</td><td class="n">${p(r.fees)}</td></tr>` : ''}
          </tbody><tfoot><tr><td colspan="3">Doanh thu thực thu</td><td class="n">${money(r.revenue)}</td><td class="n">100%</td></tr></tfoot></table></div></section>
      </div>`;
  }

  actions(el, {
    mode: b => { setMode(b.dataset.k); if (b.dataset.k !== 'custom') load(); },
    print: () => window.print(),
    xls: () => exportXlsx(`Bao cao doanh thu ${from} den ${to}`, [
      { name: 'Tong hop', columns: ['Chỉ số', 'Giá trị'], rows: [['Doanh thu', data.revenue], ['Số hoá đơn', data.bills], ['Số khách', data.guests], ['TB / hoá đơn', data.avgBill], ['Order qua điện thoại', data.phoneBills], ['Giảm giá', data.discount], ['Huỷ món (tiền)', data.cancelAmount]] },
      { name: 'Theo khung gio', columns: ['Khung giờ', 'Hoá đơn', 'Doanh thu'], rows: data.byHour.map(h => [h.label, h.bills, h.revenue]) },
      { name: 'Thanh toan', columns: ['Hình thức', 'Hoá đơn', 'Số tiền'], rows: data.byPay.map(h => [h.label, h.bills, h.revenue]) },
      { name: 'Theo mon', columns: ['Món', 'SL bán', 'Đơn giá', 'Thành tiền'], rows: data.byItem.map(i => [i.name, i.qty, i.price, i.amount]) },
    ]),
  });
  setMode('today');
  await load();
}
