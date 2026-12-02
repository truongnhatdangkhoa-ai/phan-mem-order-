import { api, esc, money, num, qty, hm, dm, ymd, ym, addDays, dayName, actions, toast, modal, mhead, parseMoney, tabs, badge, P, exportXlsx, localInput, confirmBox, state } from '../core.js';

const PERMS = [[P.Order, 'Gọi món, nhận order điện thoại'], [P.Pay, 'Thanh toán, in hoá đơn'], [P.CancelSent, 'Giảm giá, huỷ món đã gửi bếp'], [P.EditMenu, 'Sửa thực đơn, giá, định lượng'], [P.ViewReports, 'Xem báo cáo, lợi nhuận, sản lượng'], [P.Admin, 'Quản trị: nhân viên, kho, chi phí, cài đặt']];
const ROLES = { 'Chủ quán': 63, 'Quản lý': 31, 'Thu ngân': 3, 'Phục vụ': 1, 'Pha chế': 1, 'Bếp': 1 };
const ST = { on: ['Đang trong ca', 'ok'], late: ['Chưa chấm công', 'warn'], off: ['Nghỉ / chưa tới ca', 'gray'], done: ['Đã về', 'gray'], inactive: ['Đã nghỉ việc', 'gray'] };
const SHIFTS = [['Sáng', '06:00', '14:00'], ['Chiều', '14:00', '22:00'], ['Hành chính', '08:00', '17:00'], ['Gãy', '10:00', '20:00']];

