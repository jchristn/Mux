# mux dashboard

The browser dashboard that `mux serve` hosts at `/dashboard`. It is a React 19, Vite, React Router 7, and i18next
single-page application that talks only to the mux REST API (`/v3.0/api`) and the event WebSocket (`/v3.0/ws`).
The style and usability rules are in `DASHBOARD_STYLE_AND_USABILITY.md` in the MuxCloud repository; the shared
components (DataTable, Pager, ActionMenu, ConfirmModal, JsonViewerModal, CopyButton, form controls) are copies of the
Mux Cloud dashboard's, not a shared package.

## How it ships

The build output (`dashboard/dist`) is embedded in `Mux.Server` as resources and served by
`src/Mux.Server/Dashboard/DashboardAssets.cs`:

- `/` redirects to `/dashboard/`.
- `/dashboard`, and every path under it without a file extension, gets `index.html` (`Cache-Control: no-store`). The
  server writes the relay base path into `<meta name="mux-base-path">` and adds `<base href="{base}/dashboard/">`, so
  one build works at `http://127.0.0.1:8710/dashboard` and behind the Mux Cloud relay at `/m/{machineId}/dashboard`.
  Vite builds with `base: './'`, so every file reference is relative to that `<base>`.
- Files under `assets/` are fingerprinted and served with `public, max-age=31536000, immutable`; other files
  (`theme-init.js`, logos) with `no-cache`.
- An unknown file returns a 404 `ErrorResponse`.

`src/Mux.Server/Mux.Server.csproj` does the embedding:

- When `dashboard/node_modules` exists, the build runs `node scripts/embed-build.mjs`, which runs `npm run build`
  only when a source file is newer than `dist/index.html`. Mux.Server builds once per target framework, often in
  parallel, so the script takes a lock and re-checks after it gets it.
- Without `node_modules`, the build embeds whatever `dist/` holds. With no `dist/` either, `/dashboard` serves a page
  that says the dashboard was not built and how to build it. `-p:MuxRequireDashboard=true` (CI) makes that a build
  error instead.
- `-p:MuxSkipDashboardBuild=true` embeds `dist/` without running npm.

So after one `npm ci` here, `dotnet build src/Mux.sln` builds and embeds the dashboard by itself.

## Working on it

```
cd dashboard
npm ci
npm run dev          # http://127.0.0.1:5174, proxying /v3.0 to MUX_DEV_SERVER or http://127.0.0.1:8710
```

Sign in with the server's API key (`rest.apiKey` in `settings.json`), or open a link from `mux dashboard`, which
carries a single-use bootstrap code.

| Script | What it does |
| --- | --- |
| `npm test` | The i18n gate (`scripts/check-i18n.mjs`), then Vitest |
| `npm run build` | Typecheck and build to `dist/` |
| `npm run lint` | ESLint, including the hard-coded UI text rule (`eslint-rules/i18n-literals.js`) |
| `npm run test:e2e` | Playwright at 1280, 768, and 390 px in light and dark against a mocked API |

Screenshot baselines are recorded on macOS. On Linux the visual comparison is skipped and the functional checks run,
until a Linux baseline run is recorded.

## Layout

- `src/api`: the shared `@mux/sdk` REST client (`mux`) bound to this page's server, and the wire types re-exported
  from the SDK. Pages call its operation groups (`mux.endpoints.listEndpoints(...)`) and never build API URLs. The SDK
  is the npm dependency `file:../sdk/typescript`, compiled from its TypeScript source (the `@mux/sdk/rest` alias in
  `vite.config.ts` and `tsconfig.app.json`), so the dashboard needs no SDK build step. When the dashboard needs a
  call the SDK lacks, add it to `sdk/typescript` (regenerated from the server's OpenAPI document) rather than here.
- `src/components`, `src/hooks`, `src/context`: shared UI, the shell, and app state (auth, events, server health).
- `src/pages/<area>`: one folder per page group.
- `src/i18n`: the i18next runtime and the catalogs. English lives in `catalog/en/<area>.ts`, translations in
  `catalog/locales/<code>/<area>.ts` for the same 11 languages as Mux Cloud, plus the `qps-ploc` and `qps-rtl`
  pseudo-locales.
