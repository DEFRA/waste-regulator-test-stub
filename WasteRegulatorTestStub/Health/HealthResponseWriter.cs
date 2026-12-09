using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace WasteRegulatorTestStub.Health;

/// <summary>
/// Writes each check's status and description, and the error when one fails, so a failing
/// /health/ready says which dependency is down and why.
/// </summary>
public static class HealthResponseWriter
{
    public static Task Write(HttpContext context, HealthReport report) =>
        context.Response.WriteAsJsonAsync(
            new
            {
                status = report.Status.ToString(),
                checks = report.Entries.ToDictionary(
                    entry => entry.Key,
                    entry => new
                    {
                        status = entry.Value.Status.ToString(),
                        description = entry.Value.Description,
                        error = entry.Value.Exception?.Message,
                    }
                ),
            },
            JsonSerializerOptions.Web
        );
}
