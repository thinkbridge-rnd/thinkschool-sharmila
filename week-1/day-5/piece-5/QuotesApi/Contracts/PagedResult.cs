namespace QuotesApi.Contracts;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int Size,
    int TotalCount);
