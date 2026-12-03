# T11-A focused checks

Run only against disposable SQL on `127.0.0.1,14439`, with database prefix
`pharmachat_t11a_`. The runner refuses other targets, creates a fresh unique
database, applies the real migrations twice and hosts the actual order endpoints
on loopback5000 with fixture-only authentication. It never starts the normal API,
providers, migrations or bootstrap against operational configuration.

Supply `PHARMACHAT_T11A_CONNECTION` privately, then run:

```powershell
dotnet run --project tests/PharmaChat.Orders.Checks
node --experimental-strip-types --test tests/orders-filters.test.mjs
```

Use `-- --serve` to keep this isolated API for browser verification. Start the
existing frontend from `src/pharmachat-web` on port3000, then invoke
`browser-checks.js` and `edge-browser-checks.js` through Playwright MCP. Browser
scripts contain explicit fixture session tokens only; ordinary lists, details,
filtering, paging and auth-me resolve through the real fixture SQL/API. The error,
permission and slow-request cases deliberately intercept only list responses.
Screenshots are temporary artifacts: move the exact task-owned outputs outside
the repository after inspection. The runner does not drop databases automatically;
remove the owned disposable SQL container at the end. Never reuse a live database.

Do not run the payment harness and this harness concurrently: both bind5000.
The separate retained payment harness covers checkout/report/delivery regressions;
this harness seeds immutable orders directly for query edge cases.
