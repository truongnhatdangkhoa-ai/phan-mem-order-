import { api, esc, money, qty, ymd, dmy, dayName, addDays, actions, toast, openPrint, exportXlsx, parseNum, can, P } from '../core.js';

export async function render(el) {
  let date = ymd(addDays(new Date(), 1)), buffer = null, data = null;
  el.innerHTML = `
  <div class="row wrap"><h1>Dự trù nguyên liệu</h1><input type="date" id="d" style="width:160px" aria-label="Ngày cần dự trù"></div>
  <div id="body" class="col gap16"></div>`;
  const di = el.querySelector('#d'); di.value = date; di.onchange = () => { date = di.value; load(); };

  async function load() {
    data = await api(`/api/inv/forecast?date=${date}${buffer != null ? '&buffer=' + buffer : ''}`);
    const r = data;
    buffer = r.bufferPct;
    const buys = r.rows.filter(x => x.buy > 0);
    el.querySelector('#body').innerHTML = `
      <div class="kpis">
        <div class="kpi"><span class="l">Dựa trên</span><span class="v" style="font-size:16px">${r.weeks ? `Trung bình ${r.weeks} ${dayName(r.date)} gần nhất` : r.items.length ? 'Trung bình 7 ngày gần nhất (chưa đủ dữ liệu cùng thứ)' : 'Chưa có dữ liệu bán hàng'}</span></div>
        <div class="kpi"><span class="l">Cộng thêm khách đặt bàn</span><span class="v" style="font-size:16px">${r.resvCount} lượt · ${r.resvPeople} người</span></div>
        <label class="kpi"><span class="l">Dự phòng thêm (%)</span><span class="row gap4"><input id="buf" inputmode="decimal" value="${r.bufferPct}" style="width:80px;font-weight:700"><button class="btn sm" data-act="buf">Tính lại</button></span></label>
        <div class="kpi" style="background:#1C1B19;color:#fff"><span class="l" style="color:#B5B2A8">Ước tính tiền cần mua</span><span class="v">${money(r.totalCost)}</span></div>
      </div>
      <div class="row gap16" style="align-items:flex-start;flex-wrap:wrap">
        <section class="card flush grow" style="min-width:560px">
          <div class="hd"><h2>Nguyên liệu cho ${dayName(r.date)}, ${dmy(r.date)}</h2></div>
          <div class="tbl-wrap"><table class="t"><thead><tr><th>Nguyên liệu</th><th class="n">Cần dùng</th><th class="n">Đang tồn</th><th class="n">Cần mua</th><th class="n">Ước tiền</th><th>Nhà cung cấp</th></tr></thead><tbody>
          ${r.rows.map(x => `<tr class="${x.buy > 0 ? '' : ''}" style="${x.buy > 0 ? '' : 'color:#5C5A54'}"><td class="b">${esc(x.name)}</td><td class="n">${qty(x.need)} ${esc(x.unit)}</td><td class="n">${qty(x.stock)} ${esc(x.unit)}</td>
            <td class="n ${x.buy > 0 ? 'b red' : ''}">${esc(x.buyText)}</td><td class="n b">${x.cost ? money(x.cost) : '—'}</td><td class="sm">${esc(x.supplier) || '—'}</td></tr>`).join('') || '<tr><td colspan="6" class="empty">Chưa có dữ liệu để dự trù. Hãy bán hàng vài ngày và nhập định lượng món.</td></tr>'}
          </tbody></table></div>
        </section>
        <section class="card" style="width:340px;max-width:100%">
          <h2 style="margin-bottom:8px">Món dự kiến bán</h2>
          <table class="t"><thead><tr><th>Món</th><th class="n">TB</th><th class="n">Dự kiến</th></tr></thead><tbody>
          ${r.items.map(i => `<tr><td>${esc(i.name)}</td><td class="n muted">${qty(i.avg, 1)}</td><td class="n b">${qty(i.forecast)}</td></tr>`).join('') || '<tr><td colspan="3" class="muted">—</td></tr>'}
          </tbody></table>
        </section>
      </div>
      <div class="row gap8 wrap" style="justify-content:flex-end">
        <button class="btn outline" data-act="print" ${buys.length ? '' : 'disabled'}>In danh sách đi chợ</button>
        <button class="btn outline" data-act="xls">Xuất Excel</button>
        ${can(P.Admin) ? `<button class="btn primary big" data-act="toReceipt" ${buys.length ? '' : 'disabled'}>Tạo phiếu nhập kho (nháp)</button>` : ''}
      </div>
      <div class="note info">Cách tính: số phần bán trung bình cùng thứ của 4 tuần gần nhất × (1 + khách đặt bàn) × (1 + % dự phòng) → nhân định lượng món → trừ tồn kho → làm tròn theo quy cách mua. Nguyên liệu dưới mức tối thiểu cũng được đề xuất mua.</div>`;
  }

  actions(el, {
    buf: () => { buffer = parseNum(el.querySelector('#buf').value); load(); },
    print: () => openPrint(`/print/forecast?date=${date}&buffer=${buffer}`),
    xls: () => exportXlsx(`Du tru ${date}`, [{ name: 'Can mua', columns: ['Nguyên liệu', 'Đơn vị', 'Cần dùng', 'Đang tồn', 'Cần mua', 'Ước tiền', 'Nhà cung cấp'], rows: data.rows.map(x => [x.name, x.unit, x.need, x.stock, x.buy, x.cost, x.supplier]) }]),
    toReceipt: async () => {
      const r = await api(`/api/inv/forecast/to-receipts?date=${date}&buffer=${buffer}`, { body: {} });
      toast(`Đã tạo phiếu nháp: ${r.codes.join(', ')}`);
      location.hash = '#/inventory?tab=receipts';
    },
  });
  await load();
}
