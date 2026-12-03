async (page) => {
  await page.unrouteAll({ behavior: 'ignoreErrors' });
  await page.goto('http://localhost:3000/login');
  await page.evaluate(() => { localStorage.removeItem('pharmachat_token'); localStorage.removeItem('pharmachat_refresh_token'); localStorage.removeItem('pharmachat_user'); });
  await page.reload(); await page.waitForLoadState('networkidle');
  await page.evaluate(() => {
    localStorage.setItem('pharmachat_token', 'fixture-expired');
    localStorage.setItem('pharmachat_refresh_token', 'fixture-refresh');
  });
  let release;
  const responseGate = new Promise(resolve => { release = resolve; });
  await page.route('**/api/t10b-refresh-probe', route => route.fulfill({ status: 401, contentType: 'application/json', body: '{}' }));
  await page.route('**/api/auth/refresh', async route => {
    await responseGate;
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ accessToken: 'fixture-admin', refreshToken: 'fixture-refreshed' }) });
  });
  const ready = page.waitForRequest('**/api/auth/refresh', { timeout: 5000 });
  await page.evaluate(async () => {
    const { apiClient } = await import('/src/lib/apiClient.ts');
    window.pendingPaymentProbe = apiClient.download('/t10b-refresh-probe').catch(() => null);
  });
  await ready;
  await page.evaluate(() => { localStorage.removeItem('pharmachat_token'); localStorage.removeItem('pharmachat_refresh_token'); localStorage.removeItem('pharmachat_user'); });
  release();
  await page.evaluate(() => window.pendingPaymentProbe);
  const empty = await page.evaluate(() => !localStorage.getItem('pharmachat_token') && !localStorage.getItem('pharmachat_refresh_token'));
  await page.unroute('**/api/t10b-refresh-probe'); await page.unroute('**/api/auth/refresh');
  if (!empty) throw new Error('A delayed image-auth refresh restored credentials after logout');
  return { refreshAfterLogout: 'passed' };
}
