
using System.Security.Claims;
using EduCatalog.Api.Data;
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EduCatalog.Api.Controllers;

[ApiController]
[Route("api/materials")]
[Authorize]
public class MaterialsController : ControllerBase
{
    private readonly EduCatalogDbContext _db;

    public MaterialsController(EduCatalogDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetMaterials(
        [FromQuery] string? q,
        [FromQuery] Guid? disciplineId,
        [FromQuery] int page = 1,
        [FromQuery] bool manage = false,
        [FromQuery] string? type = null,
        [FromQuery] string? accessCategory = null)
    {
        if (page < 1 || page > 10000)
            return BadRequest(new
            {
                message = "Некоректний номер сторінки."
            });

        if (q?.Length > 100)
            return BadRequest(new
            {
                message = "Пошуковий запит надто довгий."
            });


        // Дозволяємо лише передбачені типи файлів і категорії доступу.
        // Некоректний фільтр не повинен мовчки ігноруватися.
        string? selectedType = string.IsNullOrWhiteSpace(type)
            ? null
            : type.Trim().ToLowerInvariant();

        if (selectedType is not null &&
            selectedType is not ("pdf" or "docx" or "txt"))
        {
            return BadRequest(new
            {
                message = "Некоректний тип документа. Дозволено PDF, DOCX або TXT."
            });
        }

        string? selectedCategory = string.IsNullOrWhiteSpace(accessCategory)
            ? null
            : accessCategory.Trim().ToUpperInvariant();

        if (selectedCategory is not null &&
            selectedCategory is not ("AUTHENTICATED" or "STAFF"))
        {
            return BadRequest(new
            {
                message = "Некоректна категорія доступу."
            });
        }

        bool isAdmin = User.IsInRole("ADMIN");
        bool isTeacher = User.IsInRole("TEACHER");
        bool isStaff = isAdmin || isTeacher;

        if (manage && !isStaff)
            return Forbid();

        var query = _db.Materials.AsNoTracking().AsQueryable();

        if (manage)
        {
            // Викладач керує тільки своїми матеріалами.
            // Адміністратор бачить усі.
            if (!isAdmin)
            {
                var userIdValue = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (!Guid.TryParse(userIdValue, out var userId))
                    return Unauthorized();

                query = query.Where(m => m.AuthorId == userId);
            }
        }
        else
        {
            // Звичайний каталог: лише опубліковані матеріали.
            query = query.Where(m => m.Status == "PUBLISHED");

            if (!isStaff)
            {
                query = query.Where(m =>
                    m.AccessCategory.Code == "AUTHENTICATED");
            }
        }




        // Фільтрація за дисципліною.
        if (disciplineId.HasValue)
        {
            query = query.Where(m =>
                m.DisciplineId == disciplineId.Value);
        }

        // Фільтри застосовуємо до дозволеної вибірки до підрахунку
        // загальної кількості й розбиття результатів на сторінки.
        if (selectedCategory is not null)
        {
            query = query.Where(m =>
                m.AccessCategory.Code == selectedCategory);
        }

        if (selectedType is not null)
        {
            // Формат визначає остання (за номером) версія файла.
            // Матеріали без версій не відповідають жодному типу.
            string suffixPattern = "%." + selectedType;
            query = query.Where(m => m.Versions.Any(v =>
                v.VersionNumber == m.Versions.Max(latest => latest.VersionNumber) &&
                EF.Functions.Like(v.FileName, suffixPattern)));
        }


        // Пошук без урахування регістру українських
        // та латинських літер.
        if (!string.IsNullOrWhiteSpace(q))
        {
            string search = q.Trim();

            // Спочатку отримуємо лише дозволені матеріали,
            // до яких уже застосовано фільтри.
            var searchRows = await query
                .Select(m => new
                {
                    m.Id,
                    m.Title,
                    m.Description,
                    m.Keywords
                })
                .ToListAsync();

            // Порівнюємо рядки засобами .NET,
            // щоб правильно обробляти кирилицю.
            var matchingIds = searchRows
                .Where(m =>
                    m.Title.Contains(
                        search,
                        StringComparison.OrdinalIgnoreCase) ||
                    m.Description.Contains(
                        search,
                        StringComparison.OrdinalIgnoreCase) ||
                    (m.Keywords != null &&
                     m.Keywords.Contains(
                         search,
                         StringComparison.OrdinalIgnoreCase)))
                .Select(m => m.Id)
                .ToList();

            // Зберігаємо звичайну серверну пагінацію,
            // сортування та підрахунок результатів.
            query = query.Where(m => matchingIds.Contains(m.Id));
        }


        int total = await query.CountAsync();

        int pageSize = 20;

        var materials = await query
            .OrderByDescending(m => m.CreatedAt)
            .ThenBy(m => m.Title)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new
            {
                m.Id,
                m.AuthorId,
                m.Title,
                m.Description,
                m.Keywords,
                m.CreatedAt,
                m.Status,
                m.DisciplineId,
                DisciplineName = m.Discipline.Name,
                AuthorName = m.Author.DisplayName,
                AccessCategory = m.AccessCategory.Code,
                VersionCount = m.Versions.Count
            })
            .ToListAsync();

        return Ok(new
        {
            items = materials,
            total,
            page,
            pageSize
        });
    }


