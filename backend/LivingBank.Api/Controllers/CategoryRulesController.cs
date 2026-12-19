using LivingBank.Api.Data;
using LivingBank.Api.Domain.Entities;
using LivingBank.Api.Dtos;
using LivingBank.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LivingBank.Api.Controllers;

/// <summary>Regras de categorização automática (só Admin). Leitura das categorias disponível a quem vê movimentos.</summary>
[ApiController]
[Route("api/category-rules")]
public class CategoryRulesController(AppDbContext db, IAuditService auditService) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<List<CategoryRuleResponse>>> GetAll()
    {
        var rules = await db.CategoryRules.OrderBy(r => r.Priority).ThenBy(r => r.Id).ToListAsync();
        return Ok(rules.Select(ToResponse));
    }

    [HttpGet("categories")]
    [Authorize(Policy = Permissions.ViewTransactions)]
    public async Task<ActionResult<List<string>>> GetCategories()
    {
        var fromRules = await db.CategoryRules.Select(r => r.Category).Distinct().ToListAsync();
        var list = fromRules.Append(CategoryClassifier.Default).Distinct().OrderBy(c => c).ToList();
        return Ok(list);
    }

    public record RuleSuggestion(string Keyword, string Category, int MatchingTransactions);

    /// <summary>Após recategorizar um movimento à mão: sugere uma regra para contrapartes parecidas (Admin).</summary>
    [HttpGet("suggest")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<RuleSuggestion>> Suggest([FromQuery] long transactionId)
    {
        var tx = await db.Transactions.FirstOrDefaultAsync(t => t.Id == transactionId);
        if (tx is null) return NotFound();
        if (string.IsNullOrWhiteSpace(tx.Category)) return NoContent();

        var keyword = CategoryClassifier.SuggestKeyword(tx.CounterpartyName, tx.Description);
        if (keyword is null) return NoContent();

        var alreadyCovered = await db.CategoryRules.AnyAsync(r => r.IsActive && r.Keyword == keyword);
        if (alreadyCovered) return NoContent();

        var normalizedKeyword = CategoryClassifier.Normalize(keyword);
        var candidates = await db.Transactions
            .Where(t => !t.CategoryManual && t.Id != tx.Id)
            .Select(t => new { t.Description, t.CounterpartyName })
            .ToListAsync();
        var matching = candidates.Count(c => CategoryClassifier.Normalize($"{c.Description} {c.CounterpartyName}").Contains(normalizedKeyword));

        return Ok(new RuleSuggestion(keyword, tx.Category!, matching));
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CategoryRuleResponse>> Create(CategoryRuleRequest request)
    {
        var error = Validate(request);
        if (error is not null) return BadRequest(new { error });

        var rule = new CategoryRule
        {
            Keyword = request.Keyword.Trim(),
            Category = request.Category.Trim(),
            Priority = request.Priority,
            IsActive = request.IsActive
        };
        db.CategoryRules.Add(rule);
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "CategoryRule.Create", $"'{rule.Keyword}' → {rule.Category}");
        return Ok(ToResponse(rule));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CategoryRuleResponse>> Update(int id, CategoryRuleRequest request)
    {
        var error = Validate(request);
        if (error is not null) return BadRequest(new { error });

        var rule = await db.CategoryRules.FindAsync(id);
        if (rule is null) return NotFound();

        rule.Keyword = request.Keyword.Trim();
        rule.Category = request.Category.Trim();
        rule.Priority = request.Priority;
        rule.IsActive = request.IsActive;
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "CategoryRule.Update", $"regra {id}");
        return Ok(ToResponse(rule));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var rule = await db.CategoryRules.FindAsync(id);
        if (rule is null) return NotFound();
        db.CategoryRules.Remove(rule);
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "CategoryRule.Delete", $"regra {id}");
        return NoContent();
    }

    /// <summary>Reaplica as regras a todos os movimentos sem categoria manual.</summary>
    [HttpPost("recalculate")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<RecalculateResponse>> Recalculate()
    {
        var rules = await db.CategoryRules.Where(r => r.IsActive).ToListAsync();
        var skipped = await db.Transactions.CountAsync(t => t.CategoryManual);

        var txs = await db.Transactions.Where(t => !t.CategoryManual).ToListAsync();
        var updated = 0;
        foreach (var tx in txs)
        {
            var category = CategoryClassifier.Classify(tx.Description, tx.CounterpartyName, rules);
            if (tx.Category == category) continue;
            tx.Category = category;
            updated++;
        }
        await db.SaveChangesAsync();
        await auditService.LogAsync(CurrentUserId(), "Transaction.RecalculateCategories", $"{updated} atualizados, {skipped} manuais preservados");
        return Ok(new RecalculateResponse(updated, skipped));
    }

    private static string? Validate(CategoryRuleRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Keyword)) return "A palavra-chave é obrigatória.";
        if (string.IsNullOrWhiteSpace(r.Category)) return "A categoria é obrigatória.";
        return null;
    }

    private static CategoryRuleResponse ToResponse(CategoryRule r)
        => new(r.Id, r.Keyword, r.Category, r.Priority, r.IsActive);

    private Guid? CurrentUserId()
    {
        var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return claim is not null ? Guid.Parse(claim) : null;
    }
}
