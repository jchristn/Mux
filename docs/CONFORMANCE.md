# Conformance

This document records how mux conforms to the shared engineering requirements, one requirements document per section.
Each requirement is listed as **Applied**, **Planned** (with the 3.0.0 task that applies it), **Not applicable** (with
the reason), or **Departed** (with the recorded decision). Decision ids (`D11`, `D21`) and task ids (`P1.1`, `P3.1`)
refer to the Mux 3.0.0 plan, `ENDPOINT_SYNC_PLAN.md` in the MuxCloud repository; audit row ids (`AUTH-1`) refer to its
`docs/v3/mux-compliance-audit.md`.

## 1. AUTHENTICATION.md

Mux applies the parts of AUTHENTICATION.md that fit a single-user local server; tenancy and RBAC are not applicable
(decision D11, task P3.4). Mux Cloud, the multi-tenant layer, implements the full model.

### 1.1 The local identity model

Mux runs on one person's machine for that person. It has one secret, the local API key (`rest.apiKey`), and one
principal: whoever holds the key. There are no tenants, users, roles, permissions, or credentials tables, so every
authenticated request is fully authorized. The server never runs without a key (`LocalServerSecurity` refuses an empty
one, and `mux serve --no-auth` is gone).

A request proves possession of the key with exactly one scheme:

| Scheme | Used by | Carrier |
| --- | --- | --- |
| Bearer key | CLI, VS Code, tray, desktop, the Mux Cloud tunnel forwarder | `Authorization: Bearer <key>` |
| Session cookie | The web dashboard | `HttpOnly`, `SameSite=Strict` cookie from `POST /v3.0/api/session` (bootstrap code or typed key) |
| WebSocket ticket | Browsers opening `/v3.0/ws` | `?ticket=` from `POST /v3.0/api/ws-tickets`, single use, 30 seconds |

Mux Cloud is not a second principal. The tunnel forwarder (`CloudRelayForwarder`) strips the caller's `Authorization`,
`Cookie`, and `X-Api-Key`, adds the local key as a bearer, and marks the request `X-Mux-Relay: cloud`. Under the
parity rule a relayed request behaves exactly like a local one, except for the machine's
`cloud.allowRemoteToolApproval` switch and `POST /v3.0/api/cloud/login`, which accepts only direct loopback callers
because it carries the user's Mux Cloud password (P1.3).

The phase 1 work (P1.1 to P1.3) is covered by `LocalServerSecuritySuite` in `src/Test.Shared/Suites`; its case ids
are cited as evidence below. The code is in `src/Mux.Server/Security` and `src/Mux.Core/Security`.

### 1.2 Applicability table

Single local user means: one person, one machine, one key, so no tenant, user, role, or permission records exist.

