async (page) => {
  page.setDefaultTimeout(7000);
  const { mainId, otherId } = await page.evaluate(() => ({ mainId: new URLSearchParams(location.search).get('conversationId'), otherId: new URLSearchParams(location.search).get('testOtherId') }));
  if (!mainId || !otherId) throw new Error('Open the synthetic fixture URL with conversationId and testOtherId first');
  let checks = 0;
  const check = (value, name) => { if (!value) throw new Error(name); checks++; };
  const mainUrl = `http://localhost:3000/?conversationId=${mainId}&testOtherId=${otherId}`;
  const open = async () => { await page.goto(mainUrl); await page.getByRole('button', { name: 'Xem ảnh thanh toán', exact: true }).waitFor(); };
  const preview = () => page.getByRole('button', { name: 'Xem ảnh thanh toán', exact: true });
  const dialog = () => page.getByRole('dialog', { name: 'Xem ảnh thanh toán', exact: true });
  await page.context().grantPermissions(['clipboard-read', 'clipboard-write']);
  await page.unrouteAll({ behavior: 'ignoreErrors' });
  for (const width of [1440, 1280, 390]) {
    await page.setViewportSize({ width, height: width === 390 ? 844 : 900 }); await open();
    check(await page.getByText('Đã gửi tới Meta', { exact: true }).count() === 1 && await page.getByText('Gửi thất bại', { exact: true }).count() === 1, 'Text/image statuses are independent');
    await preview().focus(); await page.keyboard.press('Enter'); await dialog().waitFor();
    await page.keyboard.press('Tab'); check(await dialog().getByRole('button', { name: 'Đóng ảnh' }).evaluate(e => e === document.activeElement), 'Preview traps keyboard focus');
    check(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth), 'No viewport overflow');
    await page.screenshot({ path: `.playwright-mcp/T10-B-preview-${width}.png` });
    await page.keyboard.press('Escape'); check(!await dialog().isVisible(), 'Escape closes preview');
    check(await preview().evaluate(e => e === document.activeElement), 'Preview returns focus');
    for (const [label, expected] of [['Sao chép số tài khoản', '00123456'], ['Sao chép mã đơn', 'PC01ARZ3NDEKTSV4RRFFQ69G5FAV'], ['Sao chép nội dung', 'PC01ARZ3NDEKTSV4RRFFQ69G5FAV']]) {
      await page.getByRole('button', { name: label, exact: true }).click();
      check(await page.evaluate(() => navigator.clipboard.readText()) === expected, 'Copies frozen structured snapshot');
    }
    await page.screenshot({ path: `.playwright-mcp/T10-B-thread-${width}.png` });
  }
  await page.evaluate(() => Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: async () => { throw new Error('fixture clipboard denied'); } } }));
  await page.getByRole('button', { name: 'Sao chép số tài khoản', exact: true }).click();
  await page.getByText('Không thể sao chép. Vui lòng chọn và sao chép nội dung bên dưới.').waitFor(); checks++;
  await page.goto(`http://localhost:3000/?conversationId=${otherId}`); await preview().waitFor();
  check(await page.getByText('Chưa xác định kết quả gửi', { exact: true }).count() === 1 && await page.getByText('Đã gửi tới Meta', { exact: true }).count() === 1, 'Unknown image leaves text sent');
  check(await page.getByRole('button', { name: /gửi lại/i }).count() === 0, 'No unsafe manual replay for unknown');

  let failing = true;
  await page.route('**/api/payment-images/**', async route => {
    if (failing) await route.fulfill({ status: 503, contentType: 'application/json', body: '{}' }); else await route.continue();
  });
  await page.goto(mainUrl); await page.getByRole('button', { name: 'Thử tải lại ảnh', exact: true }).waitFor(); checks++;
  failing = false;
  await page.getByRole('button', { name: 'Thử tải lại ảnh', exact: true }).click(); await preview().waitFor(); checks++;
  await page.unroute('**/api/payment-images/**');

  let release; const held = new Promise(resolve => { release = resolve; });
  await page.route('**/api/payment-images/**', async route => { await held; await route.continue().catch(() => {}); });
  const pending = page.waitForRequest('**/api/payment-images/**', { timeout: 5000 });
  await page.goto(mainUrl); await pending;
  await page.goto(`http://localhost:3000/?conversationId=${otherId}`); release(); await preview().waitFor();
  check(await page.getByRole('log').getByText('Mã đơn:').count() === 1, 'Only current conversation snapshot rendered after delayed image');
  await page.unroute('**/api/payment-images/**');
  const before = await page.evaluate(() => document.querySelector('img[alt="Ảnh thanh toán từ hệ thống"]')?.src);
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.getByRole('button', { name: 'Đăng xuất', exact: true }).click();
  await page.waitForURL('**/login'); await page.getByRole('textbox').first().waitFor();
  check(await page.getByRole('dialog', { name: 'Xem ảnh thanh toán' }).count() === 0, 'Logout navigation removes preview');
  check(await page.evaluate(url => { const image = new Image(); return new Promise(resolve => { image.onload = () => resolve(false); image.onerror = () => resolve(true); image.src = url; }); }, before), 'Blob URL revoked on unmount');
  return { checks, widths: [1440, 1280, 390], fixture: 'Synthetic PNG; not a VietQR; SQL-backed API; no live Meta' };
}
