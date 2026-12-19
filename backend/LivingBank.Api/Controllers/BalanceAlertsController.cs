using LivingBank.Api.Data;
using LivingBank.Api.Domain.Entities;
using LivingBank.Api.Dtos;
using LivingBank.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LivingBank.Api.Controllers;

/// <summary>Alerta de saldo mínimo por conta (só Admin).</summary>
[ApiController]
[Route("api/bank-accounts/{id:guid}/alert")]
[Authorize(Roles = "Admin")]
public class BalanceAlertsController(AppDbContext db, IAuditService auditService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<BalanceAlertResponse>> Get(Guid id)
    {
        var rule = await db.BalanceAlertRules.FirstOrDefaultAsync(r => r.BankAccountId == id);
        if (rule is null) return Ok(new BalanceAlertResponse(id, 0, false, false, null));
        return Ok(new BalanceAlertResponse(rule.BankAccountId, rule.MinAmount, rule.IsActive, rule.IsTriggered, rule.LastTriggeredAt));
    }

    [HttpPut]
    public async Task<ActionResult<BalanceAlertResponse>> Set(Guid id, BalanceAlertRequest request)
    {
        if (request.MinAmount < 0) return BadRequest(new { error = "O limite não pode ser negativo." });
        if (!await db.BankAccounts.AnyAsync(a => a.Id == id)) return NotFound();

        var rule = await db.BalanceAlertRules.FindAsync(id);
        if (rule is null)
        {
            rule = new BalanceAlertRule { BankAccountId = id };
            db.BalanceAlertRules.Add(rule);
        }
        rule.MinAmount = request.MinAmount;
        rule.IsActive = request.IsActive;
        // Mudar o limite reinicia o estado: a próxima sincronização avalia de novo.
        rule.IsTriggered = false;
        await db.SaveChangesAsync();

        var userId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        await auditService.LogAsync(userId is not null ? Guid.Parse(userId) : null, "Alert.Configure",
            $"conta {id}: mínimo {request.MinAmount:N2}, ativo={request.IsActive}");

        return Ok(new BalanceAlertResponse(rule.BankAccountId, rule.MinAmount, rule.IsActive, rule.IsTriggered, rule.LastTriggeredAt));
    }
}
