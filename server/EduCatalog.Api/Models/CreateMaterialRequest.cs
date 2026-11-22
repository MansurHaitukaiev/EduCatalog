
using System.ComponentModel.DataAnnotations;

namespace EduCatalog.Api.Models;

public class CreateMaterialRequest
{
    [Required]
    [StringLength(200, MinimumLength = 3)]
    public string Title { get; set; } = "";

    [Required]
    [StringLength(2000)]
    public string Description { get; set; } = "";

    [StringLength(300)]
    public string? Keywords { get; set; }

    public Guid DisciplineId { get; set; }

    [Range(1, 2)]
    public int AccessCategoryId { get; set; } = 1;
}
