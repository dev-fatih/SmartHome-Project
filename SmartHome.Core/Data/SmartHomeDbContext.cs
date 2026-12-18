using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SmartHome.Core.Devices;

namespace SmartHome.Core.Data
{
    public sealed class SmartHomeDbContext : DbContext
    {
        public DbSet<DeviceEntity> Devices => Set<DeviceEntity>();
        public DbSet<DeviceTypeEntity> DeviceTypes => Set<DeviceTypeEntity>();
        public DbSet<RoomEntity> Rooms => Set<RoomEntity>();
        public DbSet<SceneEntity> Scenes => Set<SceneEntity>();
        public DbSet<SceneActionEntity> SceneActions => Set<SceneActionEntity>();
        public DbSet<ActivityLogEntity> ActivityLogs => Set<ActivityLogEntity>();
        public DbSet<AutomationEntity> Automations => Set<AutomationEntity>();
        public DbSet<UiThemeHistoryEntity> ThemeHistory => Set<UiThemeHistoryEntity>();

        public SmartHomeDbContext(DbContextOptions<SmartHomeDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<RoomEntity>(entity =>
            {
                entity.ToTable("Rooms");
                entity.HasKey(r => r.Id);
                entity.Property(r => r.Name)
                    .IsRequired()
                    .HasMaxLength(60)
                    .HasColumnType("TEXT COLLATE NOCASE");
                entity.Property(r => r.Icon).IsRequired().HasMaxLength(32);
                entity.HasIndex(r => r.Name).IsUnique();
            });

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
                    .HasMaxLength(50)
                    .HasColumnType("TEXT COLLATE NOCASE");

                entity.HasIndex(d => d.Name).IsUnique();

                entity.HasOne(d => d.Room)
                    .WithMany()
                    .HasForeignKey(d => d.RoomId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<DeviceTypeEntity>(entity =>
            {
                entity.ToTable("DeviceTypes");
                entity.HasKey(t => t.Id);

                entity.Property(t => t.TypeName)
                    .IsRequired()
                    .HasMaxLength(50)
                    .HasColumnType("TEXT COLLATE NOCASE");

                entity.Property(t => t.SettingName).IsRequired().HasMaxLength(50);
                entity.Property(t => t.Unit).HasMaxLength(16);
                entity.Property(t => t.Icon).IsRequired().HasMaxLength(32);
                entity.Property(t => t.AccentColor).IsRequired().HasMaxLength(16);
                entity.HasIndex(t => t.TypeName).IsUnique();
            });

            modelBuilder.Entity<SceneEntity>(entity =>
            {
                entity.ToTable("Scenes");
                entity.HasKey(s => s.Id);
                entity.Property(s => s.Name)
                    .IsRequired()
                    .HasMaxLength(60)
                    .HasColumnType("TEXT COLLATE NOCASE");
                entity.Property(s => s.Description).HasMaxLength(200);
                entity.Property(s => s.Icon).IsRequired().HasMaxLength(32);
                entity.Property(s => s.AccentColor).IsRequired().HasMaxLength(16);
                entity.HasIndex(s => s.Name).IsUnique();

                entity.HasMany(s => s.Actions)
                    .WithOne(a => a.Scene)
                    .HasForeignKey(a => a.SceneId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<SceneActionEntity>(entity =>
            {
                entity.ToTable("SceneActions");
                entity.HasKey(a => a.Id);
                entity.Property(a => a.TargetDeviceName).HasMaxLength(100);
                entity.Property(a => a.TargetDeviceType).HasMaxLength(50);
            });

            modelBuilder.Entity<ActivityLogEntity>(entity =>
            {
                entity.ToTable("ActivityLogs");
                entity.HasKey(l => l.Id);
                entity.Property(l => l.Category).IsRequired().HasMaxLength(32);
                entity.Property(l => l.Action).IsRequired().HasMaxLength(60);
                entity.Property(l => l.TargetName).IsRequired().HasMaxLength(100);
                entity.Property(l => l.Details).HasMaxLength(240);
                entity.HasIndex(l => l.TimestampUtc);
            });

            modelBuilder.Entity<AutomationEntity>(entity =>
            {
                entity.ToTable("Automations");
                entity.HasKey(a => a.Id);
                entity.Property(a => a.Name).IsRequired().HasMaxLength(80);
                entity.Property(a => a.TriggerType).IsRequired().HasMaxLength(24);
                entity.Property(a => a.TimeOfDay).HasMaxLength(8);
                entity.Property(a => a.ActionType).IsRequired().HasMaxLength(24);
                entity.Property(a => a.TargetName).IsRequired().HasMaxLength(100);
            });

            modelBuilder.Entity<UiThemeHistoryEntity>(entity =>
            {
                entity.ToTable("UiThemeHistory");
                entity.HasKey(h => h.Id);
                entity.Property(h => h.ThemeName).IsRequired().HasMaxLength(80);
                entity.Property(h => h.Prompt).HasMaxLength(500);
                entity.Property(h => h.Provider).IsRequired().HasMaxLength(32);
                entity.Property(h => h.ConfigJson).IsRequired();
                entity.HasIndex(h => h.CreatedAtUtc);
            });
        }
    }

    public static class DatabaseInitializer
    {
        private static readonly (string TypeName, string SettingName, int Min, int Max, string Unit, string Icon, string Color, int Watts)[] BuiltInTypes =
        {
            ("AC", "Temperature", AC.MinTemperature, AC.MaxTemperature, "°C", "fan", "#2563A6", 1200),
            ("TV", "Volume", TV.MinVolume, TV.MaxVolume, "%", "tv", "#7A4988", 120),
            ("BalconyDoor", "Opening", BalconyDoor.MinOpening, BalconyDoor.MaxOpening, "%", "door", "#237A65", 65),
            ("SmartLight", "Brightness", SmartLight.MinBrightness, SmartLight.MaxBrightness, "%", "sun", "#D9821E", 15),
            ("SmartWindow", "Tilt Angle", SmartWindow.MinAngle, SmartWindow.MaxAngle, "°", "wind", "#3B82A6", 45),
        };

        private static readonly (string Name, string Icon)[] DefaultRooms =
        {
            ("Living Room", "sofa"),
            ("Bedroom", "moon"),
            ("Kitchen", "flame"),
            ("Balcony", "sun"),
            ("Office", "zap")
        };

        public static async Task InitializeAsync(SmartHomeDbContext db, CancellationToken ct = default)
        {
            await db.Database.EnsureCreatedAsync(ct);

            // Enable WAL mode & busy timeout for safe concurrent access (API + Console + AutomationWorker)
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;", ct);

            // Idempotent schema upgrades for pre-existing smarthome.db files.
            await db.Database.ExecuteSqlRawAsync(@"
                CREATE TABLE IF NOT EXISTS Rooms (
                    Id INTEGER NOT NULL CONSTRAINT PK_Rooms PRIMARY KEY AUTOINCREMENT,
                    Name TEXT COLLATE NOCASE NOT NULL,
                    Icon TEXT NOT NULL DEFAULT 'home',
                    CreatedAtUtc TEXT NOT NULL
                );
                CREATE UNIQUE INDEX IF NOT EXISTS IX_Rooms_Name ON Rooms (Name);

                CREATE TABLE IF NOT EXISTS DeviceTypes (
                    Id INTEGER NOT NULL CONSTRAINT PK_DeviceTypes PRIMARY KEY AUTOINCREMENT,
                    TypeName TEXT COLLATE NOCASE NOT NULL,
                    SettingName TEXT NOT NULL,
                    MinValue INTEGER NOT NULL,
                    MaxValue INTEGER NOT NULL,
                    Unit TEXT NOT NULL DEFAULT '',
                    Icon TEXT NOT NULL DEFAULT 'sliders',
                    AccentColor TEXT NOT NULL DEFAULT '#D95338',
                    PowerWatts INTEGER NOT NULL DEFAULT 50,
                    IsBuiltIn INTEGER NOT NULL DEFAULT 0,
                    CreatedAtUtc TEXT NOT NULL
                );
                CREATE UNIQUE INDEX IF NOT EXISTS IX_DeviceTypes_TypeName ON DeviceTypes (TypeName);

                CREATE TABLE IF NOT EXISTS Scenes (
                    Id INTEGER NOT NULL CONSTRAINT PK_Scenes PRIMARY KEY AUTOINCREMENT,
                    Name TEXT COLLATE NOCASE NOT NULL,
                    Description TEXT NOT NULL DEFAULT '',
                    Icon TEXT NOT NULL DEFAULT 'sparkles',
                    AccentColor TEXT NOT NULL DEFAULT '#D95338',
                    IsBuiltIn INTEGER NOT NULL DEFAULT 0,
                    CreatedAtUtc TEXT NOT NULL
                );
                CREATE UNIQUE INDEX IF NOT EXISTS IX_Scenes_Name ON Scenes (Name);

                CREATE TABLE IF NOT EXISTS SceneActions (
                    Id INTEGER NOT NULL CONSTRAINT PK_SceneActions PRIMARY KEY AUTOINCREMENT,
                    SceneId INTEGER NOT NULL,
                    TargetDeviceName TEXT NULL,
                    TargetDeviceType TEXT NULL,
                    SetPower INTEGER NULL,
                    SetSettingValue INTEGER NULL,
                    CONSTRAINT FK_SceneActions_Scenes_SceneId FOREIGN KEY (SceneId) REFERENCES Scenes (Id) ON DELETE CASCADE
                );

                CREATE TABLE IF NOT EXISTS ActivityLogs (
                    Id INTEGER NOT NULL CONSTRAINT PK_ActivityLogs PRIMARY KEY AUTOINCREMENT,
                    Category TEXT NOT NULL,
                    Action TEXT NOT NULL,
                    TargetName TEXT NOT NULL,
                    Details TEXT NOT NULL DEFAULT '',
                    TimestampUtc TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS IX_ActivityLogs_TimestampUtc ON ActivityLogs (TimestampUtc);

                CREATE TABLE IF NOT EXISTS Automations (
                    Id INTEGER NOT NULL CONSTRAINT PK_Automations PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    TriggerType TEXT NOT NULL,
                    TimeOfDay TEXT NULL,
                    RunAtUtc TEXT NULL,
                    ActionType TEXT NOT NULL,
                    TargetName TEXT NOT NULL,
                    IsEnabled INTEGER NOT NULL DEFAULT 1,
                    LastTriggeredUtc TEXT NULL,
                    CreatedAtUtc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS UiThemeHistory (
                    Id INTEGER NOT NULL CONSTRAINT PK_UiThemeHistory PRIMARY KEY AUTOINCREMENT,
                    ThemeName TEXT NOT NULL,
                    Prompt TEXT NOT NULL DEFAULT '',
                    Provider TEXT NOT NULL DEFAULT 'builtin',
                    ConfigJson TEXT NOT NULL,
                    IsActive INTEGER NOT NULL DEFAULT 0,
                    CreatedAtUtc TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS IX_UiThemeHistory_CreatedAtUtc ON UiThemeHistory (CreatedAtUtc);
            ", ct);

            await EnsureColumnExistsAsync(db, "Devices", "RoomId", "INTEGER NULL", ct);
            await EnsureColumnExistsAsync(db, "DeviceTypes", "PowerWatts", "INTEGER NOT NULL DEFAULT 50", ct);

            DateTime now = DateTime.UtcNow;

            // 1. Seed Built-In Device Types
            foreach (var t in BuiltInTypes)
            {
                DeviceTypeEntity? existing = await db.DeviceTypes.FirstOrDefaultAsync(x => x.TypeName == t.TypeName, ct);
                if (existing == null)
                {
                    db.DeviceTypes.Add(new DeviceTypeEntity
                    {
                        TypeName = t.TypeName,
                        SettingName = t.SettingName,
                        MinValue = t.Min,
                        MaxValue = t.Max,
                        Unit = t.Unit,
                        Icon = t.Icon,
                        AccentColor = t.Color,
                        PowerWatts = t.Watts,
                        IsBuiltIn = true,
                        CreatedAtUtc = now
                    });
                }
                else if (existing.PowerWatts == 50 && t.Watts != 50)
                {
                    existing.PowerWatts = t.Watts;
                }
            }
            await db.SaveChangesAsync(ct);

            // 2. Seed Default Rooms
            foreach (var r in DefaultRooms)
            {
                bool exists = await db.Rooms.AnyAsync(x => x.Name == r.Name, ct);
                if (!exists)
                {
                    db.Rooms.Add(new RoomEntity
                    {
                        Name = r.Name,
                        Icon = r.Icon,
                        CreatedAtUtc = now
                    });
                }
            }
            await db.SaveChangesAsync(ct);

            // Assign unassigned existing devices to Living Room
            RoomEntity? livingRoom = await db.Rooms.FirstOrDefaultAsync(r => r.Name == "Living Room", ct);
            if (livingRoom != null)
            {
                List<DeviceEntity> unassigned = await db.Devices.Where(d => d.RoomId == null).ToListAsync(ct);
                if (unassigned.Count > 0)
                {
                    foreach (DeviceEntity d in unassigned)
                    {
                        d.RoomId = livingRoom.Id;
                    }
                    await db.SaveChangesAsync(ct);
                }
            }

            // 3. Seed Built-In Scenes
            if (!await db.Scenes.AnyAsync(ct))
            {
                db.Scenes.AddRange(
                    new SceneEntity
                    {
                        Name = "Movie Night",
                        Description = "Turn TV on (45%), dim lights to 15%, close balcony door.",
                        Icon = "tv",
                        AccentColor = "#7A4988",
                        IsBuiltIn = true,
                        CreatedAtUtc = now,
                        Actions = new List<SceneActionEntity>
                        {
                            new SceneActionEntity { TargetDeviceType = "TV", SetPower = true, SetSettingValue = 45 },
                            new SceneActionEntity { TargetDeviceType = "SmartLight", SetPower = true, SetSettingValue = 15 },
                            new SceneActionEntity { TargetDeviceType = "BalconyDoor", SetPower = false, SetSettingValue = 0 }
                        }
                    },
                    new SceneEntity
                    {
                        Name = "Good Night",
                        Description = "Lights & TV off, AC set to 22°C, doors & windows closed.",
                        Icon = "moon",
                        AccentColor = "#2563A6",
                        IsBuiltIn = true,
                        CreatedAtUtc = now,
                        Actions = new List<SceneActionEntity>
                        {
                            new SceneActionEntity { TargetDeviceType = "SmartLight", SetPower = false },
                            new SceneActionEntity { TargetDeviceType = "TV", SetPower = false },
                            new SceneActionEntity { TargetDeviceType = "AC", SetPower = true, SetSettingValue = 22 },
                            new SceneActionEntity { TargetDeviceType = "BalconyDoor", SetPower = false, SetSettingValue = 0 },
                            new SceneActionEntity { TargetDeviceType = "SmartWindow", SetPower = false, SetSettingValue = 0 }
                        }
                    },
                    new SceneEntity
                    {
                        Name = "Morning Refresh",
                        Description = "Open windows (60°) & balcony (50%), warm lights at 80%, AC off.",
                        Icon = "sun",
                        AccentColor = "#D9821E",
                        IsBuiltIn = true,
                        CreatedAtUtc = now,
                        Actions = new List<SceneActionEntity>
                        {
                            new SceneActionEntity { TargetDeviceType = "SmartWindow", SetPower = true, SetSettingValue = 60 },
                            new SceneActionEntity { TargetDeviceType = "BalconyDoor", SetPower = true, SetSettingValue = 50 },
                            new SceneActionEntity { TargetDeviceType = "SmartLight", SetPower = true, SetSettingValue = 80 },
                            new SceneActionEntity { TargetDeviceType = "AC", SetPower = false }
                        }
                    },
                    new SceneEntity
                    {
                        Name = "Leave Home",
                        Description = "Power off every device and secure doors & windows.",
                        Icon = "lock",
                        AccentColor = "#237A65",
                        IsBuiltIn = true,
                        CreatedAtUtc = now,
                        Actions = new List<SceneActionEntity>
                        {
                            new SceneActionEntity { TargetDeviceType = "*", SetPower = false },
                            new SceneActionEntity { TargetDeviceType = "BalconyDoor", SetSettingValue = 0 },
                            new SceneActionEntity { TargetDeviceType = "SmartWindow", SetSettingValue = 0 }
                        }
                    }
                );
                await db.SaveChangesAsync(ct);
            }
        }

        private static async Task EnsureColumnExistsAsync(
            SmartHomeDbContext db,
            string tableName,
            string columnName,
            string columnDefinition,
            CancellationToken ct)
        {
            DbConnection conn = db.Database.GetDbConnection();
            bool shouldClose = conn.State != System.Data.ConnectionState.Open;
            if (shouldClose)
            {
                await conn.OpenAsync(ct);
            }

            try
            {
                using (DbCommand cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"PRAGMA table_info({tableName});";
                    using (DbDataReader reader = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await reader.ReadAsync(ct))
                        {
                            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                            {
                                return;
                            }
                        }
                    }
                }

                using (DbCommand alterCmd = conn.CreateCommand())
                {
                    alterCmd.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinition};";
                    await alterCmd.ExecuteNonQueryAsync(ct);
                }
            }
            finally
            {
                if (shouldClose)
                {
                    await conn.CloseAsync();
                }
            }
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
