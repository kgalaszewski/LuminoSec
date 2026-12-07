namespace LuminoSec.Api.Features.ArchitectureReview;

internal static class ArchitectureReviewEndpoints
{
    // Every accepted request costs two Bedrock calls (Titan + Claude), so input is
    // bounded before anything is invoked (cost-DoS protection). 10k characters is
    // also well below Titan's 8k-token input limit.
    internal const int MaxDescriptionLength = 10_000;

    internal static void MapArchitectureReviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/architecture-review/analyze", async (
                ArchitectureReviewRequest request,
                IArchitectureReviewService service,
                CancellationToken cancellationToken) =>
            {
                if (Validate(request) is { } errors)
                {
                    return Results.ValidationProblem(errors);
                }

                var result = await service.AnalyzeAsync(request, cancellationToken);
                return Results.Ok(result);
            })
            .WithName("AnalyzeArchitecture");
    }

    internal static Dictionary<string, string[]>? Validate(ArchitectureReviewRequest request)
    {
        // The JSON body may omit the field, so null is possible despite the type.
        var description = request.ArchitectureDescription;
        if (string.IsNullOrWhiteSpace(description))
        {
            return new() { [nameof(request.ArchitectureDescription)] = ["Architecture description is required."] };
        }

        if (description.Length > MaxDescriptionLength)
        {
            return new()
            {
                [nameof(request.ArchitectureDescription)] =
                    [$"Architecture description must not exceed {MaxDescriptionLength} characters (was {description.Length})."]
            };
        }

        return null;
    }
}
