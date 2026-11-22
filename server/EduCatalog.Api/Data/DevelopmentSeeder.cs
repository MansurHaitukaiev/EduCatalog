
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Identity;

namespace EduCatalog.Api.Data;

public static class DevelopmentSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services
            .GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        var userManager = services
            .GetRequiredService<UserManager<User>>();

        var configuration = services
            .GetRequiredService<IConfiguration>();

        string[] roles = ["STUDENT", "TEACHER", "ADMIN"];

        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(
                    new IdentityRole<Guid>(role));

                if (!result.Succeeded)
                    throw new Exception($"Не вдалося створити роль {role}");
            }
        }

        var password = configuration["DemoUsers:Password"];

        if (string.IsNullOrEmpty(password) || password.Length < 15)
            throw new Exception(
                "Задай DemoUsers:Password (мінімум 15 символів).");

        var accounts = new[]
        {
            ("student@educatalog.test", "Студент", "STUDENT"),
            ("teacher@educatalog.test", "Викладач", "TEACHER"),
            ("admin@educatalog.test", "Адміністратор", "ADMIN")
        };

        foreach (var (email, name, role) in accounts)
        {
            var user = await userManager.FindByEmailAsync(email);

            // Початкову роль призначаємо тільки новому користувачу.
            if (user == null)
            {
                var newUser = new User
                {
                    UserName = email,
                    Email = email,
                    DisplayName = name,
                    EmailConfirmed = true
                };

                var createResult =
                    await userManager.CreateAsync(newUser, password);

                if (!createResult.Succeeded)
                {
                    throw new Exception(string.Join("; ",
                        createResult.Errors.Select(e => e.Description)));
                }

                var roleResult =
                    await userManager.AddToRoleAsync(newUser, role);

                if (!roleResult.Succeeded)
                {
                    throw new Exception(string.Join("; ",
                        roleResult.Errors.Select(e => e.Description)));
                }

                Console.WriteLine($"Створено: {email} ({role})");
            }
        }

    }
}
