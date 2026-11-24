
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EduCatalog.Api.Data;

public static class PerformanceSeeder
{
    private const string Marker = "EDUCATALOG_BENCH_2026";

    public static async Task RunAsync(IServiceProvider services)
    {
        string? mode = Environment.GetEnvironmentVariable("EDUCATALOG_BENCH");

        if (mode != "seed" && mode != "clean")
            return;

        var db = services.GetRequiredService<EduCatalogDbContext>();

        if (mode == "clean")
        {
            int deleted = await db.Materials
                .Where(m => m.Keywords == Marker)
                .ExecuteDeleteAsync();

            Console.WriteLine($"Видалено тестових матеріалів: {deleted}");
            return;
        }

        string? countValue = Environment.GetEnvironmentVariable(
            "EDUCATALOG_BENCH_COUNT");

        int count = 500;

        if (!string.IsNullOrWhiteSpace(countValue) &&
            (!int.TryParse(countValue, out count) ||
             count < 1 || count > 10000))
        {
            throw new InvalidOperationException(
                "EDUCATALOG_BENCH_COUNT має бути числом від 1 до 10000.");
        }

        var userManager = services.GetRequiredService<UserManager<User>>();

        var teacher = await userManager.FindByEmailAsync(
            "teacher@educatalog.test");

        var discipline = await db.Disciplines
            .FirstOrDefaultAsync(d => d.Code == "WEB");

        if (teacher == null || discipline == null)
            throw new InvalidOperationException(
                "Не знайдено демонстраційного викладача або дисципліну WEB.");

        var existing = (await db.Materials
            .Where(m => m.Keywords == Marker)
            .Select(m => m.Title)
            .ToListAsync()).ToHashSet();

        if (existing.Count > count)
            throw new InvalidOperationException(
                $"У базі вже {existing.Count} тестових матеріалів. " +
                "Перед створенням меншого набору виконайте очищення.");

        for (int i = 1; i <= count; i++)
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

        int actualCount = await db.Materials
            .CountAsync(m => m.Keywords == Marker);

        if (actualCount != count)
            throw new InvalidOperationException(
                $"Очікувалося {count} матеріалів, фактично {actualCount}.");

        Console.WriteLine(
            $"Підготовлено {actualCount} матеріалів для тестування продуктивності.");
    }
}
