
using EduCatalog.Api.Data;
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace EduCatalog.Api.Controllers;

[ApiController]
[Route("api/disciplines")]
[Authorize]
public class DisciplinesController : ControllerBase
{
    private readonly EduCatalogDbContext _db;

    public DisciplinesController(EduCatalogDbContext db)
    {
        _db = db;
    }

    // Перегляд дисциплін.
    [HttpGet]
    public async Task<IActionResult> GetDisciplines(
        [FromQuery] bool includeInactive = false)
    {
        if (includeInactive && !User.IsInRole("ADMIN"))
            return Forbid();

        var query = _db.Disciplines.AsNoTracking();

        if (!includeInactive)
            query = query.Where(d => d.Active);

        var disciplines = await query
            .OrderBy(d => d.Name)
            .Select(d => new
            {
                d.Id,
                d.Code,
                d.Name,
                d.Active
            })
            .ToListAsync();

        return Ok(disciplines);
    }

    // Створення дисципліни: лише адміністратор.
    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> CreateDiscipline(
        [FromBody] CreateDisciplineRequest request)
    {
        string code = request.Code.Trim().ToUpperInvariant();
        string name = request.Name.Trim();

        if (name.Length < 2)
        {
            return BadRequest(new
            {
                message = "Назва дисципліни надто коротка."
            });
        }

        if (await _db.Disciplines.AnyAsync(d => d.Code == code))
        {
            return Conflict(new
            {
                message = "Дисципліна з таким кодом уже існує."
            });
        }

        var discipline = new Discipline
        {
            Code = code,
            Name = name,
            Active = true
        };

        _db.Disciplines.Add(discipline);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is SqliteException
                   { SqliteErrorCode: 19 })
        {
            return Conflict(new
            {
                message = "Дисципліна з таким кодом уже існує."
            });
        }

        return StatusCode(201, new
        {
            discipline.Id,
            discipline.Code,
            discipline.Name,
            discipline.Active,
            message = "Дисципліну успішно створено."
        });
    }

    // Активація та деактивація дисципліни.
    [HttpPatch("{id:guid}/active")]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> SetActive(
        Guid id,
        [FromBody] SetDisciplineActiveRequest request)
    {
        if (!request.Active.HasValue)
        {
            return BadRequest(new
            {
                message = "Не вказано стан дисципліни."
            });
        }

        var discipline = await _db.Disciplines
            .FirstOrDefaultAsync(d => d.Id == id);

        if (discipline == null)
            return NotFound();

        discipline.Active = request.Active.Value;

        await _db.SaveChangesAsync();

        return Ok(new
        {
            discipline.Id,
            discipline.Code,
            discipline.Name,
            discipline.Active
        });
    }
}
