namespace Clyvo.AI.Api.DTOs;

public sealed record VaccinationContextDto(
    long Id,
    string VaccineName,
    DateOnly ApplicationDate,
    DateOnly? NextDoseDate,
    string? Manufacturer);
