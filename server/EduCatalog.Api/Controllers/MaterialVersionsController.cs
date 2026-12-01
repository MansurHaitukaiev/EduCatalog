
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using EduCatalog.Api.Data;
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EduCatalog.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/materials/{materialId:guid}/versions")]
public class MaterialVersionsController : ControllerBase
{
    private const long MaxFileSize = 10 * 1024 * 1024;
    // Serializes version numbering per material within this server process.
    // Cross-process UNIQUE collisions are still handled as HTTP 409 below.
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> VersionUploadLocks = new();

    private readonly EduCatalogDbContext _db;
    private readonly UserManager<User> _users;
    private readonly IWebHostEnvironment _environment;

    public MaterialVersionsController(
        EduCatalogDbContext db,
        UserManager<User> users,
        IWebHostEnvironment environment)
    {
        _db = db;
        _users = users;
        _environment = environment;
    }

    // Додавання версії: лише викладач-власник або адміністратор.
    [HttpPost]
    [Authorize(Roles = "TEACHER,ADMIN")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(11 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 11 * 1024 * 1024)]
    public async Task<IActionResult> UploadVersion(
        Guid materialId,
        [FromForm] IFormFile? file)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var material = await _db.Materials.FindAsync(materialId);
        if (material == null) return NotFound();

        if (!User.IsInRole("ADMIN") && material.AuthorId != user.Id)
            return Forbid();

        if (file == null || file.Length == 0)
            return BadRequest(new
            {
                message = "Оберіть непорожній файл."
            });

        if (file.Length > MaxFileSize)
            return BadRequest(new
            {
                message = "Максимальний розмір файлу — 10 МіБ."
            });

        // Не довіряємо шляху, який передав браузер.
        var originalName = Path.GetFileName(
            file.FileName.Replace('\\', '/')).Trim();

        if (string.IsNullOrWhiteSpace(originalName) ||
            originalName.Length > 180 ||
            originalName.Any(char.IsControl))
        {
            return BadRequest(new
            {
                message = "Некоректна назва файлу."
            });
        }

        string extension = Path.GetExtension(originalName)
            .ToLowerInvariant();

        string? mimeType = extension switch
        {
            ".pdf" => "application/pdf",
            ".docx" =>
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".txt" => "text/plain; charset=utf-8",
            _ => null
        };

        if (mimeType == null)
            return BadRequest(new
            {
                message = "Дозволені лише PDF, DOCX і TXT."
            });

        // Закрите сховище, яке не належить до wwwroot.
        string directory = Path.Combine(
            _environment.ContentRootPath,
            "PrivateFiles");

        Directory.CreateDirectory(directory);

        // Випадкове ім'я, яке не залежить від назви користувача.
        string storageKey =
            Guid.NewGuid().ToString("N") + extension;

        string fullPath = Path.Combine(directory, storageKey);

        try
        {
            await using (var destination = new FileStream(
                fullPath, FileMode.CreateNew, FileAccess.Write))
            {
                await file.CopyToAsync(destination);
            }

            // Перевіряємо не лише розширення, а й базовий формат.
            if (!HasExpectedFormat(fullPath, extension))
            {
                System.IO.File.Delete(fullPath);

                return BadRequest(new
                {
                    message = "Вміст файлу не відповідає формату."
                });
            }

            var uploadLock = VersionUploadLocks.GetOrAdd(
                materialId, static _ => new SemaphoreSlim(1, 1));
            await uploadLock.WaitAsync(HttpContext.RequestAborted);
            try
            {
                int lastNumber = await _db.MaterialVersions
                    .Where(v => v.MaterialId == materialId)
                    .MaxAsync(v => (int?)v.VersionNumber) ?? 0;

                var version = new MaterialVersion
                {
                    MaterialId = materialId,
                    VersionNumber = lastNumber + 1,
                    FileName = originalName,
                    MimeType = mimeType,
                    SizeBytes = file.Length,
                    StorageKey = storageKey
                };

                _db.MaterialVersions.Add(version);
                await _db.SaveChangesAsync();

                return Created(
                    $"/api/materials/{materialId}/versions/{version.Id}/download",
                    new
                    {
                        version.Id,
                        version.VersionNumber,
                        version.FileName,
                        version.SizeBytes,
                        version.UploadedAt
                    });
            }
            finally
            {
                uploadLock.Release();
            }
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is Microsoft.Data.Sqlite.SqliteException sqlite &&
            sqlite.SqliteErrorCode == 19 &&
            sqlite.SqliteExtendedErrorCode == 2067)
        {
            // UNIQUE-constraint conflict during a concurrent version upload.
            System.IO.File.Delete(fullPath);
            return Conflict(new
            {
                message = "Конфлікт номера версії. Повторіть завантаження."
            });
        }
        catch
        {
            System.IO.File.Delete(fullPath);
            throw;
        }
    }

    // Перегляд історії версій.
    [HttpGet]
    public async Task<IActionResult> GetVersions(Guid materialId)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var material = await _db.Materials
            .Include(m => m.AccessCategory)
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == materialId);

        if (material == null || !CanRead(material, user))
            return NotFound();

        var versions = await _db.MaterialVersions
            .AsNoTracking()
            .Where(v => v.MaterialId == materialId)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new
            {
                v.Id,
                v.VersionNumber,
                v.FileName,
                v.SizeBytes,
                v.UploadedAt
            })
            .ToListAsync();

        return Ok(versions);
    }

    // Захищене завантаження конкретної версії.
    [HttpGet("{versionId:guid}/download")]
    public async Task<IActionResult> Download(
        Guid materialId,
        Guid versionId)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var material = await _db.Materials
            .Include(m => m.AccessCategory)
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == materialId);

        if (material == null || !CanRead(material, user))
            return NotFound();

        var version = await _db.MaterialVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v =>
                v.Id == versionId && v.MaterialId == materialId);

        if (version == null) return NotFound();

        string fullPath = Path.Combine(
            _environment.ContentRootPath,
            "PrivateFiles",
            version.StorageKey);

        if (!System.IO.File.Exists(fullPath))
            return Problem(
                "Файл відсутній у сховищі.",
                statusCode: 500);

        return PhysicalFile(
            fullPath,
            version.MimeType,
            version.FileName);
    }

    private bool CanRead(Material material, User user)
    {
        if (User.IsInRole("ADMIN"))
            return true;

        if (User.IsInRole("TEACHER") &&
            material.AuthorId == user.Id)
            return true;

        if (material.Status != "PUBLISHED")
            return false;

        if (material.AccessCategory.Code == "AUTHENTICATED")
            return true;

        return material.AccessCategory.Code == "STAFF" &&
               User.IsInRole("TEACHER");
    }

    private static bool HasExpectedFormat(
        string path, string extension)
    {
        try
        {
            if (extension == ".pdf")
            {
                using var stream = System.IO.File.OpenRead(path);
                var header = new byte[5];

                return stream.Read(header, 0, 5) == 5 &&
                       header.SequenceEqual(
                           Encoding.ASCII.GetBytes("%PDF-"));
            }

            if (extension == ".docx")
            {
                using var archive = ZipFile.OpenRead(path);

                return archive.GetEntry("[Content_Types].xml") != null &&
                       archive.GetEntry("word/document.xml") != null;
            }

            if (extension == ".txt")
            {
                var content = System.IO.File.ReadAllText(
                    path, new UTF8Encoding(false, true));

                return !content.Contains('\0');
            }
        }
        catch (InvalidDataException) { }
        catch (DecoderFallbackException) { }
        catch (IOException) { }

        return false;
    }
}
