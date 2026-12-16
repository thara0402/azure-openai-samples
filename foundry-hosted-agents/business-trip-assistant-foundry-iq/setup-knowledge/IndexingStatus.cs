using System.Text.Json;

internal enum IndexingOutcome { Pending, Success, Failed }

internal static class IndexingStatus
{
    public static IndexingOutcome Evaluate(JsonElement status, DateTimeOffset startedAt, bool requireDocuments)
    {
        if (!status.TryGetProperty("lastResult", out var last) || last.ValueKind != JsonValueKind.Object
            || !last.TryGetProperty("startTime", out var time)
            || !time.TryGetDateTimeOffset(out var runStart) || runStart < startedAt.AddSeconds(-10))
            return IndexingOutcome.Pending;

        var state = last.GetProperty("status").GetString();
        if (state is "transientFailure" or "persistentFailure" or "reset")
            return IndexingOutcome.Failed;
        if (state != "success")
            return IndexingOutcome.Pending;
        return last.GetProperty("itemsFailed").GetInt32() != 0
            || (requireDocuments && last.GetProperty("itemsProcessed").GetInt32() == 0)
            ? IndexingOutcome.Failed : IndexingOutcome.Success;
    }
}
