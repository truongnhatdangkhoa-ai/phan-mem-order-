import { api, esc, actions, toast, modal, mhead, openPrint, confirmBox, parseNum, dmy, hm } from '../core.js';

export async function render(el) {
  let cfg = null, areas = [];
  el.innerHTML = `<div class="row wrap"><h1>Cài đặt quán</h1><span class="sm muted">Chỉ chủ quán / quản lý được sửa</span><button class="btn primary ml-auto" data-act="save">Lưu cài đặt</button></div><div id="body"></div>`;

  async function load() {
    [cfg, areas] = await Promise.all([api('/api/settings'), api('/api/areas')]);
    draw();
  }

  function draw() {
    const s = cfg.settings;
    const chk = (k, l) => `<label class="chk"><input type="checkbox" data-k="${k}" ${s[k] ? 'checked' : ''}>${l}</label>`;
    const inp = (k, l, attrs = '') => `<label class="f">${l}<input data-k="${k}" value="${esc(s[k] ?? '')}" ${attrs}></label>`;
    el.querySelector('#body').innerHTML = `
    <div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(340px,1fr));gap:16px;align-items:start">
      <section class="card col"><h2>Thông tin quán (in trên hoá đơn)</h2>
        ${inp('shopName', 'Tên quán')}${inp('address', 'Địa chỉ')}${inp('phone', 'Số điện thoại')}${inp('wifi', 'Wi-Fi in cuối hoá đơn', 'placeholder="Tên mạng · mật khẩu"')}</section>

      <section class="card col"><h2>Khu vực &amp; bàn</h2>
        ${areas.map(a => `<div class="row" style="border:1px solid var(--line);border-radius:10px;padding:8px 12px"><b class="grow">${esc(a.name)}</b><span class="sm muted">${a.tables.length} bàn</span><button class="btn sm" data-act="area" data-id="${a.id}">Sửa bàn</button></div>`).join('')}
        <button class="btn" style="border-style:dashed" data-act="addArea">+ Thêm khu vực</button>
        <div class="note info" style="align-items:flex-start;flex-direction:column">Mỗi bàn có một mã QR riêng để khách gọi món.
          <button class="btn dark sm" data-act="qrAll">In mã QR tất cả bàn</button></div></section>

      <section class="card col"><h2>Thuế, phí &amp; làm tròn</h2>
        <div class="row">${inp('vatPct', 'VAT (%)', 'inputmode="decimal"')}${inp('servicePct', 'Phí dịch vụ (%)', 'inputmode="decimal"')}</div>
        <label class="f">Làm tròn tổng tiền<select data-k="roundTo">${[[0, 'Không làm tròn'], [100, 'Đến 100đ'], [500, 'Đến 500đ'], [1000, 'Đến 1.000đ']].map(([v, l]) => `<option value="${v}" ${s.roundTo === v ? 'selected' : ''}>${l}</option>`).join('')}</select></label>
        ${inp('memberDiscountPct', 'Giảm giá thẻ thành viên (%)', 'inputmode="decimal"')}</section>

      <section class="card col"><h2>Thanh toán chuyển khoản (VietQR)</h2>
        <label class="f">Ngân hàng<select data-k="bankBin"><option value="">— Chọn ngân hàng —</option>${cfg.banks.map(b => `<option value="${b.bin}" ${b.bin === s.bankBin ? 'selected' : ''}>${esc(b.name)}</option>`).join('')}</select></label>
        ${inp('bankAccount', 'Số tài khoản')}${inp('bankOwner', 'Tên chủ tài khoản')}
        <span class="xs muted">Mã QR trên hoá đơn và trên điện thoại khách tự điền số tiền + số hoá đơn. Khách quét bằng bất kỳ app ngân hàng nào.</span></section>

      <section class="card col"><h2>Order điện thoại &amp; đặt bàn</h2>
        ${chk('qrOrderEnabled', 'Cho khách gọi món qua mã QR')}
        ${chk('qrAutoAccept', 'Tự gửi bếp, không cần thu ngân xác nhận')}
        ${chk('customerCanCancel', 'Cho khách tự huỷ khi quán chưa xác nhận')}
        ${chk('onlineBooking', 'Nhận đặt bàn online')}
        <div class="row">${inp('holdMinutes', 'Giữ bàn sau giờ hẹn (phút)', 'inputmode="numeric"')}${inp('wasteAllowPct', 'Hao hụt cho phép (%)', 'inputmode="decimal"')}${inp('forecastBufferPct', 'Dự phòng dự trù (%)', 'inputmode="decimal"')}</div></section>

      <section class="card col"><h2>Mạng &amp; địa chỉ cho điện thoại</h2>
        <div class="sm">Địa chỉ đang dùng trong mã QR: <b>${esc(cfg.baseUrl)}</b></div>
        <div class="xs muted">IP của máy này: ${cfg.lanIps.map(esc).join(', ') || 'không tìm thấy'} · cổng ${cfg.port}. Điện thoại khách phải bắt cùng Wi-Fi. Lần đầu chạy, Windows có thể hỏi cho phép mạng – hãy chọn “Allow”.</div>
        ${inp('publicBaseUrl', 'Địa chỉ cố định (không bắt buộc)', `placeholder="Ví dụ: http://192.168.1.10:${cfg.port}"`)}
        <span class="xs muted">Nên đặt IP tĩnh cho máy quầy trong router để mã QR in ra dùng lâu dài.</span></section>

      <section class="card col"><h2>Sao lưu dữ liệu</h2>
        <div class="row"><label class="f grow">Tự sao lưu mỗi ngày lúc (giờ)<input data-k="backupHour" inputmode="numeric" value="${s.backupHour}"></label></div>
        <div class="sm">Lần sao lưu gần nhất: <b>${s.lastBackup ? hm(s.lastBackup) + ' ' + dmy(s.lastBackup) : 'chưa có'}</b></div>
        <div class="row gap8"><button class="btn" data-act="backup">Sao lưu ngay</button><button class="btn" data-act="backups">Xem bản sao lưu</button></div>
        <hr style="border:0;border-top:1px solid var(--line);width:100%">
        <div class="sm"><b>Bắt đầu dùng thật:</b> xoá toàn bộ hoá đơn, đặt bàn, chấm công, lịch sử kho đã thử. Giữ lại thực đơn, bàn, nhân viên, nguyên liệu.</div>
        <button class="btn danger" data-act="reset">Xoá dữ liệu bán hàng thử…</button></section>
    </div>`;
  }

  function collect() {
    const s = { ...cfg.settings };
    el.querySelectorAll('[data-k]').forEach(i => {
      const k = i.dataset.k;
      if (i.type === 'checkbox') s[k] = i.checked;
      else if (['vatPct', 'servicePct', 'memberDiscountPct', 'wasteAllowPct', 'forecastBufferPct'].includes(k)) s[k] = parseNum(i.value);
      else if (['roundTo', 'holdMinutes', 'backupHour'].includes(k)) s[k] = parseInt(i.value, 10) || 0;
      else s[k] = i.value;
    });
    return s;
  }

  async function areaDialog(a) {
    const r = await modal(`${mhead('Khu vực: ' + a.name)}
      <div class="row"><label class="f grow">Tên khu vực<input id="an" value="${esc(a.name)}"></label><button class="btn" id="ren" style="align-self:flex-end">Đổi tên</button></div>
      <table class="t"><thead><tr><th>Bàn</th><th class="n">Số chỗ</th><th></th></tr></thead><tbody>
      ${a.tables.map(t => `<tr><td><input data-n="${t.id}" value="${esc(t.name)}" style="height:34px"></td><td class="n"><input data-s="${t.id}" value="${t.seats}" inputmode="numeric" style="width:70px;height:34px"></td>
        <td class="r nowrap"><button class="btn sm" data-qr="${t.id}">In QR</button> <button class="btn sm" data-tok="${t.id}" title="Tạo mã QR mới (mã cũ hết hiệu lực)">Đổi mã QR</button> <button class="btn sm danger" data-del="${t.id}">Xoá</button></td></tr>`).join('')}
      </tbody></table>
      <div class="row"><label class="f grow">Thêm nhiều bàn<input id="cnt" type="number" min="1" value="1"></label><label class="f grow">Số chỗ mỗi bàn<input id="seats" type="number" min="1" value="4"></label><button class="btn" id="add" style="align-self:flex-end">+ Thêm bàn</button></div>
      <div class="mf"><button class="btn danger" id="delA">Xoá khu vực</button><button class="btn" data-close>Đóng</button><button class="btn primary" id="saveT">Lưu tên &amp; số chỗ</button></div>`,
      {
        wide: true, onOpen: (bx, close) => {
          const wrap = fn => async () => { try { await fn(); } catch (e) { toast(e.message, true); } };
          bx.querySelector('#ren').onclick = wrap(async () => { await api(`/api/areas/${a.id}`, { method: 'PUT', body: { name: bx.querySelector('#an').value, sort: 0 } }); toast('Đã đổi tên'); close('reload'); });
          bx.querySelector('#add').onclick = wrap(async () => { await api('/api/tables/bulk', { body: { areaId: a.id, count: +bx.querySelector('#cnt').value, seats: +bx.querySelector('#seats').value } }); toast('Đã thêm bàn'); close('reopen'); });
          bx.querySelector('#saveT').onclick = wrap(async () => {
            for (const t of a.tables) {
              const n = bx.querySelector(`[data-n="${t.id}"]`).value, s = +bx.querySelector(`[data-s="${t.id}"]`).value;
              if (n !== t.name || s !== t.seats) await api(`/api/tables/${t.id}`, { method: 'PUT', body: { areaId: a.id, name: n, seats: s, sort: t.sort } });
            }
            toast('Đã lưu'); close('reload');
          });
          bx.querySelector('#delA').onclick = wrap(async () => { await api(`/api/areas/${a.id}`, { method: 'DELETE' }); close('reload'); });
          bx.querySelectorAll('[data-qr]').forEach(b => b.onclick = () => openPrint(`/print/qr-tables?tableId=${b.dataset.qr}`));
          bx.querySelectorAll('[data-tok]').forEach(b => b.onclick = wrap(async () => { if (await confirmBox('Tạo mã QR mới cho bàn này? Mã QR cũ đã in sẽ không dùng được nữa.', 'Tạo mã mới')) { await api(`/api/tables/${b.dataset.tok}/new-token`, { body: {} }); toast('Đã đổi mã – nhớ in lại QR'); } }));
          bx.querySelectorAll('[data-del]').forEach(b => b.onclick = wrap(async () => { await api(`/api/tables/${b.dataset.del}`, { method: 'DELETE' }); close('reopen'); }));
        }
      });
    if (r) { await load(); if (r === 'reopen') areaDialog(areas.find(x => x.id === a.id)); }
  }

  actions(el, {
    save: async () => { cfg.settings = await api('/api/settings', { method: 'PUT', body: collect() }); toast('Đã lưu cài đặt'); await load(); },
    area: b => areaDialog(areas.find(a => a.id === +b.dataset.id)),
    addArea: async () => {
      const name = await modal(`${mhead('Thêm khu vực')}<label class="f">Tên khu vực<input id="v" placeholder="Ví dụ: Tầng 3"></label><div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Thêm</button></div>`,
        { onOpen: (bx, close) => bx.querySelector('#ok').onclick = () => close(bx.querySelector('#v').value) });
      if (!name) return;
      const a = await api('/api/areas', { body: { name, sort: 0 } });
      await load(); areaDialog(areas.find(x => x.id === a.id));
    },
    qrAll: () => openPrint('/print/qr-tables'),
    backup: async () => { const r = await api('/api/backup', { body: {} }); toast('Đã sao lưu: ' + r.file.split(/[\\/]/).pop()); await load(); },
    backups: async () => {
      const r = await api('/api/backups');
      await modal(`${mhead('Bản sao lưu')}<div class="sm">Thư mục: <b>${esc(r.folder)}</b></div>
        <table class="t"><thead><tr><th>Tệp</th><th>Thời gian</th><th class="n">Dung lượng</th></tr></thead><tbody>${(r.files || []).map(f => `<tr><td>${esc(f.name)}</td><td>${hm(f.time)} ${dmy(f.time)}</td><td class="n">${Math.round(f.size / 1024)} KB</td></tr>`).join('') || '<tr><td colspan="3">Chưa có</td></tr>'}</tbody></table>
        <p class="xs muted" style="margin:0">Khôi phục: tắt phần mềm, chép tệp sao lưu vào thư mục data và đổi tên thành quan.db.</p><div class="mf"><button class="btn primary" data-close>Đóng</button></div>`);
    },
    reset: async () => {
      const v = await modal(`${mhead('Xoá dữ liệu bán hàng thử')}
        <div class="note bad">Sẽ xoá tất cả hoá đơn, order điện thoại, nhật ký huỷ, đặt bàn, chấm công, phiếu nhập và lịch sử kho. Phần mềm tự sao lưu trước khi xoá.</div>
        <label class="f">Mã PIN của bạn<input id="p" type="password" inputmode="numeric"></label><label class="f">Gõ chữ XOA để xác nhận<input id="c"></label>
        <div class="mf"><button class="btn" data-close>Huỷ</button><button class="btn danger fill" id="ok">Xoá dữ liệu</button></div>`,
        { onOpen: (bx, close) => bx.querySelector('#ok').onclick = () => close({ pin: bx.querySelector('#p').value, confirm: bx.querySelector('#c').value }) });
      if (!v) return;
      await api('/api/admin/reset-sales', { body: v }); toast('Đã xoá dữ liệu bán hàng thử');
    },
  });
  await load();
}