export async function render(el) {
  let tab = 'list', staff = [], selId = null;
  let weekStart = monday(new Date());
  let tsFrom = ymd(addDays(new Date(), -6)), tsTo = ymd(), month = ym();
  el.innerHTML = `<div class="row wrap"><h1>Nhân viên</h1><div id="tabs"></div><div class="row gap8 ml-auto" id="tools"></div></div><div id="body"></div>`;

  async function draw() {
    el.querySelector('#tabs').innerHTML = tabs([['list', 'Danh sách'], ['shift', 'Lịch ca'], ['time', 'Chấm công'], ['pay', 'Bảng lương']], tab);
    const tools = el.querySelector('#tools'), body = el.querySelector('#body');
    tools.innerHTML = '';
    staff = await api('/api/staff');
    if (tab === 'list') {
      tools.innerHTML = '<button class="btn primary" data-act="new">+ Thêm nhân viên</button>';
      body.innerHTML = `<div class="split"><div class="grow card flush tbl-wrap"><table class="t"><thead><tr><th>Họ tên</th><th>Vai trò</th><th>Điện thoại</th><th>Ca hôm nay</th><th class="n">Lương / giờ</th><th>Trạng thái</th></tr></thead><tbody>
        ${staff.map(s => `<tr class="click ${s.id === selId ? 'sel' : ''}" data-act="sel" data-id="${s.id}"><td class="b">${esc(s.name)}</td><td>${esc(s.role)}</td><td>${esc(s.phone) || '—'}</td><td>${esc(s.shift)}</td><td class="n">${money(s.hourlyWage)}</td><td>${badge(...ST[s.status])}${s.clockIn ? `<div class="xs muted">vào ${hm(s.clockIn)}</div>` : ''}</td></tr>`).join('')}
        </tbody></table></div><aside class="side" id="ed"></aside></div>`;
      drawEdit();
    } else if (tab === 'shift') {
      const shifts = await api(`/api/shifts?from=${ymd(weekStart)}`);
      const days = [...Array(7)].map((_, k) => addDays(weekStart, k));
      tools.innerHTML = `<button class="btn sm" data-act="wprev">‹ Tuần trước</button><span class="b">${dm(days[0])} – ${dm(days[6])}</span><button class="btn sm" data-act="wnext">Tuần sau ›</button>`;
      body.innerHTML = `<div class="card flush tbl-wrap"><table class="t"><thead><tr><th>Nhân viên</th>${days.map(d => `<th class="c">${dayName(d)}<div class="xs">${dm(d)}</div></th>`).join('')}</tr></thead><tbody>
        ${staff.filter(s => s.active).map(s => `<tr><td class="b">${esc(s.name)}<div class="xs muted">${esc(s.role)}</div></td>${days.map(d => {
        const x = shifts.find(z => z.staffId === s.id && ymd(z.date) === ymd(d));
        return `<td style="padding:4px"><button class="shift-cell ${x ? (x.label === 'Nghỉ' ? 'off' : 'on') : ''}" style="width:100%" data-act="cell" data-s="${s.id}" data-d="${ymd(d)}">${x ? (x.label === 'Nghỉ' ? 'Nghỉ' : `${esc(x.label)}<br>${esc(x.start)}–${esc(x.end)}`) : '+'}</button></td>`;
      }).join('')}</tr>`).join('')}</tbody></table></div>
        <p class="sm muted">Bấm vào ô để xếp ca. Trạng thái “Chưa chấm công” hiện khi đến giờ ca mà nhân viên chưa bấm Vào ca.</p>`;
    } else if (tab === 'time') {
      const list = await api(`/api/timesheet?from=${tsFrom}&to=${tsTo}`);
      tools.innerHTML = `<label class="row gap4 sm">Từ<input type="date" id="tf" value="${tsFrom}" style="width:150px"></label><label class="row gap4 sm">đến<input type="date" id="tt" value="${tsTo}" style="width:150px"></label><button class="btn primary" data-act="addTime">+ Thêm giờ công</button>`;
      tools.querySelector('#tf').onchange = e => { tsFrom = e.target.value; draw(); };
      tools.querySelector('#tt').onchange = e => { tsTo = e.target.value; draw(); };
      const total = list.reduce((a, x) => a + x.hours, 0);
      body.innerHTML = `<div class="card flush tbl-wrap"><table class="t"><thead><tr><th>Nhân viên</th><th>Ngày</th><th>Vào ca</th><th>Ra ca</th><th class="n">Số giờ</th><th></th></tr></thead><tbody>
        ${list.map(x => `<tr><td class="b">${esc(x.name)}</td><td>${dayName(x.in)} ${dm(x.in)}</td><td>${hm(x.in)}</td><td>${x.out ? hm(x.out) : '<span class="badge ok">Đang trong ca</span>'}</td><td class="n">${qty(x.hours, 2)}</td><td class="r"><button class="btn sm" data-act="editTime" data-id="${x.id}">Sửa</button></td></tr>`).join('') || '<tr><td colspan="6" class="empty">Chưa có giờ công</td></tr>'}
        </tbody><tfoot><tr><td colspan="4">Tổng</td><td class="n">${qty(total, 2)} giờ</td><td></td></tr></tfoot></table></div>`;
      body._list = list;
    } else if (tab === 'pay') {
      const r = await api(`/api/payroll?month=${month}`);
      tools.innerHTML = `<input type="month" id="mo" value="${month}" style="width:170px" aria-label="Tháng"><button class="btn outline" data-act="xlsPay">Xuất Excel</button>`;
      tools.querySelector('#mo').onchange = e => { month = e.target.value; draw(); };
      body.innerHTML = `<div class="card flush tbl-wrap"><table class="t"><thead><tr><th>Nhân viên</th><th>Vai trò</th><th class="n">Số ngày làm</th><th class="n">Số giờ</th><th class="n">Lương / giờ</th><th class="n">Thành tiền</th></tr></thead><tbody>
        ${r.rows.map(x => `<tr><td class="b">${esc(x.name)}${x.open ? ' <span class="badge ok">đang trong ca</span>' : ''}</td><td>${esc(x.role)}</td><td class="n">${x.days}</td><td class="n">${qty(x.hours, 2)}</td><td class="n">${money(x.hourlyWage)}</td><td class="n b">${money(x.amount)}</td></tr>`).join('')}
        </tbody><tfoot><tr><td colspan="5">Tổng lương tháng</td><td class="n">${money(r.total)}</td></tr></tfoot></table></div>
        <p class="sm muted">Lương = số giờ chấm công × lương theo giờ. Sửa giờ công ở tab Chấm công nếu nhân viên quên bấm.</p>`;
      body._pay = r;
    }
  }

  function drawEdit() {
    const box = el.querySelector('#ed');
    const s = selId === 'new' ? { id: 0, name: '', phone: '', role: 'Phục vụ', perms: 1, hourlyWage: 0, active: true } : staff.find(x => x.id === selId);
    if (!s) { box.innerHTML = '<div class="muted sm">Chọn nhân viên để xem và sửa.</div>'; return; }
    box.innerHTML = `
      <h2>${s.id ? esc(s.name) : 'Nhân viên mới'}</h2>
      <label class="f">Họ tên<input id="n" value="${esc(s.name)}"></label>
      <div class="row"><label class="f grow">Vai trò<select id="r">${Object.keys(ROLES).map(r => `<option ${r === s.role ? 'selected' : ''}>${r}</option>`).join('')}</select></label><label class="f grow">Điện thoại<input id="ph" value="${esc(s.phone)}"></label></div>
      <div class="row"><label class="f grow">Mã PIN đăng nhập${s.id ? ' (để trống = giữ nguyên)' : ''}<input id="pin" type="password" inputmode="numeric" autocomplete="new-password" placeholder="${s.id ? '••••' : '4–8 chữ số'}"></label><label class="f grow">Lương / giờ<input id="w" inputmode="numeric" value="${num(s.hourlyWage)}"></label></div>
      <div class="b sm">Quyền được làm</div>
      <div class="col" style="gap:0" id="perms">${PERMS.map(([v, l]) => `<label class="chk"><input type="checkbox" value="${v}" ${s.perms & v ? 'checked' : ''}>${l}</label>`).join('')}</div>
      <label class="chk"><input type="checkbox" id="act" ${s.active ? 'checked' : ''}>Đang làm việc</label>
      <button class="btn primary big" data-act="save">Lưu thay đổi</button>`;
    box.querySelector('#r').onchange = e => box.querySelectorAll('#perms input').forEach(i => i.checked = (ROLES[e.target.value] & +i.value) !== 0);
  }

  async function shiftDialog(staffId, date) {
    const v = await modal(`${mhead('Xếp ca ' + date.split('-').reverse().join('/'))}
      <div class="choice" id="q">${SHIFTS.map(([l, a, b]) => `<button data-l="${l}" data-a="${a}" data-b="${b}">${l} ${a}–${b}</button>`).join('')}<button data-l="Nghỉ">Nghỉ</button></div>
      <div class="row"><label class="f grow">Tên ca<input id="l" placeholder="Ví dụ: Sáng"></label><label class="f grow">Bắt đầu<input type="time" id="a"></label><label class="f grow">Kết thúc<input type="time" id="b"></label></div>
      <div class="mf"><button class="btn danger" id="del">Xoá ca</button><button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
      {
        onOpen: (bx, close) => {
          bx.querySelectorAll('#q button').forEach(b => b.onclick = () => close({ label: b.dataset.l, start: b.dataset.a || '', end: b.dataset.b || '' }));
          bx.querySelector('#ok').onclick = () => close({ label: bx.querySelector('#l').value || 'Ca', start: bx.querySelector('#a').value, end: bx.querySelector('#b').value });
          bx.querySelector('#del').onclick = () => close({ label: '', start: '', end: '' });
        }
      });
    if (!v) return;
    await api('/api/shifts', { body: { staffId, date, ...v } });
    draw();
  }

  async function timeDialog(x) {
    const v = await modal(`${mhead(x ? 'Sửa giờ công' : 'Thêm giờ công')}
      <label class="f">Nhân viên<select id="s" ${x ? 'disabled' : ''}>${staff.map(s => `<option value="${s.id}" ${x?.staffId === s.id ? 'selected' : ''}>${esc(s.name)}</option>`).join('')}</select></label>
      <div class="row"><label class="f grow">Vào ca<input type="datetime-local" id="i" value="${x ? localInput(x.in) : localInput(new Date())}"></label><label class="f grow">Ra ca<input type="datetime-local" id="o" value="${x?.out ? localInput(x.out) : ''}"></label></div>
      <div class="mf">${x ? '<button class="btn danger" id="del">Xoá</button>' : ''}<button class="btn" data-close>Huỷ</button><button class="btn primary" id="ok">Lưu</button></div>`,
      {
        onOpen: (bx, close) => {
          bx.querySelector('#ok').onclick = () => close({ staffId: +bx.querySelector('#s').value, in: bx.querySelector('#i').value, out: bx.querySelector('#o').value || null });
          const d = bx.querySelector('#del'); if (d) d.onclick = () => close('del');
        }
      });
    if (!v) return;
    if (v === 'del') { if (await confirmBox('Xoá giờ công này?', 'Xoá', true)) await api(`/api/timesheet/${x.id}`, { method: 'DELETE' }); }
    else if (x) await api(`/api/timesheet/${x.id}`, { method: 'PUT', body: v });
    else await api('/api/timesheet', { body: v });
    draw();
  }

  actions(el, {
    tab: b => { tab = b.dataset.k; draw(); },
    sel: b => { selId = +b.dataset.id; el.querySelectorAll('tr.sel').forEach(r => r.classList.remove('sel')); b.classList.add('sel'); drawEdit(); },
    new: () => { selId = 'new'; drawEdit(); el.querySelector('#n')?.focus(); },
    save: async () => {
      const box = el.querySelector('#ed');
      const perms = [...box.querySelectorAll('#perms input:checked')].reduce((a, i) => a | +i.value, 0);
      const body = { name: box.querySelector('#n').value, phone: box.querySelector('#ph').value, role: box.querySelector('#r').value, perms, hourlyWage: parseMoney(box.querySelector('#w').value), active: box.querySelector('#act').checked, pin: box.querySelector('#pin').value || null };
      if (selId === 'new') { const r = await api('/api/staff', { body }); selId = r.id; }
      else await api(`/api/staff/${selId}`, { method: 'PUT', body });
      if (selId === state.me.id) { const me = await api('/api/me'); state.me = me.staff; }
      toast('Đã lưu'); draw();
    },
    wprev: () => { weekStart = addDays(weekStart, -7); draw(); },
    wnext: () => { weekStart = addDays(weekStart, 7); draw(); },
    cell: b => shiftDialog(+b.dataset.s, b.dataset.d),
    addTime: () => timeDialog(null),
    editTime: b => timeDialog(el.querySelector('#body')._list.find(x => x.id === +b.dataset.id)),
    xlsPay: () => { const r = el.querySelector('#body')._pay; return exportXlsx(`Bang luong ${month}`, [{ name: 'Bang luong', columns: ['Nhân viên', 'Vai trò', 'Số ngày', 'Số giờ', 'Lương/giờ', 'Thành tiền'], rows: r.rows.map(x => [x.name, x.role, x.days, x.hours, x.hourlyWage, x.amount]) }]); },
  });
  await draw();
}

function monday(d) { const x = new Date(d); x.setHours(0, 0, 0, 0); x.setDate(x.getDate() - ((x.getDay() + 6) % 7)); return x; }
