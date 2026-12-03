import { test } from 'node:test'
import assert from 'node:assert/strict'
import { defaultOrderFilters, readOrderFilters, orderSearch, orderQuery, orderDateError, shiftOrderDate } from '../src/pharmachat-web/src/lib/orderFilters.ts'

const now = new Date('2026-11-25T17:00:00Z')
test('30 inclusive VN days default, independent of browser timezone', () => {
  const f = defaultOrderFilters(now)
  assert.equal(f.fromDate, '2026-10-28'); assert.equal(f.toDate, '2026-11-26')
  assert.deepEqual(orderQuery(f), { from:'2026-10-27T17:00:00.000Z',to:'2026-11-26T17:00:00.000Z',page:1,pageSize:25 })
})
test('canonical URL roundtrip with UTC from/to and allowlisted keys', () => {
  const f = { ...defaultOrderFilters(now), q:'0900123456',status:'customer_reported_paid',page:2,pageSize:10 }
  const search = orderSearch(f)
  assert.ok(search.has('from')); assert.ok(!search.has('fromDate'))
  assert.deepEqual(readOrderFilters(search, now),f)
  search.set('returnTo','https://other.invalid'); assert.ok(!orderSearch(readOrderFilters(search,now)).has('returnTo'))
})
test('bad numbers, statuses and invalid calendar dates safely normalize', () => {
  for (const value of ['0','-1','1e2','Infinity','2147483648','999999999999999999999']) {
    assert.equal(readOrderFilters(new URLSearchParams({page:value}),now).page,1)
  }
  for (const value of ['11','NaN','9999999999999']) assert.equal(readOrderFilters(new URLSearchParams({pageSize:value}),now).pageSize,25)
  assert.equal(readOrderFilters(new URLSearchParams('status=bank_verified'),now).status,undefined)
  for (const value of ['2026-02-30T17:00:00Z','9999-12-31T17:00:00Z','bad','2026-10-27']) {
    assert.equal(readOrderFilters(new URLSearchParams({from:value,to:value}),now).fromDate,'2026-10-28')
  }
})
test('date ranges over366days work and reversed valid dates remain errors', () => {
  const f = { ...defaultOrderFilters(now),fromDate:'2024-01-01' }
  assert.equal(orderDateError(f),null)
  const reversed = readOrderFilters(new URLSearchParams('from=2026-11-27T17:00:00Z&to=2026-11-26T17:00:00Z'),now)
  assert.ok(orderDateError(reversed))
  assert.equal(orderDateError({ ...f,fromDate:'2026-02-30' }), 'Ngày không hợp lệ.')
  assert.equal(shiftOrderDate('2024-02-28',1),'2024-02-29')
})
test('query trims blank search, bounds input and preserves leading0', () => {
  assert.equal(readOrderFilters(new URLSearchParams('q=%20%20'),now).q,'')
  assert.equal(readOrderFilters(new URLSearchParams({q:'a'.repeat(201)}),now).q.length,200)
  assert.equal(orderQuery({ ...defaultOrderFilters(now),q:'0900' }).q,'0900')
})
