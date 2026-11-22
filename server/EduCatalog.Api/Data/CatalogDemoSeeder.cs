
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduCatalog.Api.Data;

public static class CatalogDemoSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<EduCatalogDbContext>();
        var users = services.GetRequiredService<UserManager<User>>();

        // Створюємо дисципліни, якщо їх ще немає.
        if (!await db.Disciplines.AnyAsync(d => d.Code == "WEB"))
        {
            db.Disciplines.Add(new Discipline
            {
                Code = "WEB",
                Name = "Вебтехнології та вебдизайн"
            });
        }

        if (!await db.Disciplines.AnyAsync(d => d.Code == "DB"))
        {
            db.Disciplines.Add(new Discipline
            {
                Code = "DB",
                Name = "Бази даних"
            });
        }

        await db.SaveChangesAsync();

        var web = await db.Disciplines
            .SingleAsync(d => d.Code == "WEB");

        var databases = await db.Disciplines
            .SingleAsync(d => d.Code == "DB");

        var teacher = await users.FindByEmailAsync(
            "teacher@educatalog.test");

        if (teacher == null)
            throw new Exception("Демонстраційного викладача не знайдено.");

        var samples = new[]
        {
            new
            {
                Title = "Основи HTML та семантичної розмітки",
                Description = "Навчальний конспект про структуру HTML-документа.",
                Keywords = "HTML, семантика, веброзробка",
                DisciplineId = web.Id,
                CategoryId = 1,
                Status = "PUBLISHED"
            },
            new
            {
                Title = "Основи SQL-запитів",
                Description = "Приклади використання SELECT, WHERE та JOIN.",
                Keywords = "SQL, бази даних, запити",
                DisciplineId = databases.Id,
                CategoryId = 1,
                Status = "PUBLISHED"
            },
            new
            {
                Title = "Методичні рекомендації для викладачів",
                Description = "Рекомендації щодо перевірки лабораторних робіт.",
                Keywords = "методика, оцінювання",
                DisciplineId = web.Id,
                CategoryId = 2,
                Status = "PUBLISHED"
            },
            new
            {
                Title = "Чернетка майбутньої лекції з CSS",
                Description = "Матеріал, який ще не опубліковано.",
                Keywords = "CSS, стилі",
                DisciplineId = web.Id,
                CategoryId = 1,
                Status = "DRAFT"
            }
        };

        foreach (var item in samples)
        {
            bool exists = await db.Materials.AnyAsync(m =>
                m.Title == item.Title &&
                m.AuthorId == teacher.Id);

            if (exists)
                continue;

            db.Materials.Add(new Material
            {
                Title = item.Title,
                Description = item.Description,
                Keywords = item.Keywords,
                DisciplineId = item.DisciplineId,
                AccessCategoryId = item.CategoryId,
                Status = item.Status,
                AuthorId = teacher.Id
            });
        }

        await db.SaveChangesAsync();

        Console.WriteLine("Демонстраційні матеріали каталогу готові.");
    }
}
