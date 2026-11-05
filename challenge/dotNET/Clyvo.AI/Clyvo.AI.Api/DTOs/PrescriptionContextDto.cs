namespace Clyvo.AI.Api.DTOs;

public sealed record PrescriptionContextDto(
    long Id,
    DateTimeOffset CreatedAt,
    string? VeterinarianName,
    IReadOnlyList<PrescriptionItemContextDto> Items);
