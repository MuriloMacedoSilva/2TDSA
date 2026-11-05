namespace Clyvo.AI.Api.DTOs;

public sealed record AppointmentContextDto(
    long Id,
    DateTimeOffset ScheduledAt,
    string Reason,
    string Status,
    string? VeterinarianName);
