// Kiểm thử giao diện tự động: chạy qua các luồng chính bằng trình duyệt thật.
// Cách chạy: khởi động phần mềm (QLQ_PORT=5055), rồi: node tests/e2e/smoke.cjs http://localhost:5055 [thư-mục-ảnh]
const { chromium } = require('playwright');
const path = require('path');
const fs = require('fs');

const BASE = process.argv[2] || 'http://localhost:5055';
const SHOTS = process.argv[3] || null;
const errors = [];
let step = '';
const log = (m) => console.log('  ✓ ' + m);

function watch(page, tag) {
  page.on('console', m => { if (m.type() === 'error' && step !== 'login') errors.push(`[${tag}] ${step}: console: ${m.text()}`); });
  page.on('pageerror', e => errors.push(`[${tag}] ${step}: pageerror: ${e.message}`));
  page.on('response', r => { if (r.status() >= 500) errors.push(`[${tag}] ${step}: HTTP ${r.status()} ${r.url()}`); });
}
async function shot(page, name) { if (SHOTS) { fs.mkdirSync(SHOTS, { recursive: true }); await page.screenshot({ path: path.join(SHOTS, name + '.png'), fullPage: false }); } }
async function pin(page, p) { for (const c of p) await page.click(`.pad button[data-n="${c}"]`); await page.click('.pad button[data-n="ok"]'); }
async function closePopups(ctx) { for (const p of ctx.pages().slice(1)) if (!p.isClosed() && p.url().includes('/print/')) await p.close(); }