    [HttpPost]
    [Authorize(Roles = "TEACHER,ADMIN")]
    public async Task<IActionResult> CreateMaterial(
        [FromBody] CreateMaterialRequest request,
        [FromServices] UserManager<User> userManager)
    {
        var user = await userManager.GetUserAsync(User);

        if (user == null)
            return Unauthorized();

        string title = request.Title?.Trim() ?? "";
        string description = request.Description?.Trim() ?? "";

        if (title.Length < 3 ||
            string.IsNullOrWhiteSpace(description))
        {
            return BadRequest(new
            {
                message = "Заповніть назву та опис матеріалу."
            });
        }

        bool disciplineExists = await _db.Disciplines
            .AnyAsync(d =>
                d.Id == request.DisciplineId && d.Active);

        if (!disciplineExists)
        {
            return BadRequest(new
            {
                message = "Обрана дисципліна не існує або неактивна."
            });
        }

        bool categoryExists = await _db.AccessCategories
            .AnyAsync(c => c.Id == request.AccessCategoryId);

        if (!categoryExists)
        {
            return BadRequest(new
            {
                message = "Некоректна категорія доступу."
            });
        }

        var material = new Material
        {
            Title = title,
            Description = description,
            Keywords = string.IsNullOrWhiteSpace(request.Keywords)
                ? null
                : request.Keywords.Trim(),

            DisciplineId = request.DisciplineId,
            AccessCategoryId = request.AccessCategoryId,
            AuthorId = user.Id,
            Status = "DRAFT"
        };

        _db.Materials.Add(material);
        await _db.SaveChangesAsync();

        return StatusCode(201, new
        {
            material.Id,
            material.Title,
            material.Status,
            material.AuthorId,
            message = "Матеріал успішно створено."
        });
    }

[HttpPatch("{id:guid}/status")]
[Authorize(Roles = "TEACHER,ADMIN")]
public async Task<IActionResult> UpdateStatus(
    Guid id,
    [FromBody] UpdateMaterialStatusRequest request,
    [FromServices] UserManager<User> userManager)
{
    var user = await userManager.GetUserAsync(User);

    if (user == null)
        return Unauthorized();

    var material = await _db.Materials
        .FirstOrDefaultAsync(m => m.Id == id);

    if (material == null)
        return NotFound();

    // Викладач не може змінювати чужий матеріал.
    if (!User.IsInRole("ADMIN") &&
        material.AuthorId != user.Id)
    {
        return Forbid();
    }

    // Забороняємо публікацію матеріалу без файлу.
    if (request.Status == "PUBLISHED")
    {
        bool hasFile = await _db.MaterialVersions
            .AnyAsync(v => v.MaterialId == id);

        if (!hasFile)
        {
            return BadRequest(new
            {
                message = "Спочатку додайте хоча б одну версію файлу."
            });
        }
    }

    material.Status = request.Status;
    material.UpdatedAt = DateTime.UtcNow;

    await _db.SaveChangesAsync();

    return Ok(new
    {
        material.Id,
        material.Status,
        message = "Стан матеріалу успішно змінено."
    });
}


[HttpPatch("{id:guid}")]
[Authorize(Roles = "TEACHER,ADMIN")]
public async Task<IActionResult> UpdateMaterial(
    Guid id,
    [FromBody] UpdateMaterialRequest request,
    [FromServices] UserManager<User> userManager)
{
    var user = await userManager.GetUserAsync(User);

    if (user == null)
        return Unauthorized();

    var material = await _db.Materials
        .FirstOrDefaultAsync(m => m.Id == id);

    if (material == null)
        return NotFound();

    // Викладач редагує лише власні матеріали.
    if (!User.IsInRole("ADMIN") &&
        material.AuthorId != user.Id)
    {
        return Forbid();
    }

    string title = request.Title?.Trim() ?? "";
    string description = request.Description?.Trim() ?? "";

    if (title.Length < 3 || title.Length > 200 ||
        description.Length == 0 ||
        description.Length > 2000)
    {
        return BadRequest(new
        {
            message = "Перевірте назву та опис матеріалу."
        });
    }

    bool disciplineExists = await _db.Disciplines
        .AnyAsync(d =>
            d.Id == request.DisciplineId && d.Active);

    if (!disciplineExists)
    {
        return BadRequest(new
        {
            message = "Дисципліна не існує або неактивна."
        });
    }

    bool categoryExists = await _db.AccessCategories
        .AnyAsync(c => c.Id == request.AccessCategoryId);

    if (!categoryExists)
    {
        return BadRequest(new
        {
            message = "Некоректна категорія доступу."
        });
    }

    material.Title = title;
    material.Description = description;
    material.Keywords =
        string.IsNullOrWhiteSpace(request.Keywords)
            ? null
            : request.Keywords.Trim();

    material.DisciplineId = request.DisciplineId;
    material.AccessCategoryId = request.AccessCategoryId;
    material.UpdatedAt = DateTime.UtcNow;

    await _db.SaveChangesAsync();

    return Ok(new
    {
        material.Id,
        material.Title,
        material.Description,
        material.Keywords,
        material.DisciplineId,
        material.AccessCategoryId,
        material.Status,
        material.UpdatedAt,
        message = "Матеріал успішно оновлено."
    });
}


}
