namespace LivingBank.Api.Dtos;

public record CategoryRuleRequest(string Keyword, string Category, int Priority, bool IsActive);

public record CategoryRuleResponse(int Id, string Keyword, string Category, int Priority, bool IsActive);

public record RecalculateResponse(int Updated, int SkippedManual);

public record BalanceAlertRequest(decimal MinAmount, bool IsActive);

public record BalanceAlertResponse(Guid BankAccountId, decimal MinAmount, bool IsActive, bool IsTriggered, DateTimeOffset? LastTriggeredAt);

public record SetCategoryRequest(string Category);
