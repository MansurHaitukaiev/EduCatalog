
using System.ComponentModel.DataAnnotations;

namespace EduCatalog.Api.Models;

public class CreateDisciplineRequest
{
    [Required]
    [StringLength(30, MinimumLength = 2)]
    [RegularExpression(@"^[A-Za-z0-9_-]+$")]
    public string Code { get; set; } = "";

    [Required]
    [StringLength(200, MinimumLength = 2)]
    public string Name { get; set; } = "";
}

public class SetDisciplineActiveRequest
{
    [Required]
    public bool? Active { get; set; }
}
