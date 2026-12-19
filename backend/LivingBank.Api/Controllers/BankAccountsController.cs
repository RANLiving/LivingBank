using LivingBank.Api.Data;
using LivingBank.Api.Domain.Entities;
using LivingBank.Api.Dtos;
using LivingBank.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LivingBank.Api.Controllers;

[ApiController]
[Route("api/bank-accounts")]
[Authorize]
public class BankAccountsController(AppDbContext db, IAuditService auditService, ITransactionExportService exportService) : ControllerBase
{
    // Prioridade de tipos de saldo do Enable Banking (ISO 20022) para escolher qual mostrar
    // como "saldo atual" — closing booked é o saldo contabilístico fechado do dia anterior,
    // preferimos interim available (saldo disponível em tempo real) quando existir. "OTHR"
    // fica por último porque é um tipo genérico, mas nalguns bancos/produtos é o único que
    // reporta um valor real (os tipos-padrão vêm todos a 0).
    private static readonly string[] BalanceTypePriority =
        ["interimAvailable", "ITAV", "closingBooked", "CLBD", "expected", "XPCD", "openingBooked", "OPBD", "OTHR"];

    [HttpGet]
    public async Task<ActionResult<List<BankAccountResponse>>> GetAll()
    {
        var accounts = await db.BankAccounts
            .Select(a => new
            {
                Account = a,
                LatestBalance = a.Balances
                    .OrderByDescending(b => b.FetchedAt)
                    .Select(b => new { b.Amount, b.BalanceType, b.FetchedAt })
                    .ToList(),
                TransactionCount = a.Transactions.Count(),
                CompanyName = a.Company != null ? a.Company.Name : null
            })
            .ToListAsync();

        var result = accounts.Select(x =>
        {
            // Mais recente de cada tipo (a lista já vem ordenada por FetchedAt desc).
            var latestByType = x.LatestBalance
                .GroupBy(b => b.BalanceType)
                .Select(g => g.First())
                .ToList();

            // 1) primeiro tipo da prioridade que tenha valor diferente de zero;
            // 2) senão, o primeiro tipo da prioridade que exista (mesmo que seja 0);
            // 3) senão, qualquer saldo não-zero;
            // 4) senão, o que houver.
            var picked =
                BalanceTypePriority.Select(t => latestByType.FirstOrDefault(b => b.BalanceType == t)).FirstOrDefault(b => b is not null && b.Amount != 0)
                ?? BalanceTypePriority.Select(t => latestByType.FirstOrDefault(b => b.BalanceType == t)).FirstOrDefault(b => b is not null)
                ?? latestByType.FirstOrDefault(b => b.Amount != 0)
                ?? latestByType.FirstOrDefault();

            return new BankAccountResponse(
                x.Account.Id, x.Account.Iban, x.Account.BankName, x.Account.DisplayName, x.Account.Currency,
                x.Account.IsActive, x.Account.ConsentValidUntil,
                picked is not null ? (decimal?)picked.Amount : null,
                picked is not null ? (DateTimeOffset?)picked.FetchedAt : null,
                x.TransactionCount, x.Account.CompanyId, x.CompanyName, x.Account.ConsentRevokedAt is not null);
        }).ToList();

        return Ok(result);
    }

    [HttpPost]
    [Authorize(Policy = Permissions.ManageBankAccounts)]
    public async Task<ActionResult<BankAccountResponse>> Create(CreateBankAccountRequest request)
    {
        var account = new BankAccount
        {
            EnableBankingAccountId = request.EnableBankingAccountId,
            Iban = request.Iban,
            BankName = request.BankName,
            DisplayName = request.DisplayName,
            Currency = string.IsNullOrWhiteSpace(request.Currency) ? "EUR" : request.Currency,
            AspspName = request.AspspName,
            AspspCountry = string.IsNullOrWhiteSpace(request.AspspCountry) ? "PT" : request.AspspCountry,
            SessionId = request.SessionId,
            ConsentValidUntil = request.ConsentValidUntil,
            CompanyId = request.CompanyId
        };
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        await auditService.LogAsync(GetCurrentUserId(), "BankAccount.Create", $"conta={account.DisplayName} iban={account.Iban}");
        return Ok(new BankAccountResponse(account.Id, account.Iban, account.BankName, account.DisplayName, account.Currency, account.IsActive, account.ConsentValidUntil, null, null, 0, account.CompanyId, null));
    }

    [HttpPatch("{id}/deactivate")]
    [Authorize(Policy = Permissions.ManageBankAccounts)]
    public async Task<IActionResult> Deactivate(Guid id)
    {
        var account = await db.BankAccounts.FindAsync(id);
        if (account is null) return NotFound();
        account.IsActive = false;
        await db.SaveChangesAsync();
        await auditService.LogAsync(GetCurrentUserId(), "BankAccount.Deactivate", $"conta={account.DisplayName}");
        return NoContent();
    }

