async (page) => {
  page.setDefaultTimeout(7000); await page.unrouteAll({ behavior: 'ignoreErrors' });
  await page.goto('http://localhost:3000/login');
  await page.evaluate(() => { localStorage.removeItem('pharmachat_token'); localStorage.removeItem('pharmachat_refresh_token'); localStorage.removeItem('pharmachat_user'); });
  await page.reload(); await page.waitForLoadState('networkidle');
  await page.evaluate(() => { localStorage.setItem('pharmachat_token', 'fixture-expired'); localStorage.setItem('pharmachat_refresh_token', 'fixture-refresh'); });
  let releaseB; const delayedB = new Promise(resolve => { releaseB = resolve; });
  let refreshes = 0, firstA = true, firstB = true;
  await page.route('**/api/auth/refresh', route => { refreshes++; return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ accessToken: 'fixture-new', refreshToken: 'fixture-rotated' }) }); });
  await page.route('**/api/t10b-probe-*', async route => {
    const b = route.request().url().endsWith('probe-b');
    if ((b && firstB) || (!b && firstA)) {
      if (b) { firstB = false; await delayedB; } else firstA = false;
      await route.fulfill({ status: 401, contentType: 'application/json', body: '{}' });
    } else await route.fulfill({ status: 200, contentType: 'application/json', body: '{"ok":true}' });
  });
  await page.evaluate(async () => {
    const { apiClient } = await import('/src/lib/apiClient.ts');
    window.probeA = apiClient.get('/t10b-probe-a').catch(() => null);
    window.probeB = apiClient.get('/t10b-probe-b').catch(() => null);
  });
  const a = await page.evaluate(() => window.probeA); releaseB();
  const b = await page.evaluate(() => window.probeB);
  await page.unrouteAll({ behavior: 'ignoreErrors' });
  if (!a?.ok || !b?.ok || refreshes !== 1) throw new Error('Delayed second 401 did not reuse valid same-session refresh');
  return { delayedSecond401: 'passed', refreshRequests: refreshes };
}
