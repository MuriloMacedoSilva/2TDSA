using System.ComponentModel.DataAnnotations;

namespace Clyvo.AI.Api.DTOs;

public sealed record AiRequest : IValidatableObject
{
    [Required]
    [StringLength(2000)]
    public string Question { get; init; } = string.Empty;

    [Required]
    [StringLength(50)]
    public string ActorType { get; init; } = string.Empty;

    [Required]
    public AnimalContextDto Animal { get; init; } = null!;

    [Required]
    public IReadOnlyList<MedicalRecordContextDto> MedicalRecords { get; init; } = [];

    [Required]
    public IReadOnlyList<PrescriptionContextDto> Prescriptions { get; init; } = [];

    [Required]
    public IReadOnlyList<ExamContextDto> Exams { get; init; } = [];

    [Required]
    public IReadOnlyList<VaccinationContextDto> Vaccinations { get; init; } = [];

    [Required]
    public IReadOnlyList<AppointmentContextDto> Appointments { get; init; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Question))
        {
            yield return new ValidationResult(
                "Question must not be empty or whitespace.",
                [nameof(Question)]);
        }
    }
}
