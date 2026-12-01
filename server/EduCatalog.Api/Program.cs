using Microsoft.AspNetCore.Antiforgery;
using EduCatalog.Api.Data;
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);

// Контролери API
builder.Services.AddControllers();

// База даних SQLite
var dbPath = Path.Combine(
    builder.Environment.ContentRootPath,
    "educatalog.db");

builder.Services.AddDbContext<EduCatalogDbContext>(options =>
{
    // Each DbContext gets its own SQLite connection with Unicode-aware search.
    var connection = new SqliteConnection($"Data Source={dbPath}");
    connection.CreateFunction<string?, string?, bool>(
        "unicode_contains",
        (text, term) =>
            text != null && term != null &&
            text.Contains(term, StringComparison.OrdinalIgnoreCase),
        isDeterministic: true);

    options.UseSqlite(connection, contextOwnsConnection: true);
});

// Автентифікація та ролі
builder.Services
    .AddIdentity<User, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;

        options.Password.RequiredLength = 15;
        options.Password.RequireDigit = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireNonAlphanumeric = false;

        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(10);
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddEntityFrameworkStores<EduCatalogDbContext>()
    .AddDefaultTokenProviders();

// Захист сеансових cookie
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy =
        builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;

    options.ExpireTimeSpan = TimeSpan.FromHours(8);

    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = 401;
        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = 403;
        return Task.CompletedTask;
    };
});

// Дозволяємо React звертатися до API
builder.Services.AddCors(options =>
{
    options.AddPolicy("React", policy =>
        policy.WithOrigins(
            "http://localhost:5173",
            "http://localhost:4173"
            )
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "EduCatalog.AntiCsrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;

    options.Cookie.SecurePolicy =
        builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.None
            : CookieSecurePolicy.Always;
});

builder.Services.Configure<SecurityStampValidatorOptions>(
    options =>
    {
        options.ValidationInterval = TimeSpan.Zero;
    });

var app = builder.Build();

app.UseRouting();
app.UseCors("React");
app.UseAuthentication();
app.UseAuthorization();

// Перевірка CSRF для всіх запитів API, що змінюють дані
app.Use(async (context, next) =>
{
    bool changesData =
        HttpMethods.IsPost(context.Request.Method) ||
        HttpMethods.IsPut(context.Request.Method) ||
        HttpMethods.IsPatch(context.Request.Method) ||
        HttpMethods.IsDelete(context.Request.Method);

    if (context.Request.Path.StartsWithSegments("/api")
        && changesData)
    {
        var antiforgery = context.RequestServices
            .GetRequiredService<IAntiforgery>();

        if (!await antiforgery.IsRequestValidAsync(context))
        {
            context.Response.StatusCode = 400;

            await context.Response.WriteAsJsonAsync(new
            {
                code = "CSRF_INVALID",
                message = "Відсутній або недійсний захисний токен."
            });

            return;
        }
    }

    await next(context);
});

app.MapControllers();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();

    await DevelopmentSeeder.SeedAsync(scope.ServiceProvider);
    await CatalogDemoSeeder.SeedAsync(scope.ServiceProvider);
    await PerformanceSeeder.RunAsync(scope.ServiceProvider);
}



app.Run();
