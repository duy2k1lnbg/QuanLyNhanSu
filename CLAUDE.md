# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

HRMS (quản lý nhân sự) — Windows-only, multi-client system: WinForms Desktop, React Web, Expo Mobile, all backed by one Oracle `HR` schema, plus a local AI assistant (Ollama + Qdrant). Docs and most identifiers are Vietnamese; README exists in vi/en/ja (`README.md`, `README.en.md`, `README.ja.md`) and `docs/README.md` indexes the technical docs.

## Projects and how they connect

| Project | Tech | Assembly / namespace |
| --- | --- | --- |
| `HRMS.DataAccess` | EF 6.5.1 Database-First (`QLNhanSu.edmx`), Oracle.ManagedDataAccess 23.7 | `DA` |
| `HRMS.Business` | Shared business logic, payroll engine, AI services | `Bu` |
| `HRMS.Api` | ASP.NET Web API 2 on IIS/IIS Express | `HRMS_API` |
| `HRMS.Desktop` | WinForms + DevExpress 24.1 | `QLyNSu` (exe `QLyNSu.exe`) |
| `HRMS.VectorDataSync` | Console tool, Oracle → Ollama embeddings → Qdrant | — |
| `HRMS.Tests` | NUnit 3, SDK-style, `net472` | `HRMS.Tests` |
| `HRMS.Web` | React 19 + Vite + TypeScript + Ant Design 6 | — |
| `HRMS.Mobile` | Expo 57 / React Native 0.86 (employee self-service + manager approvals) | — |

All .NET projects target .NET Framework 4.7.2. Namespaces differ from folder names (`Bu`, `DA`, `QLyNSu`, `HRMS_API`).

Access paths:
- **Desktop → `Bu`/`DA` → Oracle directly** (references the DLLs, uses `UserSession`), *except* the Desktop AI chat (`FrmAI_Chat`), which goes through `Functions/AiApiClient` → HTTP → `HRMS.Api` so it gets the same JWT, rate-limit and scope checks as Web.
- **Web / Mobile → `HRMS.Api` → `Bu`/`DA` → Oracle.** They never touch Oracle.
- Many controllers/services run raw SQL alongside EF; trace the actual code path rather than assuming everything goes through `Bu`.
- Two EF contexts: `MyEntities` (business data, schema `HR`, audit hook in `MyEntities.Audit.cs`) and `AiEntities` (read-only AI views, user `AI_READONLY`).

Key business areas in `HRMS.Business`:
- `CLASS_CHAMCONG/` — attendance: `TimeSegmentationEngine` (splits punches into shift/OT/night segments), `AttendancePublishingService`, and `BANGLUONG` (payroll facade).
- `CLASS_PAYROLL/` — `PayrollEngine`, `PolicyResolver`, `EmployeeProfileResolver` (insurance, PIT, dependents, union fee by effective-dated policy).
- `CLASS_SECURITY/` — `ChannelCapabilityRegistry`, `PlatformAccessGuard`.
- `Services/AI_Services/` — 14 subfolders forming the AI pipeline: Understanding → Planning → Retrieval (`ScopedSqlExecutor`, `QdrantService`, `HybridRagService`) → Responses, with Security (`AiAuthorizationService`, `AiScopeEvaluator`), Memory/cache and Indexing (`QdrantOutboxManager`). See `docs/ai-services-guide.md`.

## Invariants that must not be broken

- **Permissions are fail-closed, never name-based.** Never check `USERNAME == "admin"`. Every user, admin included, needs rows in `TB_SYS_RIGHT_CHANNEL` / `TB_AI_SCOPE_GRANT`. Three layers: platform gate (`F_LOGIN_DESKTOP|WEB|MOBILE` disables all child rights on that channel) → channel capability → 5 actions (VIEW/ADD/EDIT/DELETE/PRINT) → data scope (SELF/DEPARTMENT/COMPANY/ALL). UI permission checks (`HRMS.Web/src/utils/permissionUtils.ts`) must be mirrored server-side.
- **Sessions:** each request validates `SessionId`, `Jti`, `TokenVersion`; changing rights or locking an account bumps the version to revoke tokens. Channel permissions for all 3 channels are saved in one transaction (`SaveBatchChannelPermissions`).
- **Published payroll is immutable** (`docs/CONG_BO_LUONG_VA_KHOA_BAT_BIEN.md`): once a period is published, salary rows, attendance, schedules, OT, advances and related requests for that period are read-only even for ADMIN; no recalculation, unpublish or unlock. API returns HTTP 409 `PAYROLL_FROZEN`. A payslip stores the attendance version it was calculated from — never edit that column to bypass checks. `LEGACY_READONLY` historical periods are never recalculated under new policy.
- **AI never queries outside the asker's scope**: SQL goes through `ScopedSqlExecutor` / safe package readers; Qdrant searches carry security filters. Collection is `hrms_vectors_v2` (1024-dim, cosine, `bge-m3`).
- User-facing strings are localized in 5 languages on Desktop, Web (`src/locales`) and Mobile (`src/i18n`); add new messages to all of them.

