namespace Clyvo.AI.Api.DTOs;

public sealed record PrescriptionItemContextDto(
    string Medication,
    string Dosage,
    string Frequency,
    string Duration,
    string? Route,
    string? Instructions);
