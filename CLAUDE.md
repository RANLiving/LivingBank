# CLAUDE.md

Orientação para o Claude Code ao trabalhar neste repositório.

## O que é

LivingBank: app interna da Living Tours que liga ao **Enable Banking** (PSD2) para ler saldos e
movimentos das contas bancárias das empresas do grupo, guarda tudo em PostgreSQL por conta e
disponibiliza a informação em web e numa app Android (APK via Capacitor). Multiutilizador com roles
`Admin` / `Manager` / `Viewer`, exportação de movimentos para Excel e sincronização agendada 4x/dia.

## Stack

- **Backend**: ASP.NET Core 9 Web API (`net9.0`, `global.json` SDK 9.0.100 rollForward), EF Core 9 +
  Npgsql (PostgreSQL), ASP.NET Identity + JWT Bearer, Quartz.NET, ClosedXML (export Excel), BCrypt, SMTP.
- **Frontend**: React + Vite + TypeScript, react-router, axios, oxlint; Capacitor (Android) +
  `capacitor-native-biometric` (login por impressão digital no APK).
- **Testes**: xUnit (`backend/LivingBank.Tests`), EF InMemory + `WebApplicationFactory`, sem PostgreSQL.
- **Deploy**: Render (backend Docker, `render.yaml`), Vercel (frontend, `frontend/vercel.json`), Neon (Postgres),
  GitHub Actions (cron externo + testes).

## Estrutura

```
LivingBank.sln
backend/LivingBank.Api/
  Program.cs            DI, JWT, policies por role, CORS "Frontend", Quartz, migrações + seed no arranque
  Controllers/          api/auth, api/bank-accounts, api/bank-link (fluxo Enable Banking), api/companies,
                        api/sync (force, schedule, logs, external-trigger), api/users, api/logs
  Integrations/EnableBanking/  cliente HTTP + DTOs (JWT assinado com a chave privada .pem)
  Services/             SyncService, TransactionExportService, EmailSender, UserInviteService, PasswordPolicy, Jwt...
  Jobs/ScheduledSyncJob.cs     corre a cada 5 min e compara com os 4 horários de SyncSchedule
  Middleware/           AuditLogging, ErrorHandling (→ ErrorLog), PasswordExpiry
  Domain/Entities/      User/Role, Company, BankAccount, UserBankAccountAccess, Balance, Transaction,
                        SyncSchedule, SyncLog, AuditLog, ErrorLog
  Data/                 AppDbContext, DbSeeder, Migrations/ (EF Core)
backend/LivingBank.Tests/   testes xUnit + TestSupport/ (ApiFactory, InMemoryDb)
frontend/src/           pages/ (Dashboard, AccountDetail, LinkAccount/LinkCallback, Companies, Users,
                        Schedule, Logs, Login/SetPassword/ChangePassword, Privacy/Terms), api/, context/, components/
frontend/android/       projeto Android gerado pelo Capacitor (appId com.livingtours.livingbank)
.github/workflows/      backend-tests.yml (CI) · enable-banking-cron.yml (06/12/18/23 UTC → external-trigger)
```

## Correr localmente

```powershell
# Backend (http://localhost:5298 pelo launchSettings; https 7175 no perfil https)
cd backend/LivingBank.Api; dotnet run
# Testes
dotnet test backend/LivingBank.Tests/LivingBank.Tests.csproj
# Frontend (Vite, porta 5173) — ou preview "livingbank-frontend" em D:\Dev\Claude\.claude\launch.json
cd frontend; npm run dev        # build: npm run build (tsc -b && vite build); lint: npm run lint
# APK
npm run build; npx cap sync android; npx cap open android
```

- Config local do backend em `appsettings.Development.json` (gitignored) ou `dotnet user-secrets`:
  `ConnectionStrings:Default` (Postgres local em `localhost:5433`, BD `livingbank`), `Jwt:Secret`, `Seed:*`.
  Enable Banking (`EnableBanking:ApplicationId`, `PrivateKeyPem`, `RedirectUrl`, `FrontendCallbackUrl`,
  `ExternalCronSecret`) e SMTP (`Email:*`) ficam vazios em `appsettings.json` — preencher via user-secrets.
- Frontend: `VITE_API_URL` (`frontend/.env`, a partir de `.env.example`).
- Migrações EF correm automaticamente no arranque; o admin é criado por `DbSeeder` só se não houver utilizadores.

## Base de dados / integrações

- PostgreSQL via EF Core; esquema = entidades em `Domain/Entities` + Identity. Nova migração:
  `dotnet ef migrations add <Nome> -p backend/LivingBank.Api` (não aplicar à mão — o arranque faz `MigrateAsync`).
- **Enable Banking**: `api/bank-link/aspsps` → `authorize` → `callback` → `session/{id}/accounts` → `save`.
  Limite `EnableBanking:MaxDailySyncsPerAccount` (default 4) aplicado também ao `POST api/sync/force/{id}` (429).
- **Cron externo**: `POST api/sync/external-trigger` com segredo `ExternalCronSecret` (GitHub secrets
  `LIVINGBANK_API_URL`, `LIVINGBANK_CRON_SECRET`) para acordar o Render free tier. Os horários do workflow
  têm de acompanhar os definidos no ecrã "Agendamento" (`SyncSchedule`).
- **SMTP**: convites de utilizador / definir password (`UserInviteService`), emails multipart.

## Convenções e armadilhas

- **Portas desalinhadas em dev**: o frontend usa `http://localhost:5000` por omissão (`api/client.ts` e
  `.env.example`) mas `dotnet run` escuta em 5298 e não existe `frontend/.env` — criar `.env` com
  `VITE_API_URL=http://localhost:5298` ou arrancar o backend com `--urls http://localhost:5000`.
  No Docker/Render a API escuta em 8080.
- CORS: com `Cors:AllowedOrigins` vazio (caso do Development) aceita qualquer origem sem credenciais.
- Dados bancários sensíveis (PSD2/RGPD): nunca commitar `appsettings.Development.json`, `.pem` ou segredos.
- `PasswordExpiryMiddleware` força mudança de password expirada; `AuditLoggingMiddleware` regista todas as escritas.
- Montantes formatados `# ### ##0.00` (`frontend/src/utils/format.ts`); a lista de movimentos é paginada
  no servidor (50/100/200/500) e o frontend avisa se a API ainda responde no formato antigo (deploy assíncrono).
- Commits e UI em português.

## Branch / repositório

Repositório GitHub `RANLiving/LivingBank`, checkout em `main` (único branch local; existe `origin/tests/backend-unit-integration`,
cujo conteúdo entrou em `main` por squash no PR #1 — `78d4e7b`). Não há worktree `-develop` — trabalha-se diretamente em `main`. Único ficheiro não
versionado: `.serena/`.
