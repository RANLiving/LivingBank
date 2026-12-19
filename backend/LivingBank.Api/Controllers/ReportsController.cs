using LivingBank.Api.Data;
using LivingBank.Api.Domain.Entities;
using LivingBank.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LivingBank.Api.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize]
public class ReportsController(AppDbContext db) : ControllerBase
{
    public record DuplicateItem(long Id, DateOnly BookingDate, decimal Amount, string Currency, string? CounterpartyName, string Description);
    public record DuplicateGroup(Guid BankAccountId, DateOnly BookingDate, decimal Amount, string? CounterpartyName, int Count, List<DuplicateItem> Items);
    public record MonthlyRow(string Month, decimal Income, decimal Expenses, decimal Net, string Currency);
    public record SyncHealth(Guid BankAccountId, string DisplayName, bool IsActive, DateTimeOffset? LastSyncAt, string? LastStatus, int FailuresLast24h, DateTimeOffset? ConsentValidUntil, bool ConsentWarning);
    public record HealthResponse(int ErrorsLast24h, List<SyncHealth> Accounts);

    /// <summary>Movimentos com mesma data, valor e contraparte (possíveis lançamentos repetidos).</summary>
    [HttpGet("duplicates")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<List<DuplicateGroup>>> Duplicates([FromQuery] Guid? accountId)
    {
        var query = db.Transactions.AsQueryable();
        if (accountId.HasValue) query = query.Where(t => t.BankAccountId == accountId.Value);

        var rows = await query
            .Select(t => new { t.Id, t.BankAccountId, t.BookingDate, t.Amount, t.Currency, t.CounterpartyName, t.Description })
            .ToListAsync();

        var dismissed = (await db.DuplicateDismissals
            .Select(d => new { d.BankAccountId, d.BookingDate, d.Amount, d.Counterparty })
            .ToListAsync())
            .Select(d => (d.BankAccountId, d.BookingDate, d.Amount, d.Counterparty))
            .ToHashSet();

        var groups = rows
            .GroupBy(r => new { r.BankAccountId, r.BookingDate, Amount = Math.Abs(r.Amount), Counterparty = (r.CounterpartyName ?? "").ToLowerInvariant() })
            .Where(g => g.Count() > 1)
            .Where(g => !dismissed.Contains((g.Key.BankAccountId, g.Key.BookingDate, g.Key.Amount, g.Key.Counterparty)))
            .OrderByDescending(g => g.Key.BookingDate)
            .Take(200)
            .Select(g => new DuplicateGroup(
                g.Key.BankAccountId, g.Key.BookingDate, g.Key.Amount, g.First().CounterpartyName, g.Count(),
                g.Select(r => new DuplicateItem(r.Id, r.BookingDate, r.Amount, r.Currency, r.CounterpartyName, r.Description)).ToList()))
            .ToList();

        return Ok(groups);
    }

    /// <summary>Entradas, saídas e saldo líquido por mês, de uma conta.</summary>
    [HttpGet("monthly")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<List<MonthlyRow>>> Monthly([FromQuery] Guid accountId)
    {
        var rows = await db.Transactions
            .Where(t => t.BankAccountId == accountId)
            .Select(t => new { t.BookingDate, t.Amount, t.CreditDebitIndicator, t.Currency })
            .ToListAsync();

        var result = rows
            .GroupBy(r => new { Month = $"{r.BookingDate.Year:D4}-{r.BookingDate.Month:D2}", r.Currency })
            .Select(g => new MonthlyRow(
                g.Key.Month,
                g.Where(x => x.CreditDebitIndicator == "CRDT").Sum(x => Math.Abs(x.Amount)),
                g.Where(x => x.CreditDebitIndicator != "CRDT").Sum(x => Math.Abs(x.Amount)),
                g.Sum(x => ReportMath.Signed(x.Amount, x.CreditDebitIndicator)),
                g.Key.Currency))
            .OrderByDescending(m => m.Month)
            .ToList();

        return Ok(result);
    }

    public record BudgetRow(string Category, decimal Budget, decimal Actual, decimal Variance, decimal ExecutionPercent, string Currency);

    /// <summary>Orçamento vs real por categoria, num mês (despesas = saídas do extrato).</summary>
    [HttpGet("budget-vs-actual")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<List<BudgetRow>>> BudgetVsActual([FromQuery] int year, [FromQuery] int month, [FromQuery] Guid? companyId)
    {
        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1);

        var budgetsQuery = db.Budgets.Where(b => b.Year == year && b.Month == month);
        var txQuery = db.Transactions.Where(t => t.BookingDate >= start && t.BookingDate < end && t.CreditDebitIndicator == "DBIT");
        if (companyId.HasValue)
        {
            budgetsQuery = budgetsQuery.Where(b => b.CompanyId == companyId);
            txQuery = txQuery.Where(t => t.BankAccount!.CompanyId == companyId);
        }

        var budgets = await budgetsQuery.ToListAsync();
        var spent = await txQuery.Select(t => new { t.Category, t.Amount, t.Currency }).ToListAsync();

        var actualByCategory = spent
            .GroupBy(s => s.Category ?? CategoryClassifier.Default)
            .ToDictionary(g => g.Key, g => g.Sum(x => Math.Abs(x.Amount)));
        var budgetByCategory = budgets.GroupBy(b => b.Category).ToDictionary(g => g.Key, g => g.Sum(b => b.Amount));

        var categories = actualByCategory.Keys.Union(budgetByCategory.Keys).OrderBy(c => c).ToList();
        var currency = spent.FirstOrDefault()?.Currency ?? budgets.FirstOrDefault()?.Currency ?? "EUR";
        var rows = categories.Select(c =>
        {
            var budget = budgetByCategory.GetValueOrDefault(c);
            var actual = actualByCategory.GetValueOrDefault(c);
            return new BudgetRow(c, budget, actual, PlanningMath.Variance(budget, actual),
                PlanningMath.ExecutionPercent(budget, actual), currency);
        }).ToList();
        return Ok(rows);
    }

    public record CompanyRow(string Company, string Currency, decimal Income, decimal Expenses, decimal Net, int Accounts);

    /// <summary>Consolidado por empresa e moeda (moedas nunca são somadas entre si).</summary>
    [HttpGet("by-company")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<List<CompanyRow>>> ByCompany([FromQuery] DateOnly? from, [FromQuery] DateOnly? to)
    {
        var query = db.Transactions.AsQueryable();
        if (from.HasValue) query = query.Where(t => t.BookingDate >= from.Value);
        if (to.HasValue) query = query.Where(t => t.BookingDate <= to.Value);

        var rows = await query.Select(t => new
        {
            Company = t.BankAccount!.Company != null ? t.BankAccount.Company.Name : "Sem empresa",
            t.BankAccountId,
            t.Amount,
            t.CreditDebitIndicator,
            t.Currency
        }).ToListAsync();

        var result = rows
            .GroupBy(r => new { r.Company, r.Currency })
            .Select(g => new CompanyRow(g.Key.Company, g.Key.Currency,
                g.Where(x => x.CreditDebitIndicator == "CRDT").Sum(x => Math.Abs(x.Amount)),
                g.Where(x => x.CreditDebitIndicator != "CRDT").Sum(x => Math.Abs(x.Amount)),
                g.Sum(x => ReportMath.Signed(x.Amount, x.CreditDebitIndicator)),
                g.Select(x => x.BankAccountId).Distinct().Count()))
            .OrderBy(r => r.Company).ThenBy(r => r.Currency)
            .ToList();
        return Ok(result);
    }

    public record AuditRow(DateTimeOffset Timestamp, string? UserName, string Action, string? Details);

    private static readonly string[] CriticalPrefixes =
        ["Alert.", "Digest.", "Consent.", "CategoryRule.", "Planning.", "Budget.", "Transaction.", "Sync.", "Export.", "Auth.Login"];

    /// <summary>Ações sensíveis para a direção: alertas, categorias, pagamentos, orçamentos, sincronizações e exportações.</summary>
    [HttpGet("audit-trail")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<List<AuditRow>>> AuditTrail([FromQuery] int days = 30)
    {
        var since = DateTimeOffset.UtcNow.AddDays(-Math.Clamp(days, 1, 365));
        var logs = await db.AuditLogs.Where(a => a.Timestamp >= since).OrderByDescending(a => a.Timestamp).Take(2000).ToListAsync();
        var filtered = logs
            .Where(a => CriticalPrefixes.Any(p => a.Action.StartsWith(p, StringComparison.Ordinal)))
            .Take(200)
            .Select(a => new AuditRow(a.Timestamp, a.UserName, a.Action, a.Details))
            .ToList();
        return Ok(filtered);
    }

    public record PlannedForecastResponse(decimal CurrentBalance, string Currency, decimal In30Days, decimal In60Days, decimal In90Days, decimal ApprovedOutflowsNext30, decimal ApprovedInflowsNext30);

    /// <summary>Previsão com contas a pagar e a receber aprovadas (pendentes e liquidados ficam de fora).</summary>
    [HttpGet("planned-forecast")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<PlannedForecastResponse>> PlannedForecast([FromQuery] Guid accountId)
    {
        var current = await CurrentBalance(accountId);
        var (avgIn, avgOut) = await AverageDailyFlows(accountId);
        var avg = avgIn - avgOut;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var planned = await db.PlannedItems
            .Where(p => p.Status == PlannedStatus.Approved && p.BankAccountId == accountId)
            .Select(p => new { p.Amount, p.DueDate })
            .ToListAsync();
        decimal Upto(int days) => planned.Where(p => p.DueDate <= today.AddDays(days)).Sum(p => p.Amount);

        var next30 = planned.Where(p => p.DueDate <= today.AddDays(30)).ToList();
        return Ok(new PlannedForecastResponse(current, "EUR",
            ReportMath.ProjectBalance(current, avg, 30) + Upto(30),
            ReportMath.ProjectBalance(current, avg, 60) + Upto(60),
            ReportMath.ProjectBalance(current, avg, 90) + Upto(90),
            next30.Where(p => p.Amount < 0).Sum(p => Math.Abs(p.Amount)),
            next30.Where(p => p.Amount > 0).Sum(p => p.Amount)));
    }

    /// <summary>Exportação CSV para o contabilista (Excel pt-PT: separador ponto e vírgula, UTF-8 com BOM).</summary>
    [HttpGet("accounting-export")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> AccountingExport([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] Guid? companyId)
    {
        var query = db.Transactions.Where(t => t.BookingDate >= from && t.BookingDate <= to);
        if (companyId.HasValue) query = query.Where(t => t.BankAccount!.CompanyId == companyId);

        var rows = await query.OrderBy(t => t.BookingDate).ThenBy(t => t.Id).Select(t => new
        {
            t.BookingDate,
            Company = t.BankAccount!.Company != null ? t.BankAccount.Company.Name : "",
            Account = t.BankAccount!.DisplayName,
            t.Description,
            t.CounterpartyName,
            t.Category,
            t.Amount,
            t.CreditDebitIndicator,
            t.Currency,
            t.ExternalId
        }).ToListAsync();

        var sb = new System.Text.StringBuilder();
        sb.AppendLine(PlanningMath.CsvLine(new[] { "Data", "Empresa", "Conta", "Descrição", "Contraparte", "Categoria", "Débito", "Crédito", "Moeda", "Referência" }));
        foreach (var r in rows)
        {
            var abs = PlanningMath.FormatAmount(Math.Abs(r.Amount));
            var isDebit = r.CreditDebitIndicator != "CRDT";
            sb.AppendLine(PlanningMath.CsvLine(new[]
            {
                r.BookingDate.ToString("yyyy-MM-dd"), r.Company, r.Account, r.Description, r.CounterpartyName,
                r.Category ?? CategoryClassifier.Default,
                isDebit ? abs : "", isDebit ? "" : abs,
                r.Currency, r.ExternalId
            }));
        }

        var bom = new byte[] { 0xEF, 0xBB, 0xBF };
        var bytes = bom.Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv", $"movimentos-{from:yyyyMMdd}-{to:yyyyMMdd}.csv");
    }

    public record DismissRequest(Guid BankAccountId, DateOnly BookingDate, decimal Amount, string? CounterpartyName);

    /// <summary>Marca um grupo de possíveis duplicados como "não é duplicado" (Admin/Manager com acesso a movimentos).</summary>
    [HttpPost("duplicates/dismiss")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<IActionResult> DismissDuplicate(DismissRequest request)
    {
        var counterparty = (request.CounterpartyName ?? "").ToLowerInvariant();
        var amount = Math.Abs(request.Amount);
        var exists = await db.DuplicateDismissals.AnyAsync(d => d.BankAccountId == request.BankAccountId
            && d.BookingDate == request.BookingDate && d.Amount == amount && d.Counterparty == counterparty);
        if (exists) return NoContent();

        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        db.DuplicateDismissals.Add(new DuplicateDismissal
        {
            BankAccountId = request.BankAccountId,
            BookingDate = request.BookingDate,
            Amount = amount,
            Counterparty = counterparty,
            DismissedByUserId = userId is null ? null : Guid.Parse(userId)
        });
        await db.SaveChangesAsync();
        return NoContent();
    }

    public record StressResponse(Guid BankAccountId, decimal IncomeDrop, decimal StressedDailyNet, decimal In90Days, int? RunwayDays);

    /// <summary>Simulação de stress: entradas reduzidas em X%, saídas mantidas.</summary>
    [HttpGet("stress")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<StressResponse>> Stress([FromQuery] Guid accountId, [FromQuery] decimal incomeDrop = 0.2m)
    {
        var current = await CurrentBalance(accountId);
        var (avgIn, avgOut) = await AverageDailyFlows(accountId);
        var stressed = ReportMath.StressedDailyNet(avgIn, avgOut, incomeDrop);
        return Ok(new StressResponse(accountId, Math.Clamp(incomeDrop, 0m, 1m), stressed,
            ReportMath.ProjectBalance(current, stressed, 90), ReportMath.RunwayDays(current, stressed)));
    }

    public record TrafficLightItem(Guid BankAccountId, string DisplayName, string Status, int? RunwayDays, bool AlertTriggered, bool ConsentExpired, bool ConsentWarning);

    /// <summary>Semáforo por conta para a página inicial da direção.</summary>
    [HttpGet("traffic-light")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<List<TrafficLightItem>>> TrafficLight()
    {
        var now = DateTimeOffset.UtcNow;
        var accounts = await db.BankAccounts.Where(a => a.IsActive).OrderBy(a => a.DisplayName).ToListAsync();
        var result = new List<TrafficLightItem>();
        foreach (var a in accounts)
        {
            var current = await CurrentBalance(a.Id);
            var (avgIn, avgOut) = await AverageDailyFlows(a.Id);
            var avg = avgIn - avgOut;
            var runway = ReportMath.RunwayDays(current, avg);
            var alert = await db.BalanceAlertRules.FirstOrDefaultAsync(r => r.BankAccountId == a.Id && r.IsActive);
            var expired = a.ConsentValidUntil is not null && a.ConsentValidUntil <= now;
            var warning = ReportMath.ConsentNeedsWarning(a.ConsentValidUntil, now) && !expired;
            var alertOn = alert?.IsTriggered ?? false;
            result.Add(new TrafficLightItem(a.Id, a.DisplayName,
                ReportMath.TrafficLight(runway, alertOn, expired, warning), runway, alertOn, expired, warning));
        }
        return Ok(result);
    }

    private async Task<decimal> CurrentBalance(Guid accountId)
    {
        var latest = await db.Balances.Where(b => b.BankAccountId == accountId)
            .OrderByDescending(b => b.FetchedAt).FirstOrDefaultAsync();
        return latest?.Amount ?? 0m;
    }

    private async Task<(decimal AvgIn, decimal AvgOut)> AverageDailyFlows(Guid accountId)
    {
        var since = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-90));
        var flows = await db.Transactions
            .Where(t => t.BankAccountId == accountId && t.BookingDate >= since)
            .Select(t => new { t.Amount, t.CreditDebitIndicator })
            .ToListAsync();
        var inSum = flows.Where(f => f.CreditDebitIndicator == "CRDT").Sum(f => Math.Abs(f.Amount));
        var outSum = flows.Where(f => f.CreditDebitIndicator != "CRDT").Sum(f => Math.Abs(f.Amount));
        return (Math.Round(inSum / 90m, 2), Math.Round(outSum / 90m, 2));
    }

    public record ForecastResponse(decimal CurrentBalance, string Currency, decimal AverageDailyNet, decimal In30Days, decimal In60Days, decimal In90Days, int? RunwayDays, DateTimeOffset? AsOf);

    /// <summary>Previsão simples de saldo: ritmo médio dos últimos 90 dias aplicado ao saldo atual.</summary>
    [HttpGet("forecast")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<ForecastResponse>> Forecast([FromQuery] Guid accountId)
    {
        var account = await db.BankAccounts.FirstOrDefaultAsync(a => a.Id == accountId);
        if (account is null) return NotFound();

        var latest = await db.Balances.Where(b => b.BankAccountId == accountId)
            .OrderByDescending(b => b.FetchedAt).FirstOrDefaultAsync();
        var current = latest?.Amount ?? 0m;

        var since = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-90));
        var flows = await db.Transactions
            .Where(t => t.BankAccountId == accountId && t.BookingDate >= since)
            .Select(t => new { t.Amount, t.CreditDebitIndicator })
            .ToListAsync();
        var avg = ReportMath.AverageDailyNet(flows.Select(f => ReportMath.Signed(f.Amount, f.CreditDebitIndicator)), 90);

        return Ok(new ForecastResponse(current, latest?.Currency ?? "EUR", avg,
            ReportMath.ProjectBalance(current, avg, 30),
            ReportMath.ProjectBalance(current, avg, 60),
            ReportMath.ProjectBalance(current, avg, 90),
            ReportMath.RunwayDays(current, avg),
            latest?.FetchedAt));
    }

    /// <summary>Estado do sistema (Admin): última sincronização, falhas nas últimas 24 h e consentimentos.</summary>
    [HttpGet("health")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<HealthResponse>> Health()
    {
        var now = DateTimeOffset.UtcNow;
        var since = now.AddHours(-24);
        var errors = await db.ErrorLogs.CountAsync(e => e.Timestamp >= since);

        var accounts = await db.BankAccounts.OrderBy(a => a.DisplayName).ToListAsync();
        var list = new List<SyncHealth>();
        foreach (var a in accounts)
        {
            var last = await db.SyncLogs.Where(s => s.BankAccountId == a.Id)
                .OrderByDescending(s => s.StartedAt).FirstOrDefaultAsync();
            var failures = await db.SyncLogs.CountAsync(s => s.BankAccountId == a.Id
                && s.StartedAt >= since && s.Status == SyncStatus.Failure);
            list.Add(new SyncHealth(a.Id, a.DisplayName, a.IsActive, last?.StartedAt,
                last?.Status.ToString(), failures, a.ConsentValidUntil,
                ReportMath.ConsentNeedsWarning(a.ConsentValidUntil, now)));
        }
        return Ok(new HealthResponse(errors, list));
    }
}
