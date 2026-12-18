using System;
using System.IO;
using Microsoft.EntityFrameworkCore;

namespace SmartHome.Core.Data
{
    public sealed class SmartHomeDbContext : DbContext
    {
        public DbSet<DeviceEntity> Devices => Set<DeviceEntity>();

        public SmartHomeDbContext(DbContextOptions<SmartHomeDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<DeviceEntity>(entity =>
            {
                entity.ToTable("Devices");
                entity.HasKey(d => d.Id);

                entity.Property(d => d.Name)
                    .IsRequired()
                    .HasMaxLength(100)
                    .HasColumnType("TEXT COLLATE NOCASE");

                entity.Property(d => d.DeviceType)
                    .IsRequired()
                    .HasMaxLength(50);

                entity.HasIndex(d => d.Name)
                    .IsUnique();
            });
        }
    }

    public static class DatabasePathResolver
    {
        public static string GetConnectionString()
        {
            string? envPath = Environment.GetEnvironmentVariable("SMARTHOME_DB_PATH");
            string dbPath = !string.IsNullOrWhiteSpace(envPath)
                ? envPath
                : Path.Combine(FindSolutionRootOrBaseDirectory(), "smarthome.db");

            return $"Data Source={dbPath}";
        }

        private static string FindSolutionRootOrBaseDirectory()
        {
            DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "SmartHome.sln")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }

            return AppContext.BaseDirectory;
        }
    }
}
