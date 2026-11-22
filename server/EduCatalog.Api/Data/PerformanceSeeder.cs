
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduCatalog.Api.Data;

public static class PerformanceSeeder
{
    private const string Marker = "EDUCATALOG_BENCH_2026";

    public static async Task RunAsync(IServiceProvider services)
    {
        string? mode = Environment.GetEnvironmentVariable(
            "EDUCATALOG_BENCH");

        if (mode != "seed" && mode != "clean")
            return;

        var db = services.GetRequiredService<EduCatalogDbContext>();

        if (mode == "clean")
        {
            int deleted = await db.Materials
                .Where(m => m.Keywords == Marker)
                .ExecuteDeleteAsync();

            Console.WriteLine(
                $"Видалено тестових матеріалів: {deleted}");

            return;
        }

        var userManager = services
            .GetRequiredService<UserManager<User>>();

        var teacher = await userManager.FindByEmailAsync(
            "teacher@educatalog.test");

        var discipline = await db.Disciplines
            .FirstOrDefaultAsync(d => d.Code == "WEB");

        if (teacher == null || discipline == null)
            throw new Exception(
                "Не знайдено демонстраційного викладача або дисципліну WEB.");

        var existing = (await db.Materials
            .Where(m => m.Keywords == Marker)
            .Select(m => m.Title)
            .ToListAsync()).ToHashSet();

        for (int i = 1; i <= 500; i++)
        {
            string title = $"{Marker}_{i:D4} — Тестовий матеріал";

            if (existing.Contains(title))
                continue;

            db.Materials.Add(new Material
            {
                Title = title,
                Description =
                    $"Демонстраційний матеріал №{i} для вимірювання пошуку.",
                Keywords = Marker,
                AuthorId = teacher.Id,
                DisciplineId = discipline.Id,
                AccessCategoryId = 1,
                Status = "PUBLISHED"
            });
        }

        await db.SaveChangesAsync();

        Console.WriteLine(
            "Підготовлено 500 матеріалів для тестування продуктивності.");
    }
}
