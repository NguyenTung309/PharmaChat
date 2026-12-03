async (page) => {
  page.setDefaultTimeout(7000);
  const fixture = await page.evaluate(() => {
    const query = new URLSearchParams(location.search);
    return { orderId: query.get('fixtureOrderId'), sourceId: query.get('fixtureSourceId'), saleOrderId: query.get('fixtureSaleOrderId'), saleSourceId: query.get('fixtureSaleSourceId') };
  });
  if (Object.values(fixture).some(value => !value)) throw new Error('Open fixture URL with the four fixture IDs');
  let checks = 0;
  const check = (condition, name) => { if (!condition) throw new Error(name); checks++; };
  await page.context().grantPermissions(['clipboard-read', 'clipboard-write']);
  for (const role of ['admin', 'sale']) {
    const id = role === 'admin' ? fixture.orderId : fixture.saleOrderId;
    const sourceId = role === 'admin' ? fixture.sourceId : fixture.saleSourceId;
    await page.evaluate(role => {
      localStorage.setItem('pharmachat_token', 'fixture-' + role);
      localStorage.setItem('pharmachat_refresh_token', 'fixture-refresh-' + role);
      localStorage.setItem('pharmachat_user', JSON.stringify({ id: '20000000-0000-0000-0000-000000000001', email: 'fixture@example.invalid', displayName: 'Nhân viên thử nghiệm', tenantId: '10000000-0000-0000-0000-000000000001', role: role === 'admin' ? 'Admin' : 'Sale', mustChangePassword: false }));
    }, role);
    await page.goto('http://localhost:3000/orders/' + id);
    await page.getByRole('heading', { name: 'Thông tin chuyển khoản' }).waitFor();
    const order = await page.evaluate(async id => (await fetch('/api/orders/' + id, { headers: { Authorization: 'Bearer ' + localStorage.getItem('pharmachat_token') } })).json(), id);
    check(order.paymentStatus === 'awaiting_payment', role + ' starts with real awaiting order');
    for (const width of [1440, 1280, 390]) {
      await page.setViewportSize({ width, height: width === 390 ? 844 : 900 });
      check(await page.getByText('Chưa xác minh giao dịch ngân hàng', { exact: true }).count() === 2, 'Payment disclaimer near state/report');
      check(await page.getByText('QR: Chưa tích hợp', { exact: true }).count() === 1 && await page.locator('img[alt*=QR]').count() === 0, 'QR deferred without fake image');
      check(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'No horizontal viewport overflow');
      check(await page.locator('main main').count() === 0, 'One main landmark');
      const section = page.getByRole('region', { name: 'Chi tiết đơn hàng' });
      check(await section.evaluate(el => el.clientHeight <= el.parentElement.clientHeight), 'Order scroll container fits workspace');
      if (width === 390) check(await section.evaluate(el => { el.scrollTop = el.scrollHeight; return el.scrollTop > 0; }), 'Mobile content scrolls to bottom');
      await page.getByRole('button', { name: 'Sao chép tài khoản', exact: true }).click();
      check(await page.evaluate(() => navigator.clipboard.readText()) === order.snapshot.payment.accountNumber, 'Copy immutable account');
      await page.getByRole('button', { name: 'Sao chép mã / nội dung', exact: true }).click();
      check(await page.evaluate(() => navigator.clipboard.readText()) === order.code, 'Copy immutable order code');
      await section.evaluate(el => { el.scrollTop = 0; });
      await page.screenshot({ path: `.playwright-mcp/T10-CD-${role}-${width}.png` });
    }
    if (order.replyMode === 'ai') {
      check(await page.getByRole('button', { name: 'Ghi nhận khách báo đã thanh toán', exact: true }).count() === 0, 'AI mode has no manual report action');
      await page.getByRole('link', { name: 'Mở hội thoại', exact: true }).click();
      await page.getByRole('button', { name: 'Tiếp quản', exact: true }).click();
      await page.getByRole('button', { name: 'Giao lại AI', exact: true }).waitFor(); checks++;
      const threadLink = page.getByRole('link', { name: 'Mở đơn hàng ' + order.code, exact: true });
      await threadLink.click(); await page.getByRole('heading', { name: 'Thông tin chuyển khoản' }).waitFor(); checks++;
    }
    const trigger = page.getByRole('button', { name: 'Ghi nhận khách báo đã thanh toán', exact: true });
    await trigger.click();
    let dialog = page.getByRole('dialog', { name: 'Ghi nhận khách báo đã thanh toán', exact: true });
    await dialog.waitFor();
    check(await dialog.getByRole('button', { name: 'Xác nhận ghi nhận' }).isDisabled(), 'Missing source disables submit');
    await page.keyboard.press('Escape'); await dialog.waitFor({ state: 'detached' });
    check(await trigger.evaluate(el => el === document.activeElement), 'Escape restores trigger focus');
    await trigger.click(); dialog = page.getByRole('dialog', { name: 'Ghi nhận khách báo đã thanh toán', exact: true });
    await dialog.getByRole('radio').first().waitFor();
    if (role === 'admin') {
      await dialog.getByRole('radio').first().check();
      const badSource = await dialog.getByRole('radio').first().getAttribute('value');
      await dialog.getByRole('button', { name: 'Xác nhận ghi nhận' }).click(); await dialog.getByRole('alert').waitFor();
      check(await dialog.locator(`input[value="${badSource}"]`).isChecked(), 'Rejected evidence remains selected');
    }
    const selected = dialog.locator(`input[value="${sourceId}"]`);
    for (let count = 0; count < 4 && !await selected.count(); count++) {
      const previousCount = await dialog.getByRole('radio').count();
      await dialog.getByRole('button', { name: 'Tải tin cũ hơn' }).click();
      await page.waitForFunction(count => document.querySelectorAll('dialog input[type=radio]').length > count, previousCount);
    }
    await selected.check();
    check(await dialog.getByRole('button', { name: 'Xác nhận ghi nhận' }).isEnabled(), 'Authorized actual inbound can be selected');
    if (role === 'admin') check(await dialog.getByRole('radio').count() > 50, 'Evidence older than newest50 is reachable');
    await page.screenshot({ path: `.playwright-mcp/T10-D-${role}-report.png` });
    await dialog.getByRole('button', { name: 'Xác nhận ghi nhận' }).click(); await dialog.waitFor({ state: 'detached' });
    await page.getByText('Khách báo đã thanh toán', { exact: true }).waitFor();
    await page.reload(); await page.getByText('Khách báo đã thanh toán', { exact: true }).waitFor();
    check(await trigger.count() === 0, 'Report persists and action disappears after refresh');
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.getByRole('button', { name: 'Thông báo', exact: true }).click();
    const notification = page.getByRole('article').filter({ hasText: order.code });
    await notification.getByRole('heading', { name: 'Có đơn hàng khách báo đã thanh toán' }).waitFor();
    await page.screenshot({ path: `.playwright-mcp/T10-D-${role}-notification.png` });
    const marked = page.waitForResponse(response => response.url().endsWith('/read') && response.request().method() === 'POST');
    await notification.getByRole('button', { name: 'Mở đơn hàng', exact: true }).click();
    check((await marked).status() === 200, 'Opening notification marks it read durably');
    check(page.url().endsWith('/orders/' + id), 'Typed notification opens exact order');
    await page.getByRole('link', { name: 'Mở hội thoại', exact: true }).click();
    check(page.url().includes('conversationId=' + order.conversationId), 'Order opens original conversation');
  }
  return { checks, roles: ['Admin', 'Sale'], widths: [1440, 1280, 390], liveProviders: false, qr: 'not_integrated' };
}
