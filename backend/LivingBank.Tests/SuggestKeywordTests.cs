using LivingBank.Api.Services;
using Xunit;

namespace LivingBank.Tests;

public class SuggestKeywordTests
{
    [Fact]
    public void Uses_first_word_with_four_letters_from_counterparty()
        => Assert.Equal("fornecedor", CategoryClassifier.SuggestKeyword("Fornecedor Lda", null));

    [Fact]
    public void Falls_back_to_description_without_counterparty()
        => Assert.Equal("renda", CategoryClassifier.SuggestKeyword(null, "Renda de maio"));

    [Fact]
    public void Returns_null_when_no_word_is_long_enough()
        => Assert.Null(CategoryClassifier.SuggestKeyword("ab cd", null));
}
