using LuminoSec.Api.Features.ArchitectureReview;

namespace LuminoSec.Api.Tests.Features.ArchitectureReview;

public class ArchitectureReviewEndpointsValidationTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_RejectsMissingDescription(string? description)
    {
        var errors = ArchitectureReviewEndpoints.Validate(new ArchitectureReviewRequest(description!));

        Assert.NotNull(errors);
        Assert.Contains("ArchitectureDescription", errors.Keys);
    }

    [Fact]
    public void Validate_RejectsDescriptionOverTheLimit()
    {
        var tooLong = new string('a', ArchitectureReviewEndpoints.MaxDescriptionLength + 1);

        var errors = ArchitectureReviewEndpoints.Validate(new ArchitectureReviewRequest(tooLong));

        Assert.NotNull(errors);
        Assert.Contains("must not exceed 10000 characters", errors["ArchitectureDescription"][0]);
    }

    [Fact]
    public void Validate_AcceptsDescriptionAtTheLimit()
    {
        var atLimit = new string('a', ArchitectureReviewEndpoints.MaxDescriptionLength);

        Assert.Null(ArchitectureReviewEndpoints.Validate(new ArchitectureReviewRequest(atLimit)));
    }
}