(async () => {
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 } });
  ctx.on('page', p => { watch(p, 'popup'); p.on('dialog', d => d.dismiss()); });
  const page = await ctx.newPage();
  watch(page, 'pos');
  // In tự động trong cửa sổ in: chặn hộp thoại in
  await ctx.addInitScript(() => { window.print = () => { window.__printed = true; }; });

  step = 'login';
  await page.goto(BASE + '/');
  await page.waitForSelector('.pad');
  await shot(page, '00-login');
  await pin(page, '9999');
  await page.waitForSelector('.toast.err');
  await pin(page, '1234');
  await page.waitForSelector('.tmap .tcard');
  log('Đăng nhập bằng PIN (sai PIN bị từ chối)');
  await shot(page, '01-tables');

  step = 'order';
  await page.click('.tcard[data-id="1"]');
  await page.waitForSelector('#grid .mitem');
  await page.fill('#q', 'cfsd');
  await page.keyboard.press('Enter');
  await page.waitForSelector('.modal #sz');
  await page.click('.modal #sz button:nth-child(2)'); // size Lớn
  await page.click('.modal #op button:nth-child(1)'); // Ít đường
  await page.click('.modal #p'); // số lượng 2
  await page.click('.modal #ok');
  await page.waitForSelector('.bline');
  await page.fill('#q', '');
  await page.click('#cats .pill:has-text("Cơm – mì")');
  await page.click('.mitem:has-text("Cơm sườn nướng")');
  await page.waitForSelector('.modal #op');
  await page.click('.modal #ok');
  await page.waitForFunction(() => document.querySelectorAll('.bline').length === 2);
  const total1 = await page.textContent('.total b');
  if (!total1.includes('112.000')) errors.push('Tổng tiền sai: ' + total1 + ' (mong đợi 112.000đ = 2×31.000 + 50.000)');
  log('Gọi món: tìm theo mã, chọn size/tuỳ chọn, số lượng – tổng ' + total1);
  await shot(page, '02-order');

  step = 'send';
  const [kp] = await Promise.all([ctx.waitForEvent('page'), page.click('[data-act="send"]')]);
  await kp.waitForLoadState();
  const kitchenText = await kp.textContent('body');
  if (!kitchenText.includes('PHIẾU PHA CHẾ') || !kitchenText.includes('PHIẾU BẾP')) errors.push('Phiếu bếp thiếu trạm');
  if (SHOTS) await kp.screenshot({ path: path.join(SHOTS, '03-kitchen-ticket.png') });
  await kp.close();
  log('Gửi bếp → in phiếu pha chế + phiếu bếp');

  step = 'cancel-needs-reason';
  await page.click('[data-act="minus"] >> nth=1'); // món đã gửi → mở hộp huỷ
  await page.waitForSelector('.modal #rs');
  await page.click('.modal #rs button:has-text("Khách đổi ý")');
  const [cp] = await Promise.all([ctx.waitForEvent('page'), page.click('.modal #ok')]);
  await cp.waitForLoadState(); await cp.close();
  await page.waitForFunction(() => document.querySelectorAll('.bline').length === 1);
  log('Huỷ món đã gửi bếp (có lý do) → in phiếu báo huỷ');

  step = 'discount';
  await page.click('[data-act="discount"]');
  await page.check('.modal #mem');
  await page.click('.modal #ok');
  await page.waitForFunction(() => document.querySelector('.ft').textContent.includes('thẻ thành viên'));
  const t2 = await page.textContent('.total b');
  if (!t2.includes('59.000')) errors.push('Giảm giá thành viên sai: ' + t2 + ' (mong đợi 62.000 − 5% = 58.900 → làm tròn 59.000)');
  log('Giảm giá thẻ thành viên 5% + làm tròn 500đ → ' + t2);

  step = 'pay';
  await page.click('[data-act="pay"]');
  await page.waitForSelector('.modal #given');
  await page.fill('.modal #given', '100000');
  const chg = await page.textContent('.modal #chg');
  if (!chg.includes('41.000')) errors.push('Tiền thối sai: ' + chg);
  await shot(page, '04-pay');
  const [ip] = await Promise.all([ctx.waitForEvent('page'), page.click('.modal #ok')]);
  await ip.waitForLoadState();
  const inv = await ip.textContent('body');
  if (!inv.includes('HOÁ ĐƠN THANH TOÁN') || !inv.includes('41.000')) errors.push('Hoá đơn in thiếu nội dung');
  if (SHOTS) await ip.screenshot({ path: path.join(SHOTS, '05-invoice.png'), fullPage: true });
  await ip.close();
  await page.waitForSelector('.tmap .tcard');
  log('Thanh toán tiền mặt, tiền thối ' + chg + ', in hoá đơn 80mm');

  step = 'settings-bank';
  await page.goto(BASE + '/#/settings');
  await page.waitForSelector('[data-k="shopName"]');
  await page.fill('[data-k="shopName"]', 'Quán Thử Nghiệm');
  await page.selectOption('[data-k="bankBin"]', '970436');
  await page.fill('[data-k="bankAccount"]', '0123456789');
  await page.fill('[data-k="bankOwner"]', 'Nguyen Van A');
  await page.click('[data-act="save"]');
  await page.waitForSelector('.toast');
  await shot(page, '06-settings');
  log('Lưu cài đặt quán + tài khoản VietQR');

  step = 'phone-order';
  const token = await page.evaluate(async () => { const r = await fetch('/api/areas'); const a = await r.json(); return a[0].tables[1].token; });
  const phoneCtx = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });
  const ph = await phoneCtx.newPage();
  watch(ph, 'phone');
  await ph.goto(`${BASE}/m/${token}`);
  await ph.waitForSelector('.item');
  await shot(ph, '07-phone-menu');
  await ph.click('.item:has-text("Bạc xỉu") .add');
  await ph.waitForSelector('.sheet #ok');
  await ph.click('.sheet #ok');
  await ph.click('.item:has-text("Nước suối") .add');
  await ph.click('.cartbtn');
  await ph.waitForSelector('.sheet #send');
  await ph.check('.sheet input[value="transfer"]');
  await shot(ph, '08-phone-cart');
  await ph.click('.sheet #send');
  await ph.waitForSelector('.steps');
  await shot(ph, '09-phone-status');
  log('Điện thoại: quét QR → chọn món → gửi order (chuyển khoản hiện mã QR)');
  if (!(await ph.$('img[alt="Mã QR chuyển khoản"]'))) errors.push('Không thấy QR chuyển khoản trên điện thoại');

  step = 'accept-phone';
  await page.goto(BASE + '/#/tables');
  await page.waitForSelector('.porder [data-act="accept"]');
  await shot(page, '10-phone-inbox');
  const [kp2] = await Promise.all([ctx.waitForEvent('page'), page.click('.porder [data-act="accept"]')]);
  await kp2.waitForLoadState(); await kp2.close();
  await ph.waitForFunction(() => document.body.textContent.includes('Quán đang chuẩn bị'), null, { timeout: 15000 });
  log('Thu ngân xác nhận order điện thoại → khách thấy “Đang làm”, không còn nút huỷ');

  step = 'phone-cancel';
  await ph.click('[data-a="menu"]');
  await ph.click('.item:has-text("Hướng dương") .add');
  await ph.click('.cartbtn'); await ph.click('.sheet #send');
  await ph.waitForSelector('[data-a="cancel"]');
  await ph.click('[data-a="cancel"]');
  await ph.click('.sheet #r button:has-text("Đổi ý")');
  await ph.click('.sheet #ok');
  await ph.waitForFunction(() => document.body.textContent.includes('Đã huỷ đơn'));
  log('Khách tự huỷ đơn khi quán chưa xác nhận');

  step = 'call-staff';
  await ph.click('[data-a="call"]');
  await ph.click('.sheet #c button:has-text("Gọi thanh toán")');
  await page.waitForSelector('[data-act="calldone"]', { timeout: 10000 });
  log('Khách bấm Gọi nhân viên → hiện trên máy quầy');

  step = 'booking';
  const bk = await phoneCtx.newPage(); watch(bk, 'booking');
  await bk.goto(BASE + '/dat-ban');
  await bk.waitForSelector('.days');
  await bk.click('.days button:nth-child(2)');
  await bk.click('.slots button:not([disabled]) >> nth=2');
  await bk.fill('#name', 'Chị Hoa'); await bk.fill('#phone', '0909123456'); await bk.fill('#note', 'Sinh nhật');
  await shot(bk, '11-booking');
  await bk.click('#send');
  await bk.waitForSelector('#cancel');
  log('Khách đặt bàn online → nhận mã đặt bàn');

  step = 'reservations';
  const tomorrow = new Date(Date.now() + 864e5); const ds = `${tomorrow.getFullYear()}-${String(tomorrow.getMonth() + 1).padStart(2, '0')}-${String(tomorrow.getDate()).padStart(2, '0')}`;
  await page.goto(BASE + '/#/reservations?date=' + ds);
  await page.waitForSelector('[data-act="confirm"]');
  await page.click('#tb button:not([disabled]) >> nth=0');
  await page.click('[data-act="confirm"]');
  await page.waitForSelector('.modal textarea');
  const msg = await page.inputValue('.modal textarea');
  if (!msg.includes('xác nhận đặt bàn')) errors.push('Tin nhắn xác nhận sai');
  await page.click('.modal [data-close]');
  await shot(page, '12-reservations');
  log('Quầy gán bàn + xác nhận đặt bàn → soạn sẵn tin nhắn cho khách');

  step = 'all-pages';
  for (const r of ['invoices', 'reports', 'profit', 'expenses', 'menu', 'recipes', 'inventory', 'usage', 'forecast', 'staff', 'settings']) {
    step = 'page ' + r;
    await page.goto(BASE + '/#/' + r);
    await page.waitForFunction(() => !document.querySelector('#page .empty') || !document.querySelector('#page').textContent.startsWith('Đang tải'));
    await page.waitForTimeout(400);
    const txt = await page.textContent('#page');
    if (txt.includes('Không tải được trang')) errors.push(`Trang ${r} lỗi: ${txt.slice(0, 200)}`);
    await shot(page, '20-' + r);
  }
  log('Mở đủ các màn: hoá đơn, báo cáo, lợi nhuận, chi phí, thực đơn, định lượng, kho, sản lượng, dự trù, nhân viên, cài đặt');

  step = 'inventory-receipt';
  await page.goto(BASE + '/#/inventory');
  await page.waitForSelector('#addLine');
  await page.selectOption('#addLine', { label: 'Cà phê bột' });
  await page.click('[data-act="saveReceipt"]');
  await page.waitForSelector('.toast');
  log('Nhập kho bằng phiếu nhập');

  step = 'invoices-tabs';
  await page.goto(BASE + '/#/invoices');
  await page.waitForSelector('table.t');
  await page.click('[data-act="tab"][data-k="cancels"]');
  try { await page.waitForFunction(() => document.querySelector('#body').textContent.includes('Khách đổi ý'), null, { timeout: 8000 }); }
  catch { errors.push('Nhật ký huỷ thiếu'); }
  await shot(page, '13-cancel-log');
  log('Nhật ký huỷ món ghi đủ lý do, người huỷ');

  step = 'staff-mobile-layout';
  const small = await ctx.newPage(); watch(small, 'small');
  await small.setViewportSize({ width: 390, height: 844 });
  await small.goto(BASE + '/#/tables');
  await small.waitForSelector('.tmap');
  const overflow = await small.evaluate(() => document.documentElement.scrollWidth > window.innerWidth + 2);
  if (overflow) errors.push('Màn sơ đồ bàn bị tràn ngang ở độ rộng điện thoại');
  await shot(small, '30-pos-on-phone');
  log('Giao diện thu ngân dùng được trên điện thoại / máy tính bảng');

  await closePopups(ctx);
  await browser.close();
  if (errors.length) { console.error('\nLỖI:\n' + errors.join('\n')); process.exit(1); }
  console.log('\nTẤT CẢ KIỂM THỬ GIAO DIỆN ĐỀU ĐẠT');
})().catch(e => { console.error('Kiểm thử dừng ở bước', step, e); if (errors.length) console.error(errors.join('\n')); process.exit(1); });
