using LuminoSec.Api.Rag.Retrieval;

namespace LuminoSec.Api.Tests.Rag;

public class RetrievedChunkTests
{
    [Theory]
    [InlineData("V8 Authorization > V8.2 General Authorization Design > 8.2.2", "8.2.2")]
    [InlineData("V10 OAuth and OIDC > V10.1 Generic OAuth and OIDC Security > 10.1.2", "10.1.2")]
    [InlineData("Appendix A: Glossary > JSON Web Token (JWT)", null)]
    [InlineData("V10 OAuth and OIDC > Control Objective > part 1/3", null)]
    [InlineData("Appendix C: Cryptography Standards > Hash Functions > Hash Functions for Password Storage", null)]
    public void RequirementId_IsExtractedOnlyForRequirementChunks(string section, string? expected)
    {
        var chunk = new RetrievedChunk(section, "content", 0.5);

        Assert.Equal(expected, chunk.RequirementId);
    }
}
