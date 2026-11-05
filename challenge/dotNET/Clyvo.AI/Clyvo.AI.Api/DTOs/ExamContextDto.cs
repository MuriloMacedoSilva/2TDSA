namespace Clyvo.AI.Api.DTOs;

public sealed record ExamContextDto(
    long Id,
    string ExamName,
    string? ExamType,
    string Status,
    DateTimeOffset RequestDate,
    DateTimeOffset? ResultDate,
    string? Result,
    string? Observations);
