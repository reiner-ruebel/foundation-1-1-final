namespace Foundation.Dotnet.Application.Audit;

public sealed record HeaderRedactionResult(string? Json, bool Changed);

public sealed record BodyRedactionResult(string? Body, bool Changed);
