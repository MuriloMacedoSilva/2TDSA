using Clyvo.AI.Api.DTOs;

namespace Clyvo.AI.Api.Tests;

internal static class TestRequestFactory
{
    internal static AiRequest CreateEmpty(string question = "Resuma o histórico recente da Luna.") => new()
    {
        Question = question,
        ActorType = "TUTOR",
        Animal = new AnimalContextDto
        {
            Id = 1,
            Name = "Luna",
            Species = "Cachorro",
            Breed = "Beagle",
            Age = 3,
            Weight = 8.4m
        }
    };

    internal static AiRequest CreateComplete() => CreateEmpty() with
    {
        MedicalRecords =
        [
            new MedicalRecordContextDto(
                10,
                new DateTimeOffset(2026, 8, 10, 14, 30, 0, TimeSpan.Zero),
                "Dermatite registrada",
                "Consulta por coceira",
                8.4m,
                38.5m,
                "Retorno em sete dias",
                "Dra. Ana")
        ],
        Prescriptions =
        [
            new PrescriptionContextDto(
                20,
                new DateTimeOffset(2026, 8, 10, 15, 0, 0, TimeSpan.Zero),
                "Dra. Ana",
                [new PrescriptionItemContextDto("Medicamento A", "Dose registrada", "Diária", "7 dias", "Oral", null)])
        ],
        Exams =
        [
            new ExamContextDto(
                30,
                "Hemograma",
                "Laboratorial",
                "COMPLETED",
                new DateTimeOffset(2026, 8, 10, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 8, 11, 0, 0, 0, TimeSpan.Zero),
                "Sem alterações registradas",
                null)
        ],
        Vaccinations =
        [
            new VaccinationContextDto(40, "V10", new DateOnly(2026, 1, 10), new DateOnly(2027, 1, 10), "Fabricante A")
        ],
        Appointments =
        [
            new AppointmentContextDto(
                50,
                new DateTimeOffset(2026, 8, 10, 14, 0, 0, TimeSpan.Zero),
                "Coceira",
                "COMPLETED",
                "Dra. Ana")
        ]
    };
}
