# PharmaChat — Agent Instructions

## Auto-test Policy

After every implementation task (feature, fix, refactor), you MUST verify with Playwright MCP tools before marking complete.

### Workflow

1. Start dev server if not running: cd src/pharmachat-web && npm run dev (port 3000, API proxy to 5000)
2. Use Playwright MCP tools to navigate to the changed page
3. Interact with the relevant UI elements
4. Take a screenshot to confirm the result
5. If the test reveals a bug, fix it before finishing

### Playwright MCP tools available

- rowser_navigate — go to a URL
- rowser_click — click an element
- rowser_type — type into an input
- rowser_snapshot — get accessibility tree
- rowser_screenshot — capture current state
- rowser_evaluate — run JS in the page

### Test scope

- UI changes: navigate to the affected page, interact, screenshot
- API/backend changes that affect the UI: verify the UI still works correctly
- New pages: full navigation flow test

### Rules

- Never claim "done" without at least one Playwright screenshot of the changed feature
- If dev server is already running on port 3000, reuse it
- Use --headless browser (already configured) — no visible window needed
- If Playwright MCP is unavailable, fall back to 
px playwright test if test files exist