| Requirement (AUTHENTICATION.md section) | Status | How mux applies it, or why not | Evidence | Audit row |
| --- | --- | --- | --- | --- |
| AAA model: authenticate, authorize, account | Applied in part | Authentication is the key check below. Authorization is all-or-nothing for the single principal, plus the relay's remote-approval switch. Accounting is Planned (audit, below). | `LocalServerSecurity.PreRoute` | AUTH-15 |
| Normalized request tuple `(PrincipalType, PrincipalGUID, TenantGUID, ...)` | Not applicable | Single local user: there is one principal and no tenant, account, or resource GUID to carry. The request records its scheme (`RequestState.Scheme`). | `RequestState` | AUTH-15 |
| Database: string id, created and updated UTC, active flag on every record | Not applicable | No identity records exist. Mux's own SQLite stores follow BACKEND_ARCHITECTURE.md. | | AUTH-15 |
| Tenant column on every record | Not applicable | Single local user, no tenants. | | AUTH-15 |
| Tenant resolution: every request resolves to exactly one tenant | Not applicable | Single local user, no tenants. | | AUTH-15 |
| User table (`isadmin`, `istenantadmin`, password hash) | Not applicable | Single local user: no user accounts and no passwords; the key is the only secret. | | AUTH-15 |
| Credential table (access key, secret, auth mode, expiry) | Not applicable | Single local user: one key, configured in `settings.json`, `--api-key-file`, or `MUX_REST_APIKEY`. | | AUTH-15 |
| Raw secrets shown once; afterwards only a redacted preview | Applied | Responses never return the local key or endpoint keys: settings and endpoint DTOs report `apiKeySet` only, and the dashboard page carries no secret. The one exception is D21. | `DashboardHasNoKey`, `RestSettingsDto`, `EndpointDto` | AUTH-1 |
| Auth session table (principal, scheme, issued, expires, revoked) | Applied, adapted | Dashboard sessions are server-side records in memory (`LocalServerSecurity.Sessions`), valid 24 hours, revoked by `DELETE /v3.0/api/session`, and gone on restart. Principal, tenant, and account columns do not apply: single local user. | `BootstrapCodeSingleUse`, `BootstrapCodeExpires` | AUTH-15 |
| User roles, user role maps, permissions, resource scopes, role permission maps, built-in roles, role assignments, credential scope assignments, effective permission resolution | Not applicable | Single local user, no roles: the key holder may do everything the local API offers. | | AUTH-15 |
| Multi-tenant authorization model | Not applicable | Single local user, no tenants, no roles. | | AUTH-15 |
| Cascading delete of subordinate identity records | Not applicable | No identity hierarchy exists. | | AUTH-15 |
| Request context: request id | Applied | Every response carries `X-Request-Id` (an inbound well-formed id is echoed, otherwise `req_...` is minted). It is in error bodies and logs. | `RequestIdEchoed` | AUTH-11 |
| Request context: typed object attached to `HttpContext.Metadata`, built in `AuthenticateRequest` | Applied in part, Planned | `RequestState` (request id, authenticated flag, scheme) is attached to `ctx.Metadata` before routing. The typed `RequestContext` built in Watson's `AuthenticateRequest` hook arrives with the `/v3.0` contract. | `LocalServerSecurity.PreRoute`; P3.1 | BA-14 |
| Request context: tenant, authorization result, applicable permissions | Not applicable | Single local user, no tenants, no roles. | | AUTH-15 |
| Request type enumeration | Planned | One `RouteOperationMap` classifies every route as read, write, execute, or admin (P3.1). It feeds audit, request history, and OpenAPI. | P3.1 | AUTH-10 |
| Only one authentication scheme drives a request | Applied | An `Authorization` header alone decides when present (a wrong bearer fails even with a valid cookie); otherwise a ticket on a WebSocket upgrade; otherwise the cookie. The key is never accepted in a URL. | `WebSocketTicketsReplaceKeyInUrl`, `LocalServerSecurity.Authenticate` | AUTH-7 |
| Supported schemes: bearer session token | Applied, adapted | `Authorization: Bearer` carries the local key itself, not a session token; the dashboard's session is the cookie. | | AUTH-7 |
| Supported schemes: login headers (`x-email`, `x-password`, `x-tenant-guid`), direct access key headers, signed requests, `x-api-key` admin key | Not applicable | Single local user: no users, credentials, or tenants. `X-Api-Key` is not accepted; the forwarder strips it from relayed requests. | `CloudRelayForwarder` | AUTH-15 |
| `Authorization` and `x-token` must match when both are present | Not applicable | Mux has no `x-token` carrier. | | AUTH-7 |
| Password-equivalent material only over TLS and only on approved routes | Applied | The Mux Cloud password is accepted only by `POST /v3.0/api/cloud/login`, only from a direct loopback caller, and is never stored. The local key is accepted only on the routes above, and the server binds `127.0.0.1` by default. See note 1. | `CloudLoginLoopbackOnly` | AUTH-14 |
| Access key and secret key authentication, signed-request validation | Not applicable | Single local user: no machine credentials on the local API. (The Mux Cloud tunnel uses an HMAC proof with a timestamp and nonce; that is Mux Cloud's credential, see its conformance record.) | | AUTH-15 |
| Operation scope mapping | Planned | `RouteOperationMap` (P3.1). It also keeps the parity rule visible: the relay restricts only what `cloud.allowRemoteToolApproval` covers. | P3.1 | AUTH-10 |
| Query and transaction scope | Not applicable | Mux exposes no query interpreter or transaction executor. | | |
| Account parent hierarchy, administrator table | Not applicable | Single local user, no tenants, no roles. | | AUTH-15 |
| Session token: issuance after a stronger secret, server-side record, validation, revocation | Applied | A session is issued only for a single-use bootstrap code (60 seconds) or the typed key, refers to a server-side record, and is checked on every request. | `BootstrapCodeSingleUse`, `BootstrapCodeExpires` | AUTH-1 |
| Token structure and AES-256 encrypted payload with a random IV | Not applicable | Session values carry no claims to protect: each is a random opaque handle (CSPRNG, `ApiKeyGenerator.GenerateToken`) looked up in the server-side store. | `OneTimeTokenStore` | AUTH-15 |
| Token API endpoints (`/token`, `/token/refresh`, `/token/details`) | Applied, adapted | `POST`, `GET`, and `DELETE /v3.0/api/session` issue, inspect, and revoke the dashboard session; there is no refresh (sign in again after 24 hours). See note 2. | `docs/REST_API.md` | AUTH-15 |
| Never log or return plaintext secrets; redact secret-bearing fields | Applied, Departed for D21 | As above. `POST /v3.0/api/endpoints/export/unmasked` will return raw endpoint secrets on purpose: audited, `no-store`, never captured, rate limited. | D21; P3.1 | AUTH-1 |
| Constant-time comparison of secrets | Applied | `SecretComparer.Equal` (`CryptographicOperations.FixedTimeEquals`) for the bearer key, the typed sign-in key, and the MCP server's key. | `ConstantTimeCompare` | AUTH-2 |
| Rate limiting and replay protection on authentication routes; `429` | Applied | 10 failed attempts (bearer key, typed key, bootstrap code, ticket, or cloud sign-in) from one source in 60 seconds return `429` with `Retry-After`. Bootstrap codes and tickets are single use. | `FailedAuthRateLimited`, `BootstrapCodeSingleUse` | AUTH-6 |
| Key generation (`access_` and `secret_` prefixes, 32+ random characters) | Applied, adapted | No access and secret pairs exist; the local key is `mux_` plus 40 alphanumeric characters from `RandomNumberGenerator`, so only the prefix differs. | `ConstantTimeCompare`, `ApiKeyGenerator` | AUTH-5 |
| Secrets off command lines and out of URLs | Applied | `--api-key-file` and `MUX_REST_APIKEY`; `--api-key` is deprecated and prints a warning (removal in 4.0); WebSockets use tickets, never `?apiKey=`. | `KeyNotOnCommandLine`, `WebSocketTicketsReplaceKeyInUrl` | AUTH-4 |
| Authorization bypass rules (admins, `IsAdmin`, `IsTenantAdmin`) | Not applicable | Single local user, no roles. | | AUTH-15 |
| Backward compatibility and admin endpoint protection | Not applicable | Single local user, no roles. | | AUTH-15 |
| Authorization query | Not applicable | Single local user, no roles. | | AUTH-15 |
| Accounting: durable stream of auth failures, denials, and control-plane events | Planned | An `audit` store in `requests.db` with routes: sign-in, failed auth, key changes, settings changes, cloud sign-in and out, sync events (P3.3). | P3.3 | AUTH-8 |
| Audit record fields and audit store API | Planned | The applicable field subset (request id, scheme, relayed flag, method, path, source, result, reason, status) and list, read, delete, and delete-by-filter routes (P3.3). Tenant, principal GUID, and permission fields do not apply. | P3.3 | AUTH-8 |
| Authorization failure response (`reason`, `requiredPermission`, `requestType`) | Planned | The remote-approval denial (`403` when `cloud.allowRemoteToolApproval` is off) still returns `ApiError("Forbidden", ...)`; it moves to the AUTH body with the `/v3.0` error contract. See note 3. | P3.1 | AUTH-9 |
| Effective permissions inspection | Not applicable, Planned equivalent | Single local user, no roles. UIs read what applies to them from `GET /v3.0/api/session` (scheme) and `GET /v3.0/api/chat/capabilities` (relayed, remote approval), and from `GET /v3.0/api/auth/context` (P3.1). | P3.1 | AUTH-13 |
| Server re-enforces every check; client gating is UI only | Applied | The remote-approval policy is enforced on the server for REST and WebSocket approvals as well as hidden in the dashboard. | `ChatAutoApproveSuite` | AUTH-13 |
| Observability: `auth_requests_total`, `authz_denials_total` | Planned | Auth instruments in `MuxTelemetry` with bounded labels (P5.1). Session, RBAC, and authorization-outcome counters do not apply beyond these. | P5.1 | AUTH-12 |
| HTTP headers | Applied in part | `Authorization` is used as above. The request id header is `X-Request-Id`, as the plan specifies (P1.3), not `x-request`. `x-token`, `x-session-token`, `x-api-key`, `x-tenant-guid`, `x-email`, `x-password`, `x-access-key`, `x-secret-key`, `x-date`, `x-nonce`, and `x-signature` are not applicable: single local user. | `RequestIdEchoed` | AUTH-11 |
| Tenant data isolation | Not applicable | Single local user, no tenants. | | AUTH-15 |
| Entity relationships and schema summary | Not applicable | No identity tables. | | AUTH-15 |
| Identity boundary: no automatic mapping of external identities | Applied | Mux Cloud identities never map to a local principal: a relayed request authenticates as the key holder through the forwarder, and Mux Cloud tokens never reach the machine. | `RelayedRequestsStillWork` | |
| Response codes (`400`, `401`, `403`, `404`, `409`, `429`) | Applied in part | `401` for a missing or wrong credential, `403` for a foreign origin or a relay-policy denial, `429` when rate limited, `400` for a `Host` that does not name the server. The full status-code set arrives with the `/v3.0` contract (P3.1, BA-24). | `HostHeaderRebindingRejected`, `FailedAuthRateLimited` | BA-24 |

### 1.3 Security best practices (AUTHENTICATION.md, Security Best Practices)

| # | Practice | Status | Notes |
| --- | --- | --- | --- |
| 1 | Password and secret handling | Applied | Secrets are compared in constant time and never returned (D21 excepted). |
| 2 | Token encryption with a random IV | Not applicable | Session values are random handles with no payload. |
| 3 | Key redaction | Applied | Responses report `apiKeySet`, never a value or preview. |
| 4 | Tenant isolation | Not applicable | Single local user, no tenants. |
| 5 | Active flags | Not applicable | No identity records. |
| 6 | Protected flags | Not applicable | No identity records. |
| 7 | Explicit deny | Not applicable | No roles or permissions. |
| 8 | Implicit deny | Applied | A request without a valid credential is refused (`401`); only health, OpenAPI, the dashboard page, and the sign-in routes are anonymous. |
| 9 | Admin bypass documented and audited | Not applicable | No bypass rules. |
| 10 | Request tracing | Applied in part | Request id in responses, error bodies, and logs; the trace id is in logs. Audit records carry them once P3.3 lands. |
| 11 | Least-privilege credentials | Not applicable | One key, one principal. |
| 12 | Admin endpoint hardening | Not applicable | No admin plane separate from the key holder. |
| 13 | Audit denials | Planned | P3.3. |
| 14 | Constant-time comparisons | Applied | `SecretComparer`. |
| 15 | Rate limiting on authentication | Applied | `FailedAuthLimiter`. |
| 16 | Client-side checks are UI only | Applied | Remote approval is enforced on the server. |
| 17 | Session revocation | Applied | `DELETE /v3.0/api/session`; every session ends on restart. |
| 18 | Replay protection | Applied | Bootstrap codes and tickets are single use and short-lived. |
| 19 | Immutable seeded roles | Not applicable | No roles. |

### 1.4 Notes for the owner

These rows depart from the letter of AUTHENTICATION.md in ways no decision records yet. Each is listed so it can be
recorded or changed.

1. **The local key over plain HTTP on a non-loopback bind.** The key and the dashboard sign-in travel in clear text if
   the user sets `rest.hostname` to a non-loopback address without `rest.ssl`. The default bind is `127.0.0.1`, where
   this is acceptable; the audit's AUTH-14 remediation covers only `/v3.0/api/cloud/login`.
2. **Session route names.** Mux uses `/v3.0/api/session` rather than the `/token` routes. D14 records the equivalent
   departure for Mux Cloud (`/v3.0/api/auth/*`) only.
3. **AUTH-9 and AUTH-12 have no plan task by row id.** The audit groups AUTH-9 with BA-24 (P3.1) and AUTH-12 with its
   telemetry workstream (P5.1); this record assumes those tasks.
