
using EduCatalog.Api.Data;
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EduCatalog.Api.Controllers;

[ApiController]
[Route("api/admin/users")]
[Authorize(Roles = "ADMIN")]
public class AdminUsersController : ControllerBase
{
    private readonly EduCatalogDbContext _db;
    private readonly UserManager<User> _users;

    public AdminUsersController(
        EduCatalogDbContext db,
        UserManager<User> users)
    {
        _db = db;
        _users = users;
    }

    // Перелік користувачів та їхніх ролей.
    [HttpGet]
    public async Task<IActionResult> GetUsers()
    {
        var users = await _db.Users
            .AsNoTracking()
            .OrderBy(u => u.Email)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.DisplayName
            })
            .ToListAsync();

        var assignments = await _db.UserRoles
            .Join(
                _db.Roles,
                membership => membership.RoleId,
                role => role.Id,
                (membership, role) => new
                {
                    membership.UserId,
                    Role = role.Name
                })
            .ToListAsync();

        var rolesByUser = assignments.ToLookup(
            a => a.UserId,
            a => a.Role ?? "");

        var result = users.Select(u => new
        {
            u.Id,
            u.Email,
            u.DisplayName,
            Roles = rolesByUser[u.Id]
                .OrderBy(r => r)
                .ToArray()
        });

        return Ok(result);
    }

    // Зміна ролі користувача.
    [HttpPatch("{id:guid}/role")]
    public async Task<IActionResult> ChangeRole(
        Guid id,
        [FromBody] UpdateUserRoleRequest request)
    {
        var currentAdmin = await _users.GetUserAsync(User);

        if (currentAdmin == null)
            return Unauthorized();

        if (currentAdmin.Id == id)
        {
            return Conflict(new
            {
                message = "Не можна змінювати власну роль."
            });
        }

        // Транзакція захищає від часткової зміни ролей.
        await using var transaction =
            await _db.Database.BeginTransactionAsync();

        var target = await _users.FindByIdAsync(id.ToString());

        if (target == null)
            return NotFound();

        var oldRoles = await _users.GetRolesAsync(target);
        string newRole = request.Role;

        if (oldRoles.Count == 1 && oldRoles[0] == newRole)
        {
            return Ok(new
            {
                target.Id,
                target.Email,
                Roles = oldRoles
            });
        }

        // Не дозволяємо видалити останнього адміністратора.
        if (oldRoles.Contains("ADMIN") && newRole != "ADMIN")
        {
            var admins = await _users.GetUsersInRoleAsync("ADMIN");

            if (admins.Count <= 1)
            {
                return Conflict(new
                {
                    message = "У системі має залишитися адміністратор."
                });
            }
        }

        // Додаємо нову роль.
        if (!oldRoles.Contains(newRole))
        {
            var addResult =
                await _users.AddToRoleAsync(target, newRole);

            if (!addResult.Succeeded)
            {
                return StatusCode(500, new
                {
                    message = "Не вдалося призначити роль."
                });
            }
        }

        // Прибираємо попередні ролі.
        var rolesToRemove = oldRoles
            .Where(r => r != newRole)
            .ToArray();

        if (rolesToRemove.Length > 0)
        {
            var removeResult = await _users
                .RemoveFromRolesAsync(target, rolesToRemove);

            if (!removeResult.Succeeded)
            {
                return StatusCode(500, new
                {
                    message = "Не вдалося оновити роль."
                });
            }
        }

        // Скасовуємо старі сеанси користувача.
        var stampResult =
            await _users.UpdateSecurityStampAsync(target);

        if (!stampResult.Succeeded)
        {
            return StatusCode(500, new
            {
                message = "Не вдалося оновити сеанси."
            });
        }

        await transaction.CommitAsync();

        return Ok(new
        {
            target.Id,
            target.Email,
            Roles = new[] { newRole },
            message = "Роль успішно змінено."
        });
    }
}
