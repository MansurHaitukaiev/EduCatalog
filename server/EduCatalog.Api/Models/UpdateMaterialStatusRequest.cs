
using System.ComponentModel.DataAnnotations;

namespace EduCatalog.Api.Models;

public class UpdateMaterialStatusRequest
{
    [Required]
    [RegularExpression("^(DRAFT|PUBLISHED|ARCHIVED)$")]
    public string Status { get; set; } = "";
}