## Build and run

Build .NET with Visual Studio 2022 MSBuild: Api/Business/DataAccess/Desktop are old-style csproj using the NuGet `packages/` folder (only Tests and VectorDataSync are SDK-style). DevExpress 24.1 must be installed to build Desktop.

```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe" HRMS.Api\HRMS.Api.csproj /p:Configuration=Debug /v:m
.\start_local_backend.bat          # IIS Express, API at http://localhost:55463
```

`start-api-service.bat` instead runs IIS Express on 5001 plus `proxy.js` on 5000 so phones on the LAN can reach it.

Config: `HRMS.Api/Web.config` holds connection strings (`MyEntities`, `AIEntities`) and `OllamaUrl`, `AiModel` (`qwen2.5:7b-instruct`), `Ollama:EmbeddingModel` (`bge-m3`), `QdrantUrl`, `JwtSecret`. Production uses env var `HRMS_JWT_SECRET`. Ollama :11434 and Qdrant :6333 are needed only for AI features; `docker-compose.yml` can start Oracle Free, Qdrant, Ollama and the Web container.

Web (`HRMS.Web`, Vite on :5173, proxies `/api` → `http://localhost:55463`; `VITE_API_BASE_URL` overrides):
```powershell
npm ci; npm run dev
npm run test      # plain node --experimental-strip-types scripts in tests/, no framework
npm run lint      # oxlint
npm run build     # tsc -b && vite build
node --experimental-strip-types tests/payrollPublication.test.ts   # single web test
```
`App.tsx` holds state and actions for many pages; check it before adding page-level state elsewhere.

Mobile (`HRMS.Mobile`): read `HRMS.Mobile/AGENTS.md` — Expo 57 APIs changed, consult https://docs.expo.dev/versions/v57.0.0/ before writing code; do not upgrade Expo/RN versions. `npm run start`; tests `npm test` (`node --test test/*.test.mjs`). On a real device set `API_BASE_URL` in `src/config/index.ts` to the API host's LAN IP.

Deploy: `build_deploy.ps1` (or `npm run build:vps` from `HRMS.Web`) builds Web + API into `D:\QL_NS\deploy_vps` and zips it; it deliberately preserves `myavt.png` and deletes `author.jpg`.

## Tests

`HRMS.Tests` references the **built** `HRMS.Api\bin\HRMS_API.dll` and `HRMS.Desktop\bin\Debug\QLyNSu.exe` (+ DevExpress DLLs), so build Api and Desktop first.

```powershell
dotnet test HRMS.Tests\HRMS.Tests.csproj --filter "FullyQualifiedName~PlatformAccess"
```

- `TestTargetGuard` keeps tests from mutating the live `HR` schema: DB-writing tests are `Assert.Ignore`d unless `HRMS_ALLOW_TEST_DB_WRITE=true` **and** the connection points at an isolated schema (`HRMS_ISOLATED_TEST_SCHEMA`, default `HR_TEST`). Live HTTP tests need `HRMS_ALLOW_HTTP_INTEGRATION_TESTS` plus a running API on :55463. New tests that write to the DB or call the API must go through this guard.
- `HRMS.Tests/App.config` points at local `HR` by default. Do not run the whole suite against a real database just to collect a pass count; filter to the relevant tests and check whether a fixture writes data first.
- Some tests (`*Live*`, `AiOllamaLiveIntegrationTests`, `AiKnowledgeLiveIntegrationTests`) need Ollama/Qdrant running.
- `database/synthetic200/Build-IsolatedTests.ps1 -OnlyPure` compiles the attendance-segmentation tests with `csc` outside the test project; the docs note it is currently broken.

## Database

- Migrations live in `database/migrations/` as `V1_<n>__name.sql` with matching `V1_<n>_rollback__*.sql`. Order is by numeric version (V1_10 comes after V1_9, not after V1_1). Scripts hard-code schema `HR`. When adding a schema change, add the forward script, a rollback, and update the EDMX/entities as needed.
- `docker-compose.yml` mounts the whole migrations folder (rollbacks included) as Oracle init scripts, so it is not a valid clean init as is.
- `database/realistic200` and `synthetic200` scripts seed, create or cut over schemas: read them before running.
- Don't run SQL against a live schema to check something unless asked; `docs/database.md` is the runbook.
