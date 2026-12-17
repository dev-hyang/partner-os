# Partner OS · review queue web app

React 19 + Vite + TypeScript (ADR-0002, ADR-0019). Plain CSS, no UI kit. Source text is untrusted (ADR-0006) and is rendered as text only; the host serves the build with a strict CSP.

```powershell
fnm use              # Node from .node-version
npm ci
npm run dev          # http://127.0.0.1:5173, proxies /api to the host on http://127.0.0.1:5080
npm run lint         # max-lines 300, max-lines-per-function 50, no dangerouslySetInnerHTML
npm run typecheck
npm test             # Vitest + Testing Library
npm run build        # into src/PartnerOs.Host/wwwroot (git-ignored), served by the host
```

Sign-in uses the instance's single local account. Set its hash once, for example with user secrets on the host project:

```powershell
"<password>" | dotnet run --project ../src/PartnerOs.Host -- hash-password
dotnet user-secrets set "Auth:LocalAccount:PasswordHash" "<hash>" --project ../src/PartnerOs.Host
```
