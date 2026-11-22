
using System.ComponentModel.DataAnnotations;

namespace EduCatalog.Api.Models;

public class UpdateUserRoleRequest
{
    [Required]
    [RegularExpression("^(STUDENT|TEACHER|ADMIN)$")]
    public string Role { get; set; } = "";
}