    [HttpPatch("{id}/company")]
    [Authorize(Policy = Permissions.ManageBankAccounts)]
    public async Task<IActionResult> AssignCompany(Guid id, AssignCompanyRequest request)
    {
        var account = await db.BankAccounts.FindAsync(id);
        if (account is null) return NotFound();

        if (request.CompanyId.HasValue && !await db.Companies.AnyAsync(c => c.Id == request.CompanyId.Value))
            return BadRequest(new { error = "Empresa não encontrada." });

        account.CompanyId = request.CompanyId;
        await db.SaveChangesAsync();
        await auditService.LogAsync(GetCurrentUserId(), "BankAccount.AssignCompany", $"conta={account.DisplayName} empresaId={request.CompanyId}");
        return NoContent();
    }

    [HttpGet("{id}/balances")]
    public async Task<ActionResult<List<BalanceResponse>>> GetBalances(Guid id, [FromQuery] int take = 30)
    {
        var balances = await db.Balances
            .Where(b => b.BankAccountId == id)
            .OrderByDescending(b => b.FetchedAt)
            .Take(take)
            .Select(b => new BalanceResponse(b.Id, b.BalanceType, b.Amount, b.Currency, b.ReferenceDate, b.FetchedAt))
            .ToListAsync();
        return Ok(balances);
    }

    /// <summary>
    /// Lista paginada dos movimentos de uma conta, com filtros por data, texto livre
    /// (descrição ou contraparte) e tipo (crédito/débito). Devolve o total de resultados
    /// (antes da paginação) para o frontend construir a navegação de páginas.
    /// </summary>
    [HttpGet("{id}/transactions")]
    public async Task<ActionResult<PagedTransactionsResponse>> GetTransactions(
        Guid id,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? search,
        [FromQuery] string? type,
        [FromQuery] decimal? minAmount,
        [FromQuery] decimal? maxAmount,
        [FromQuery] string? category,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);

        var query = db.Transactions.Where(t => t.BankAccountId == id);
        if (from.HasValue) query = query.Where(t => t.BookingDate >= from.Value);
        if (to.HasValue) query = query.Where(t => t.BookingDate <= to.Value);
        if (type is "CRDT" or "DBIT") query = query.Where(t => t.CreditDebitIndicator == type);
        // Valores em módulo (sem sinal): "entre 100 e 500" apanha débitos e créditos.
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(t => t.Category == category);
        if (minAmount.HasValue) query = query.Where(t => (t.Amount < 0 ? -t.Amount : t.Amount) >= minAmount.Value);
        if (maxAmount.HasValue) query = query.Where(t => (t.Amount < 0 ? -t.Amount : t.Amount) <= maxAmount.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(t =>
                t.Description.ToLower().Contains(term) ||
                (t.CounterpartyName != null && t.CounterpartyName.ToLower().Contains(term)));
        }

        var total = await query.CountAsync();
        var transactions = await query
            .OrderByDescending(t => t.BookingDate).ThenByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new TransactionResponse(t.Id, t.Amount, t.Currency, t.CreditDebitIndicator, t.BookingDate, t.ValueDate, t.Description, t.CounterpartyName, t.Status, t.IsExported, t.Category))
            .ToListAsync();

        return Ok(new PagedTransactionsResponse(transactions, total, page, pageSize));
    }

    /// <summary>Define a categoria de um movimento à mão. Fica marcada como manual: as regras não a alteram.</summary>
    [HttpPut("{id}/transactions/{txId:long}/category")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<IActionResult> SetTransactionCategory(Guid id, long txId, SetCategoryRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Category)) return BadRequest(new { error = "A categoria é obrigatória." });
        var tx = await db.Transactions.FirstOrDefaultAsync(t => t.Id == txId && t.BankAccountId == id);
        if (tx is null) return NotFound();

        tx.Category = request.Category.Trim();
        tx.CategoryManual = true;
        await db.SaveChangesAsync();
        await auditService.LogAsync(GetCurrentUserId(), "Transaction.SetCategory", $"movimento {txId} → {tx.Category}");
        return NoContent();
    }

    /// <summary>
    /// Gera o Excel dos movimentos do período/âmbito escolhido e marca-os como exportados.
    /// Os movimentos nunca são eliminados da base de dados — a exportação é apenas uma marca.
    /// </summary>
    [HttpPost("{id}/transactions/export")]
    public async Task<IActionResult> ExportTransactions(Guid id, ExportTransactionsRequest request)
    {
        var (content, fileName) = await exportService.ExportAsync(id, request);
        await auditService.LogAsync(GetCurrentUserId(), "Transaction.Export", $"conta={id} âmbito={request.Scope} período={request.Period} ficheiro={fileName}");
        return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }

    private Guid? GetCurrentUserId()
    {
        var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return claim is not null ? Guid.Parse(claim) : null;
    }
}
