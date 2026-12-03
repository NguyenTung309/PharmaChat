async (page) => {
  page.setDefaultTimeout(7000);
  const id = await page.evaluate(() => new URLSearchParams(location.search).get('conversationId'));
  if (!id) throw new Error('Open a synthetic image conversation first');
  await page.getByRole('button', { name: 'Xem ảnh thanh toán', exact: true }).waitFor();
  let imageRequests = 0;
  await page.route('**/api/payment-images/**', async route => { imageRequests++; await route.continue(); });
  await page.getByRole('button', { name: 'Xem ảnh thanh toán', exact: true }).click();
  const refreshed = page.waitForResponse(response => response.url().includes(`/api/chat/conversations/${id}`));
  await page.evaluate(async id => {
    const { queryClient } = await import('/src/lib/queryClient.ts');
    if (!queryClient.getQueryData(['conversation', id])) throw new Error('Fixture query not ready');
    await queryClient.invalidateQueries({ queryKey: ['conversation', id] });
  }, id);
  await refreshed;
  // Let React commit the received snapshot and run its passive effects.
  await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
  const open = await page.getByRole('dialog', { name: 'Xem ảnh thanh toán' }).isVisible();
  await page.unroute('**/api/payment-images/**');
  if (!open || imageRequests !== 0) throw new Error('Same-asset refetch closed preview or fetched image again');
  await page.keyboard.press('Escape');
  return { previewSurvivesRefetch: 'passed', extraImageRequests: imageRequests };
}
