namespace Clyvo.AI.Api.DTOs;

public sealed record MedicalRecordContextDto(
    long Id,
    DateTimeOffset Date,
    string? Diagnosis,
    string? Description,
    decimal? Weight,
    decimal? Temperature,
    string? Observations,
    string? VeterinarianName);
