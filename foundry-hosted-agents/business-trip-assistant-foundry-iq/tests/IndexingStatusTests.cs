using System.Text.Json;
using Xunit;

public sealed class IndexingStatusTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-01-01T00:00:00Z");

    [Theory]
    [InlineData("{\"lastResult\":null}")]
    [InlineData("{\"lastResult\":{\"startTime\":\"2025-12-31T23:59:00Z\",\"status\":\"success\"}}")]
    public void IgnoresMissingOrPreviousRun(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.Equal(IndexingOutcome.Pending, IndexingStatus.Evaluate(document.RootElement, Start, true));
    }

    [Theory]
    [InlineData(2, 0, true, "Success")]
    [InlineData(0, 0, true, "Failed")]
    [InlineData(0, 0, false, "Success")]
    [InlineData(2, 1, false, "Failed")]
    public void ChecksProcessedDocumentsAndFailures(int processed, int failed, bool requireDocuments, string expected)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            lastResult = new { startTime = "2026-01-01T00:00:00Z", status = "success", itemsProcessed = processed, itemsFailed = failed }
        }));
        Assert.Equal(expected, IndexingStatus.Evaluate(document.RootElement, Start, requireDocuments).ToString());
    }

    [Fact]
    public void ReportsIndexerFailure()
    {
        using var document = JsonDocument.Parse("""{"lastResult":{"startTime":"2026-01-01T00:00:00Z","status":"transientFailure"}}""");
        Assert.Equal(IndexingOutcome.Failed, IndexingStatus.Evaluate(document.RootElement, Start, true));
    }
}
