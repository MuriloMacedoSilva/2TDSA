using System.ComponentModel.DataAnnotations;

namespace Clyvo.AI.Api.DTOs;

public sealed record AnimalContextDto
{
    public long Id { get; init; }

    [Required]
    [StringLength(200)]
    public string Name { get; init; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string Species { get; init; } = string.Empty;

    public string? Breed { get; init; }
    public int? Age { get; init; }
    public decimal? Weight { get; init; }
}
