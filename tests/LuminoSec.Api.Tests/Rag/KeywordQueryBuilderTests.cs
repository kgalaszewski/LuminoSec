using LuminoSec.Api.Rag.Retrieval;

namespace LuminoSec.Api.Tests.Rag;

public class KeywordQueryBuilderTests
{
    [Fact]
    public void Build_JoinsLowercaseWordsWithOr()
    {
        Assert.Equal("passwords | hashed | with | md5", KeywordQueryBuilder.Build("Passwords hashed with MD5!"));
    }

    [Fact]
    public void Build_RemovesDuplicatesAndSingleCharacterTokens()
    {
        Assert.Equal("jwt | token | is", KeywordQueryBuilder.Build("JWT token a JWT is x token"));
    }

    [Theory]
    [InlineData("a' & b | !c:* (d)")]
    [InlineData("'); DROP TABLE document_chunks; --")]
    [InlineData("<script>alert(1)</script>")]
    public void Build_StripsTsQuerySyntaxSoInputCannotAlterTheQuery(string input)
    {
        var query = KeywordQueryBuilder.Build(input);

        // Only words and the separators we add ourselves.
        Assert.Matches(@"^([\p{L}\p{N}]+( \| [\p{L}\p{N}]+)*)?$", query);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!! ??? ...")]
    public void Build_ReturnsEmptyStringWhenThereAreNoWords(string input)
    {
        Assert.Equal(string.Empty, KeywordQueryBuilder.Build(input));
    }

    [Fact]
    public void Build_KeepsNonAsciiLettersAndCapsTermCount()
    {
        Assert.Equal("hasła | użytkowników", KeywordQueryBuilder.Build("Hasła użytkowników"));

        var manyWords = string.Join(' ', Enumerable.Range(0, 500).Select(i => $"word{i}"));
        Assert.Equal(KeywordQueryBuilder.MaxTerms, KeywordQueryBuilder.Build(manyWords).Split(" | ").Length);
    }
}
