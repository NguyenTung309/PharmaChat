# Focused payment delivery and T10-C/D checks

Run from canonical `.worktrees/t01`. This console runner uses real SQL, a temporary
HTTP fixture host, and fake Graph responses; it never starts the normal API.
It refuses SQL outside `127.0.0.1,14439` or database names outside `pharmachat_t10b_*`.
Do not point it at user data. Port5000 must be free.

Create a disposable SQL container, using a new random password kept in the current
shell only:

```powershell
$taskSqlPassword = 'T10b!' + [Guid]::NewGuid().ToString('N')
docker run -d --name pharmachat-t10b-checks --label codex.task=pharmachat-t10b -p 127.0.0.1:14439:1433 -e ACCEPT_EULA=Y -e "MSSQL_SA_PASSWORD=$taskSqlPassword" mcr.microsoft.com/mssql/server:2022-latest
$env:PHARMACHAT_SKIP_DOTENV='1'
$env:PHARMACHAT_T10B_CONNECTION="Server=127.0.0.1,14439;Database=pharmachat_t10b_checks;User Id=sa;Password=$taskSqlPassword;TrustServerCertificate=true"
dotnet run --project tests/PharmaChat.PaymentDelivery.Checks
```

Wait for the fixture SQL to be ready before running. Each run creates unique
databases in that disposable container. `PASS 223 checks` is the current expected
assertion count. No third-party test package or historical suite is required.

For browser checks, set `PHARMACHAT_T10B_ARTIFACTS` to an existing temporary directory
outside the repo and append `-- --serve`. It writes `browser-fixture.json` with two
conversation IDs and an explicitly synthetic PNG label. Start Vite from
`src/pharmachat-web` on port3000 after `npm ci`. The fixture API listens on loopback
5000, matching the existing Vite proxy. Test identities are `fixture-admin` and
`fixture-sale`; no real credentials are used.

Use Playwright MCP `browser_run_code_unsafe` with `browser-checks.js` after setting
the fixture session and navigating to `/?conversationId=<main>&testOtherId=<other>`.
It returns32 assertions per role and screenshots; move screenshots/logs outside
the repo. `refresh-race.js` separately checks delayed refresh after logout, using
route interception and synthetic tokens. `refresh-concurrency.js` verifies a late
second401 reuses the same-session refresh; `preview-refetch.js` verifies snapshot
invalidation leaves the same-asset preview open without another image GET.

Stop the fixture host before rebuilding it on Windows (the running executable is
locked). Stop Vite and remove only the SQL container created above when finished:
`docker rm -f pharmachat-t10b-checks`. Remove the temporary connection environment
variable. These checks cover checkout and customer-reported payment using isolated SQL/fake Graph. They do not prove QR encoding or live Meta/bank delivery.


T10-C/D: use order-browser-checks.js with query keys fixtureOrderId, fixtureSourceId, fixtureSaleOrderId, fixtureSaleSourceId from browser-fixture.json. It sets synthetic fixture sessions itself and performs 65 assertions across Admin/Sale and1440/1280/390. Run once per fresh fixture: it changes those disposable orders from awaiting to customer-reported-paid. --claims-only runs21 parser/payment-claim/proto/guard checks without SQL. New order/report rollback and retry regressions are included in the223 backend checks.
