using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace WasteRegulatorTestStub.CompletionEvents;

public static class CompletionEventEndpoints
{
    public static void MapCompletionEventEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/completion-events").WithTags("Completion events");

        group.MapGet(string.Empty, Get);
        group.MapDelete(string.Empty, Delete);
    }

    private static async Task<Results<Ok<List<JsonElement>>, ValidationProblem>> Get(
        [FromQuery] string? caseId,
        [FromQuery] string? sourceSystemId,
        [FromServices] ICompletionEventStore store,
        CancellationToken cancellationToken
    )
    {
        if (caseId is null && sourceSystemId is null)
        {
            return MissingQuery();
        }

        var completionEvents = await store.Find(new CompletionEventQuery(caseId, sourceSystemId), cancellationToken);

        return TypedResults.Ok(
            completionEvents
                .Select(completionEvent => JsonSerializer.Deserialize<JsonElement>(completionEvent.Body))
                .ToList()
        );
    }

    private static async Task<Results<NoContent, ValidationProblem>> Delete(
        [FromQuery] string? caseId,
        [FromQuery] string? sourceSystemId,
        [FromServices] ICompletionEventStore store,
        CancellationToken cancellationToken
    )
    {
        if (caseId is null && sourceSystemId is null)
        {
            return MissingQuery();
        }

        await store.Delete(new CompletionEventQuery(caseId, sourceSystemId), cancellationToken);

        return TypedResults.NoContent();
    }

    private static ValidationProblem MissingQuery() =>
        TypedResults.ValidationProblem(
            new Dictionary<string, string[]> { ["query"] = ["Provide caseId, sourceSystemId or both."] }
        );
}