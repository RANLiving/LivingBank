using System.Security.Claims;
using LivingBank.Api.Data;
using LivingBank.Api.Domain.Entities;
using LivingBank.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LivingBank.Api.Controllers;

/// <summary>Contas a pagar e a receber (com aprovação acima do limite) e orçamentos mensais.</summary>
[ApiController]
[Route("api/planning")]
[Authorize]
public class PlanningController(AppDbContext db, IAuditService auditService, IConfiguration config) : ControllerBase
{
    public record PlannedRequest(Guid? BankAccountId, string Description, string? Counterparty, decimal Amount, string? Currency, DateOnly DueDate);
    public record PlannedResponse(long Id, Guid? BankAccountId, string Description, string? Counterparty, decimal Amount, string Currency, DateOnly DueDate, string Status, bool RequiresApproval, DateTimeOffset? ApprovedAt);
    public record BudgetRequest(Guid? CompanyId, string Category, int Year, int Month, decimal Amount, string? Currency);
    public record BudgetResponse(long Id, Guid? CompanyId, string Category, int Year, int Month, decimal Amount, string Currency);

    /// <summary>Limite acima do qual um pagamento precisa de aprovação (appsettings "Approvals:Threshold", default 1000).</summary>
    private decimal ApprovalThreshold => config.GetValue<decimal?>("Approvals:Threshold") ?? 1000m;

    [HttpGet]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<List<PlannedResponse>>> List([FromQuery] string? status, [FromQuery] int take = 200)
    {
        var query = db.PlannedItems.AsQueryable();
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<PlannedStatus>(status, true, out var parsed))
            query = query.Where(p => p.Status == parsed);

        var items = await query.OrderBy(p => p.DueDate).Take(Math.Clamp(take, 1, 1000)).ToListAsync();
        return Ok(items.Select(ToResponse));
    }

    [HttpPost]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<PlannedResponse>> Create(PlannedRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Description)) return BadRequest(new { error = "A descrição é obrigatória." });
        if (request.Amount == 0) return BadRequest(new { error = "O valor não pode ser zero." });

        var needsApproval = PlanningMath.RequiresApproval(request.Amount, ApprovalThreshold);
        var item = new PlannedItem
        {
            BankAccountId = request.BankAccountId,
            Description = request.Description.Trim(),
            Counterparty = request.Counterparty?.Trim(),
            Amount = request.Amount,
            Currency = string.IsNullOrWhiteSpace(request.Currency) ? "EUR" : request.Currency!.ToUpperInvariant(),
            DueDate = request.DueDate,
            RequiresApproval = needsApproval,
            Status = needsApproval ? PlannedStatus.Pending : PlannedStatus.Approved,
            CreatedByUserId = CurrentUserId()
        };
        db.PlannedItems.Add(item);
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "Planning.Create",
            $"{item.Description}: {item.Amount:0.00} {item.Currency} em {item.DueDate:yyyy-MM-dd} ({item.Status})");
        return Ok(ToResponse(item));
    }

    /// <summary>Aprova um item pendente. Quem criou não pode aprovar: é preciso um segundo responsável (Admin).</summary>
    [HttpPost("{id:long}/approve")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<PlannedResponse>> Approve(long id)
    {
        var item = await db.PlannedItems.FindAsync(id);
        if (item is null) return NotFound();
        if (item.Status != PlannedStatus.Pending) return BadRequest(new { error = "Só se aprova um item pendente." });

        var approver = CurrentUserId();
        if (approver is null || !PlanningMath.CanApprove(item.CreatedByUserId, approver.Value))
            return StatusCode(403, new { error = "Não podes aprovar um pagamento que criaste tu." });

        item.Status = PlannedStatus.Approved;
        item.ApprovedByUserId = approver;
        item.ApprovedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(approver, "Planning.Approve", $"item {id}: {item.Description} {item.Amount:0.00} {item.Currency}");
        return Ok(ToResponse(item));
    }

    [HttpPost("{id:long}/reject")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<PlannedResponse>> Reject(long id)
    {
        var item = await db.PlannedItems.FindAsync(id);
        if (item is null) return NotFound();
        if (item.Status != PlannedStatus.Pending) return BadRequest(new { error = "Só se rejeita um item pendente." });
        item.Status = PlannedStatus.Rejected;
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "Planning.Reject", $"item {id}");
        return Ok(ToResponse(item));
    }

    /// <summary>Marca como liquidado: sai da previsão, porque o movimento real já está no extrato.</summary>
    [HttpPost("{id:long}/paid")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<ActionResult<PlannedResponse>> MarkPaid(long id)
    {
        var item = await db.PlannedItems.FindAsync(id);
        if (item is null) return NotFound();
        if (item.Status != PlannedStatus.Approved) return BadRequest(new { error = "Só se marca como pago um item aprovado." });
        item.Status = PlannedStatus.Paid;
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "Planning.Paid", $"item {id}");
        return Ok(ToResponse(item));
    }

    [HttpDelete("{id:long}")]
    [Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Delete(long id)
    {
        var item = await db.PlannedItems.FindAsync(id);
        if (item is null) return NotFound();
        if (item.Status != PlannedStatus.Pending) return BadRequest(new { error = "Só se apaga um item por aprovar." });
        db.PlannedItems.Remove(item);
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "Planning.Delete", $"item {id}");
        return NoContent();
    }

    [HttpGet("budgets")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<List<BudgetResponse>>> Budgets([FromQuery] int year, [FromQuery] int month, [FromQuery] Guid? companyId)
    {
        var query = db.Budgets.Where(b => b.Year == year && b.Month == month);
        if (companyId.HasValue) query = query.Where(b => b.CompanyId == companyId);
        var list = await query.OrderBy(b => b.Category).ToListAsync();
        return Ok(list.Select(b => new BudgetResponse(b.Id, b.CompanyId, b.Category, b.Year, b.Month, b.Amount, b.Currency)));
    }

    /// <summary>Cria ou atualiza o orçamento de uma categoria num mês (Admin).</summary>
    [HttpPut("budgets")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<BudgetResponse>> UpsertBudget(BudgetRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Category)) return BadRequest(new { error = "A categoria é obrigatória." });
        if (request.Month is < 1 or > 12) return BadRequest(new { error = "Mês inválido." });
        if (request.Amount < 0) return BadRequest(new { error = "O orçamento não pode ser negativo." });

        var category = request.Category.Trim();
        var budget = await db.Budgets.FirstOrDefaultAsync(b => b.CompanyId == request.CompanyId && b.Year == request.Year
            && b.Month == request.Month && b.Category == category);
        if (budget is null)
        {
            budget = new Budget { CompanyId = request.CompanyId, Category = category, Year = request.Year, Month = request.Month };
            db.Budgets.Add(budget);
        }
        budget.Amount = request.Amount;
        budget.Currency = string.IsNullOrWhiteSpace(request.Currency) ? "EUR" : request.Currency!.ToUpperInvariant();
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "Budget.Upsert", $"{category} {request.Year}-{request.Month:D2}: {request.Amount:0.00}");
        return Ok(new BudgetResponse(budget.Id, budget.CompanyId, budget.Category, budget.Year, budget.Month, budget.Amount, budget.Currency));
    }

    private Guid? CurrentUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return claim is null ? null : Guid.Parse(claim);
    }

    private static PlannedResponse ToResponse(PlannedItem p)
        => new(p.Id, p.BankAccountId, p.Description, p.Counterparty, p.Amount, p.Currency, p.DueDate,
            p.Status.ToString(), p.RequiresApproval, p.ApprovedAt);
}
