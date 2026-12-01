
using EduCatalog.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace EduCatalog.Api.Data;

public class EduCatalogDbContext
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>
{
    public EduCatalogDbContext(
        DbContextOptions<EduCatalogDbContext> options)
        : base(options) { }

    public DbSet<Discipline> Disciplines => Set<Discipline>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<MaterialVersion> MaterialVersions
        => Set<MaterialVersion>();
    public DbSet<AccessCategory> AccessCategories
        => Set<AccessCategory>();

    // Translated by EF Core into a SQLite scalar function; not run in LINQ on the client.
    [DbFunction("unicode_contains", IsBuiltIn = true)]
    public static bool UnicodeContains(string? source, string search)
        => throw new NotSupportedException("Only valid inside an EF Core query.");

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<User>(entity =>
        {
            entity.Property(x => x.DisplayName)
                .HasMaxLength(120).IsRequired();

            entity.HasIndex(x => x.NormalizedEmail)
                .IsUnique();
        });

        builder.Entity<Discipline>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Code)
                .HasMaxLength(30).IsRequired();
            entity.Property(x => x.Name)
                .HasMaxLength(200).IsRequired();
        });

        builder.Entity<AccessCategory>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Code).IsRequired();

            entity.HasData(
                new AccessCategory
                {
                    Id = 1,
                    Code = "AUTHENTICATED"
                },
                new AccessCategory
                {
                    Id = 2,
                    Code = "STAFF"
                }
            );
        });

        builder.Entity<Material>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Title)
                .HasMaxLength(200).IsRequired();

            entity.Property(x => x.Status)
                .HasMaxLength(20).IsRequired();

            entity.ToTable("Materials", table =>
                table.HasCheckConstraint(
                    "CK_Materials_Status",
                    "\"Status\" IN ('DRAFT', 'PUBLISHED', 'ARCHIVED')"));

            entity.HasOne(x => x.Author)
                .WithMany(x => x.Materials)
                .HasForeignKey(x => x.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Discipline)
                .WithMany(x => x.Materials)
                .HasForeignKey(x => x.DisciplineId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.AccessCategory)
                .WithMany(x => x.Materials)
                .HasForeignKey(x => x.AccessCategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new
            {
                x.DisciplineId,
                x.Status,
                x.AccessCategoryId
            });
        });

        builder.Entity<MaterialVersion>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.Material)
                .WithMany(x => x.Versions)
                .HasForeignKey(x => x.MaterialId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new
            {
                x.MaterialId,
                x.VersionNumber
            }).IsUnique();

            entity.ToTable("MaterialVersions", table =>
                table.HasCheckConstraint(
                    "CK_Version_Values",
                    "\"VersionNumber\" > 0 AND " +
                    "\"SizeBytes\" > 0 AND " +
                    "\"SizeBytes\" <= 10485760"));
        });
    }
}
