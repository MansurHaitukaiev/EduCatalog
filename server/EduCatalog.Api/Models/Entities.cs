
using Microsoft.AspNetCore.Identity;

namespace EduCatalog.Api.Models;


public class User : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = "";

    public ICollection<Material> Materials { get; set; }
        = new List<Material>();
}


public class Discipline
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;

    public ICollection<Material> Materials { get; set; } = new List<Material>();
}

public class AccessCategory
{
    public int Id { get; set; }
    public string Code { get; set; } = "";

    public ICollection<Material> Materials { get; set; } = new List<Material>();
}

public class Material
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string? Keywords { get; set; }
    public string Status { get; set; } = "DRAFT";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Guid AuthorId { get; set; }
    public User Author { get; set; } = null!;

    public Guid DisciplineId { get; set; }
    public Discipline Discipline { get; set; } = null!;

    public int AccessCategoryId { get; set; }
    public AccessCategory AccessCategory { get; set; } = null!;

    public ICollection<MaterialVersion> Versions { get; set; } = new List<MaterialVersion>();
}

public class MaterialVersion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MaterialId { get; set; }
    public Material Material { get; set; } = null!;

    public int VersionNumber { get; set; }
    public string FileName { get; set; } = "";
    public string MimeType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string StorageKey { get; set; } = "";
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}
