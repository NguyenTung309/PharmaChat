async (page) => {
  let passed = 0
  const failures = []
  const check = (value, name) => { if (!value) failures.push(name); else passed++ }
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('http://127.0.0.1:3000/orders')
  await page.getByRole('table').waitFor()
  const start = page.getByLabel('Từ ngày (VN)')
  const end = page.getByLabel('Đến ngày (VN)')
  check(await start.evaluate(el => el.clientWidth >= 140) && await end.evaluate(el => el.clientWidth >= 140), 'Mobile date controls show full date/year')
  const preset = page.getByLabel('Khoảng ngày', { exact: true })
  await preset.selectOption('custom')
  check(await preset.inputValue() === 'custom', 'Custom preset remains selected for editing')
  const original = await start.inputValue()
  await start.fill('')
  await page.getByText('Ngày không hợp lệ.', { exact: true }).waitFor()
  await page.getByRole('button', { name: 'Xóa bộ lọc', exact: true }).click()
  check(await start.inputValue() === original && await page.getByText('Ngày không hợp lệ.', { exact: true }).count() === 0, 'Reset also resets local invalid date when URL dates already default')
  await start.fill('')
  await preset.selectOption('30')
  check(await start.inputValue() === original && await page.getByText('Ngày không hợp lệ.', { exact: true }).count() === 0, 'Preset restores local invalid date even when URL dates do not change')
  await page.goto('http://127.0.0.1:3000/orders')
  await page.getByRole('table').waitFor()
  await page.getByRole('button', { name: /^Chờ khách thanh toán/ }).click()
  await start.fill('')
  await page.goBack()
  check(await start.inputValue() === original && await page.getByText('Ngày không hợp lệ.', { exact: true }).count() === 0, 'Back restores valid URL dates over invalid local draft even when date props unchanged')
  return { passed, failures }
}
