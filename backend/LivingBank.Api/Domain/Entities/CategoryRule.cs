namespace LivingBank.Api.Domain.Entities;

/// <summary>Regra de categorização: se a descrição ou contraparte contém a palavra-chave, o movimento fica na categoria.</summary>
public class CategoryRule
{
    public int Id { get; set; }
    public string Keyword { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int Priority { get; set; } = 100; // menor = avalia primeiro
    public bool IsActive { get; set; } = true;
}
