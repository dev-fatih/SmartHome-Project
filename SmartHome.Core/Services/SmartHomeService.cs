using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SmartHome.Core.Data;
using SmartHome.Core.Devices;

namespace SmartHome.Core.Services
{
    public sealed class SmartHomeService
    {
        private const int MaxActivityLogRows = 500;
        private static readonly Regex HexColorRegex = new Regex("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
        private static readonly Regex TimeOfDayRegex = new Regex("^([01]\\d|2[0-3]):[0-5]\\d$", RegexOptions.Compiled);

        private static readonly HashSet<string> AllowedIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "fan", "tv", "door", "sun", "wind", "thermometer", "droplet", "zap", "lock", "speaker", "flame", "sliders", "sofa", "moon", "home", "sparkles"
        };

        private readonly SmartHomeDbContext _db;

        public SmartHomeService(SmartHomeDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        // ==================== Rooms ====================

        public async Task<IReadOnlyList<RoomEntity>> GetAllRoomsAsync(CancellationToken ct = default)
        {
            return await _db.Rooms
                .AsNoTracking()
                .OrderBy(r => r.Name)
                .ToListAsync(ct);
        }

        public async Task<RoomEntity> AddRoomAsync(string name, string icon = "home", CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Room name cannot be empty.", nameof(name));
            }

            string normalized = name.Trim();
            if (normalized.Length > 60)
            {
                throw new ArgumentException("Room name must be 60 characters or fewer.", nameof(name));
            }

            if (await _db.Rooms.AnyAsync(r => r.Name == normalized, ct))
            {
                throw new InvalidOperationException($"Room '{normalized}' already exists.");
            }

            var room = new RoomEntity
            {
                Name = normalized,
                Icon = NormalizeIcon(icon, "home"),
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.Rooms.Add(room);
            await LogAsync("Room", "Created", normalized, $"Added room '{normalized}'", ct);
            await _db.SaveChangesAsync(ct);
            return room;
        }

        public async Task<bool> DeleteRoomAsync(int roomId, CancellationToken ct = default)
        {
            RoomEntity? room = await _db.Rooms.FirstOrDefaultAsync(r => r.Id == roomId, ct);
            if (room == null)
            {
                return false;
            }

            bool hasDevices = await _db.Devices.AnyAsync(d => d.RoomId == roomId, ct);
            if (hasDevices)
            {
                throw new InvalidOperationException($"Cannot delete room '{room.Name}' while devices are assigned to it.");
            }

            _db.Rooms.Remove(room);
            await LogAsync("Room", "Deleted", room.Name, $"Removed room '{room.Name}'", ct);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        public async Task<int> SetRoomPowerAsync(int roomId, bool isOn, CancellationToken ct = default)
        {
            RoomEntity? room = await _db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roomId, ct);
            if (room == null)
            {
                throw new KeyNotFoundException($"Room #{roomId} was not found.");
            }

            List<DeviceEntity> devices = await _db.Devices.Where(d => d.RoomId == roomId).ToListAsync(ct);
            int affected = 0;
            DateTime now = DateTime.UtcNow;

            foreach (DeviceEntity d in devices)
            {
                if (d.IsOn != isOn)
                {
                    d.IsOn = isOn;
                    d.UpdatedAtUtc = now;
                    affected++;
                }
            }

            await LogAsync("Room", isOn ? "RoomOn" : "RoomOff", room.Name,
                $"Turned {(isOn ? "ON" : "OFF")} {affected} device(s) in {room.Name}", ct);
            await _db.SaveChangesAsync(ct);
            return affected;
        }

        // ==================== Device Types ====================

        public async Task<IReadOnlyList<DeviceTypeEntity>> GetAllDeviceTypesAsync(CancellationToken ct = default)
        {
            return await _db.DeviceTypes
                .AsNoTracking()
                .OrderByDescending(t => t.IsBuiltIn)
                .ThenBy(t => t.TypeName)
                .ToListAsync(ct);
        }

        public async Task<DeviceTypeEntity?> GetDeviceTypeAsync(string typeName, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                return null;
            }

            string normalized = typeName.Trim();
            return await _db.DeviceTypes
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.TypeName == normalized, ct);
        }

        public async Task<DeviceTypeEntity> AddDeviceTypeAsync(
            string typeName,
            string settingName,
            int minValue,
            int maxValue,
            string unit,
            string icon,
            string accentColor,
            int powerWatts = 50,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                throw new ArgumentException("Device type name cannot be empty.", nameof(typeName));
            }

            if (string.IsNullOrWhiteSpace(settingName))
            {
                throw new ArgumentException("Setting name cannot be empty.", nameof(settingName));
            }

            if (minValue >= maxValue)
            {
                throw new ArgumentException("Minimum value must be less than maximum value.");
            }

            if (powerWatts < 0 || powerWatts > 20000)
            {
                throw new ArgumentException("Power wattage must be between 0 and 20,000 W.", nameof(powerWatts));
            }

            string normalizedType = typeName.Trim();
            if (normalizedType.Length > 50)
            {
                throw new ArgumentException("Device type name must be 50 characters or fewer.", nameof(typeName));
            }

            string normalizedSetting = settingName.Trim();
            if (normalizedSetting.Length > 50)
            {
                throw new ArgumentException("Setting name must be 50 characters or fewer.", nameof(settingName));
            }

            string normalizedUnit = (unit ?? string.Empty).Trim();
            if (normalizedUnit.Length > 16)
            {
                throw new ArgumentException("Unit must be 16 characters or fewer.", nameof(unit));
            }

            if (await _db.DeviceTypes.AnyAsync(t => t.TypeName == normalizedType, ct))
            {
                throw new InvalidOperationException($"Device type '{normalizedType}' already exists.");
            }

            var entity = new DeviceTypeEntity
            {
                TypeName = normalizedType,
                SettingName = normalizedSetting,
                MinValue = minValue,
                MaxValue = maxValue,
                Unit = normalizedUnit,
                Icon = NormalizeIcon(icon, "sliders"),
                AccentColor = NormalizeColor(accentColor, "#D95338"),
                PowerWatts = powerWatts,
                IsBuiltIn = false,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.DeviceTypes.Add(entity);
            await LogAsync("DeviceType", "Created", normalizedType,
                $"Custom type '{normalizedType}' ({normalizedSetting} {minValue}-{maxValue}{normalizedUnit}, {powerWatts}W)", ct);
            await _db.SaveChangesAsync(ct);

            return entity;
        }

        public async Task<bool> DeleteDeviceTypeAsync(string typeName, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                return false;
            }

            string normalized = typeName.Trim();
            DeviceTypeEntity? entity = await _db.DeviceTypes
                .FirstOrDefaultAsync(t => t.TypeName == normalized, ct);

            if (entity == null)
            {
                return false;
            }

            if (entity.IsBuiltIn)
            {
                throw new ArgumentException($"Built-in device type '{entity.TypeName}' cannot be deleted.");
            }

            bool inUse = await _db.Devices.AnyAsync(d => d.DeviceType == entity.TypeName, ct);
            if (inUse)
            {
                throw new InvalidOperationException(
                    $"Cannot delete device type '{entity.TypeName}' while devices of this type still exist.");
            }

            _db.DeviceTypes.Remove(entity);
            await LogAsync("DeviceType", "Deleted", entity.TypeName, $"Deleted custom type '{entity.TypeName}'", ct);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        // ==================== Devices ====================

        public async Task<IReadOnlyList<DeviceView>> GetAllDeviceViewsAsync(CancellationToken ct = default)
        {
            Dictionary<string, DeviceTypeEntity> typeMap = await GetTypeMapAsync(ct);

            List<DeviceEntity> entities = await _db.Devices
                .AsNoTracking()
                .Include(d => d.Room)
                .OrderBy(d => d.Name)
                .ToListAsync(ct);

            var result = new List<DeviceView>(entities.Count);
            foreach (DeviceEntity entity in entities)
            {
                typeMap.TryGetValue(entity.DeviceType, out DeviceTypeEntity? typeDef);
                IDevice domain = entity.ToDomain(typeDef);
                result.Add(DeviceView.From(domain, entity, typeDef?.PowerWatts ?? 50));
            }

            return result;
        }

        public async Task<DeviceView?> GetDeviceViewAsync(string name, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string normalized = name.Trim();
            DeviceEntity? entity = await _db.Devices
                .AsNoTracking()
                .Include(d => d.Room)
                .FirstOrDefaultAsync(d => d.Name == normalized, ct);

            if (entity == null)
            {
                return null;
            }

            DeviceTypeEntity? typeDef = await GetDeviceTypeAsync(entity.DeviceType, ct);
            return DeviceView.From(entity.ToDomain(typeDef), entity, typeDef?.PowerWatts ?? 50);
        }

        public async Task<IReadOnlyList<IDevice>> GetAllDevicesAsync(CancellationToken ct = default)
        {
            Dictionary<string, DeviceTypeEntity> typeMap = await GetTypeMapAsync(ct);
            List<DeviceEntity> entities = await _db.Devices
                .AsNoTracking()
                .OrderBy(d => d.Name)
                .ToListAsync(ct);

            var result = new List<IDevice>(entities.Count);
            foreach (DeviceEntity entity in entities)
            {
                typeMap.TryGetValue(entity.DeviceType, out DeviceTypeEntity? typeDef);
                result.Add(entity.ToDomain(typeDef));
            }
            return result;
        }

        public async Task<IDevice?> GetDeviceAsync(string name, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string normalized = name.Trim();
            DeviceEntity? entity = await _db.Devices
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Name == normalized, ct);

            if (entity == null)
            {
                return null;
            }

            DeviceTypeEntity? typeDef = await GetDeviceTypeAsync(entity.DeviceType, ct);
            return entity.ToDomain(typeDef);
        }

        public async Task<DeviceView> AddDeviceAsync(
            string name,
            string deviceType,
            int initialSetting,
            int? roomId = null,
            CancellationToken ct = default)
        {
            DeviceTypeEntity? typeDef = await GetDeviceTypeAsync(deviceType, ct);
            if (typeDef == null)
            {
                IReadOnlyList<DeviceTypeEntity> allTypes = await GetAllDeviceTypesAsync(ct);
                string supported = string.Join(", ", allTypes.Select(t => t.TypeName));
                throw new ArgumentException(
                    $"Unsupported device type '{deviceType?.Trim()}'. Supported types: {supported}.",
                    nameof(deviceType));
            }

            IDevice device = typeDef.CreateDevice(name, initialSetting);

            if (await _db.Devices.AnyAsync(d => d.Name == device.Name, ct))
            {
                throw new InvalidOperationException($"A device named '{device.Name}' already exists.");
            }

            RoomEntity? room = null;
            if (roomId.HasValue)
            {
                room = await _db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roomId.Value, ct);
                if (room == null)
                {
                    throw new ArgumentException($"Room #{roomId.Value} does not exist.", nameof(roomId));
                }
            }
            else
            {
                room = await _db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Name == "Living Room", ct);
            }

            DateTime now = DateTime.UtcNow;
            var entity = new DeviceEntity
            {
                Name = device.Name,
                DeviceType = device.DeviceType,
                IsOn = device.IsOn,
                SettingValue = device.SettingValue,
                RoomId = room?.Id,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            _db.Devices.Add(entity);
            await LogAsync("Device", "Added", device.Name,
                $"Added {device.DeviceType} '{device.Name}' ({device.SettingValue}{device.SettingUnit}) in {room?.Name ?? "Unassigned"}", ct);
            await _db.SaveChangesAsync(ct);

            return DeviceView.From(device, entity, typeDef.PowerWatts, room?.Name);
        }

        public async Task<DeviceView?> UpdateSettingAsync(
            string name,
            int newValue,
            CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return null;
            }

            DeviceTypeEntity? typeDef = await GetDeviceTypeAsync(entity.DeviceType, ct);
            IDevice device = entity.ToDomain(typeDef);
            int previous = device.SettingValue;
            device.UpdateSetting(newValue);

            entity.SettingValue = device.SettingValue;
            entity.UpdatedAtUtc = DateTime.UtcNow;

            if (previous != device.SettingValue)
            {
                await LogAsync("Device", "SettingChanged", device.Name,
                    $"{device.SettingName}: {previous}{device.SettingUnit} -> {device.SettingValue}{device.SettingUnit}", ct);
            }

            await _db.SaveChangesAsync(ct);
            return DeviceView.From(device, entity, typeDef?.PowerWatts ?? 50);
        }

        public async Task<DeviceView?> UpdateDeviceRoomAsync(string name, int? roomId, CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return null;
            }

            RoomEntity? room = null;
            if (roomId.HasValue)
            {
                room = await _db.Rooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roomId.Value, ct);
                if (room == null)
                {
                    throw new ArgumentException($"Room #{roomId.Value} does not exist.", nameof(roomId));
                }
            }

            entity.RoomId = room?.Id;
            entity.UpdatedAtUtc = DateTime.UtcNow;

            await LogAsync("Device", "MovedRoom", entity.Name, $"Moved '{entity.Name}' to {room?.Name ?? "Unassigned"}", ct);
            await _db.SaveChangesAsync(ct);

            DeviceTypeEntity? typeDef = await GetDeviceTypeAsync(entity.DeviceType, ct);
            return DeviceView.From(entity.ToDomain(typeDef), entity, typeDef?.PowerWatts ?? 50, room?.Name ?? "Unassigned");
        }

        public async Task<DeviceView?> TogglePowerAsync(string name, CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return null;
            }

            DeviceTypeEntity? typeDef = await GetDeviceTypeAsync(entity.DeviceType, ct);
            IDevice device = entity.ToDomain(typeDef);
            device.TogglePower();

            entity.IsOn = device.IsOn;
            entity.UpdatedAtUtc = DateTime.UtcNow;

            await LogAsync("Device", device.IsOn ? "TurnedOn" : "TurnedOff", device.Name,
                $"Power switched {(device.IsOn ? "ON" : "OFF")}", ct);
            await _db.SaveChangesAsync(ct);

            return DeviceView.From(device, entity, typeDef?.PowerWatts ?? 50);
        }

        public async Task<DeviceView?> SetPowerAsync(string name, bool isOn, CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return null;
            }

            DeviceTypeEntity? typeDef = await GetDeviceTypeAsync(entity.DeviceType, ct);
            IDevice device = entity.ToDomain(typeDef);
            bool changed = device.IsOn != isOn;
            device.SetPower(isOn);

            entity.IsOn = device.IsOn;
            entity.UpdatedAtUtc = DateTime.UtcNow;

            if (changed)
            {
                await LogAsync("Device", isOn ? "TurnedOn" : "TurnedOff", device.Name,
                    $"Power set to {(isOn ? "ON" : "OFF")}", ct);
            }

            await _db.SaveChangesAsync(ct);
            return DeviceView.From(device, entity, typeDef?.PowerWatts ?? 50);
        }

        public async Task<int> SetAllPowerAsync(bool isOn, CancellationToken ct = default)
        {
            List<DeviceEntity> devices = await _db.Devices.ToListAsync(ct);
            int affected = 0;
            DateTime now = DateTime.UtcNow;

            foreach (DeviceEntity d in devices)
            {
                if (d.IsOn != isOn)
                {
                    d.IsOn = isOn;
                    d.UpdatedAtUtc = now;
                    affected++;
                }
            }

            if (affected > 0)
            {
                await LogAsync("System", isOn ? "AllOn" : "AllOff", "All Devices",
                    $"Switched {(isOn ? "ON" : "OFF")} {affected} device(s)", ct);
                await _db.SaveChangesAsync(ct);
            }

            return affected;
        }

        public async Task<bool> DeleteDeviceAsync(string name, CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return false;
            }

            _db.Devices.Remove(entity);
            await LogAsync("Device", "Removed", entity.Name, $"Removed {entity.DeviceType} '{entity.Name}'", ct);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        // ==================== Scenes ====================

        public async Task<IReadOnlyList<SceneEntity>> GetAllScenesAsync(CancellationToken ct = default)
        {
            return await _db.Scenes
                .AsNoTracking()
                .Include(s => s.Actions)
                .OrderByDescending(s => s.IsBuiltIn)
                .ThenBy(s => s.Name)
                .ToListAsync(ct);
        }

        public async Task<SceneExecutionResult?> ExecuteSceneAsync(int sceneId, CancellationToken ct = default)
        {
            SceneEntity? scene = await _db.Scenes
                .AsNoTracking()
                .Include(s => s.Actions)
                .FirstOrDefaultAsync(s => s.Id == sceneId, ct);

            return scene == null ? null : await ExecuteSceneCoreAsync(scene, ct);
        }

        public async Task<SceneExecutionResult?> ExecuteSceneByNameAsync(string name, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string normalized = name.Trim();
            SceneEntity? scene = await _db.Scenes
                .AsNoTracking()
                .Include(s => s.Actions)
                .FirstOrDefaultAsync(s => s.Name == normalized, ct);

            return scene == null ? null : await ExecuteSceneCoreAsync(scene, ct);
        }

        private async Task<SceneExecutionResult> ExecuteSceneCoreAsync(SceneEntity scene, CancellationToken ct)
        {
            Dictionary<string, DeviceTypeEntity> typeMap = await GetTypeMapAsync(ct);
            List<DeviceEntity> devices = await _db.Devices.ToListAsync(ct);
            var touched = new HashSet<int>();
            DateTime now = DateTime.UtcNow;

            foreach (SceneActionEntity action in scene.Actions)
            {
                IEnumerable<DeviceEntity> targets;
                if (!string.IsNullOrWhiteSpace(action.TargetDeviceName))
                {
                    targets = devices.Where(d => string.Equals(d.Name, action.TargetDeviceName, StringComparison.OrdinalIgnoreCase));
                }
                else if (action.TargetDeviceType == "*")
                {
                    targets = devices;
                }
                else if (!string.IsNullOrWhiteSpace(action.TargetDeviceType))
                {
                    targets = devices.Where(d => string.Equals(d.DeviceType, action.TargetDeviceType, StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    continue;
                }

                foreach (DeviceEntity entity in targets)
                {
                    typeMap.TryGetValue(entity.DeviceType, out DeviceTypeEntity? typeDef);
                    IDevice domain = entity.ToDomain(typeDef);

                    if (action.SetPower.HasValue)
                    {
                        domain.SetPower(action.SetPower.Value);
                        entity.IsOn = domain.IsOn;
                    }

                    if (action.SetSettingValue.HasValue)
                    {
                        int clamped = Math.Min(domain.MaxSetting, Math.Max(domain.MinSetting, action.SetSettingValue.Value));
                        domain.UpdateSetting(clamped);
                        entity.SettingValue = domain.SettingValue;
                    }

                    entity.UpdatedAtUtc = now;
                    touched.Add(entity.Id);
                }
            }

            await LogAsync("Scene", "Executed", scene.Name,
                $"Activated scene '{scene.Name}' across {touched.Count} device(s)", ct);
            await _db.SaveChangesAsync(ct);

            return new SceneExecutionResult
            {
                SceneName = scene.Name,
                AffectedDevices = touched.Count
            };
        }

        public async Task<SceneEntity> SaveCurrentStateAsSceneAsync(
            string name,
            string description,
            string icon = "sparkles",
            string accentColor = "#D95338",
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Scene name cannot be empty.", nameof(name));
            }

            string normalized = name.Trim();
            if (await _db.Scenes.AnyAsync(s => s.Name == normalized, ct))
            {
                throw new InvalidOperationException($"Scene '{normalized}' already exists.");
            }

            List<DeviceEntity> devices = await _db.Devices.AsNoTracking().ToListAsync(ct);
            if (devices.Count == 0)
            {
                throw new InvalidOperationException("Add at least one device before saving a snapshot scene.");
            }

            var scene = new SceneEntity
            {
                Name = normalized,
                Description = string.IsNullOrWhiteSpace(description)
                    ? $"Snapshot of {devices.Count} device(s)"
                    : description.Trim(),
                Icon = NormalizeIcon(icon, "sparkles"),
                AccentColor = NormalizeColor(accentColor, "#D95338"),
                IsBuiltIn = false,
                CreatedAtUtc = DateTime.UtcNow,
                Actions = devices.Select(d => new SceneActionEntity
                {
                    TargetDeviceName = d.Name,
                    SetPower = d.IsOn,
                    SetSettingValue = d.SettingValue
                }).ToList()
            };

            _db.Scenes.Add(scene);
            await LogAsync("Scene", "Created", normalized,
                $"Saved current home state ({devices.Count} devices) as scene '{normalized}'", ct);
            await _db.SaveChangesAsync(ct);
            return scene;
        }

        public async Task<bool> DeleteSceneAsync(int sceneId, CancellationToken ct = default)
        {
            SceneEntity? scene = await _db.Scenes.FirstOrDefaultAsync(s => s.Id == sceneId, ct);
            if (scene == null)
            {
                return false;
            }

            if (scene.IsBuiltIn)
            {
                throw new ArgumentException($"Built-in scene '{scene.Name}' cannot be deleted.");
            }

            _db.Scenes.Remove(scene);
            await LogAsync("Scene", "Deleted", scene.Name, $"Deleted custom scene '{scene.Name}'", ct);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        // ==================== Energy Telemetry & Fast Bootstrap ====================

        public async Task<EnergySummary> GetEnergySummaryAsync(CancellationToken ct = default)
        {
            IReadOnlyList<DeviceView> views = await GetAllDeviceViewsAsync(ct);
            return EnergySummary.FromDeviceViews(views);
        }

        public async Task<BootstrapPayload> GetBootstrapDataAsync(int activityTake = 40, CancellationToken ct = default)
        {
            IReadOnlyList<RoomEntity> rooms = await GetAllRoomsAsync(ct);
            IReadOnlyList<DeviceTypeEntity> types = await GetAllDeviceTypesAsync(ct);
            var typeMap = types.ToDictionary(t => t.TypeName, StringComparer.OrdinalIgnoreCase);
            var roomMap = rooms.ToDictionary(r => r.Id);

            // Single clean query for devices without redundant JOIN or re-fetching DeviceTypes
            List<DeviceEntity> rawDevices = await _db.Devices
                .AsNoTracking()
                .OrderBy(d => d.Name)
                .ToListAsync(ct);

            var deviceViews = new List<DeviceView>(rawDevices.Count);
            foreach (DeviceEntity entity in rawDevices)
            {
                typeMap.TryGetValue(entity.DeviceType, out DeviceTypeEntity? typeDef);
                if (entity.RoomId.HasValue && roomMap.TryGetValue(entity.RoomId.Value, out RoomEntity? room))
                {
                    entity.Room = room;
                }
                IDevice domain = entity.ToDomain(typeDef);
                deviceViews.Add(DeviceView.From(domain, entity, typeDef?.PowerWatts ?? 50));
            }

            // Compute EnergySummary in memory (0 extra SQL queries!)
            EnergySummary energy = EnergySummary.FromDeviceViews(deviceViews);
            IReadOnlyList<SceneEntity> scenes = await GetAllScenesAsync(ct);
            IReadOnlyList<ActivityLogEntity> activity = await GetRecentActivityAsync(activityTake, ct);
            IReadOnlyList<AutomationEntity> automations = await GetAllAutomationsAsync(ct);

            return new BootstrapPayload
            {
                Rooms = rooms,
                DeviceTypes = types,
                Devices = deviceViews,
                Scenes = scenes,
                Energy = energy,
                Activity = activity,
                Automations = automations
            };
        }

        // ==================== Activity Logs ====================

        public async Task<IReadOnlyList<ActivityLogEntity>> GetRecentActivityAsync(int take = 40, CancellationToken ct = default)
        {
            int clamped = Math.Min(200, Math.Max(1, take));
            return await _db.ActivityLogs
                .AsNoTracking()
                .OrderByDescending(l => l.TimestampUtc)
                .ThenByDescending(l => l.Id)
                .Take(clamped)
                .ToListAsync(ct);
        }

        public async Task ClearActivityAsync(CancellationToken ct = default)
        {
            await _db.Database.ExecuteSqlRawAsync("DELETE FROM ActivityLogs;", ct);
        }

        // ==================== Automations ====================

        public async Task<IReadOnlyList<AutomationEntity>> GetAllAutomationsAsync(CancellationToken ct = default)
        {
            return await _db.Automations
                .AsNoTracking()
                .OrderByDescending(a => a.IsEnabled)
                .ThenByDescending(a => a.CreatedAtUtc)
                .ToListAsync(ct);
        }

        public async Task<AutomationEntity> AddAutomationAsync(
            string name,
            string triggerType,
            string? timeOfDay,
            int? delayMinutes,
            string actionType,
            string targetName,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Automation name cannot be empty.", nameof(name));
            }

            string normTrigger = (triggerType ?? string.Empty).Trim();
            string normAction = (actionType ?? string.Empty).Trim();
            string normTarget = (targetName ?? string.Empty).Trim();

            if (normAction != "RunScene" && normAction != "DeviceOn" && normAction != "DeviceOff" && normAction != "AllOff")
            {
                throw new ArgumentException("ActionType must be RunScene, DeviceOn, DeviceOff, or AllOff.", nameof(actionType));
            }

            if (normAction != "AllOff" && string.IsNullOrWhiteSpace(normTarget))
            {
                throw new ArgumentException("Target name is required for this automation action.", nameof(targetName));
            }

            DateTime now = DateTime.UtcNow;
            DateTime? runAtUtc = null;
            string? formattedTime = null;

            if (string.Equals(normTrigger, "DailyTime", StringComparison.OrdinalIgnoreCase))
            {
                normTrigger = "DailyTime";
                if (string.IsNullOrWhiteSpace(timeOfDay) || !TimeOfDayRegex.IsMatch(timeOfDay.Trim()))
                {
                    throw new ArgumentException("TimeOfDay must be in 24-hour HH:mm format (e.g. 23:00).", nameof(timeOfDay));
                }
                formattedTime = timeOfDay.Trim();
            }
            else if (string.Equals(normTrigger, "Countdown", StringComparison.OrdinalIgnoreCase))
            {
                normTrigger = "Countdown";
                if (!delayMinutes.HasValue || delayMinutes.Value < 1 || delayMinutes.Value > 1440)
                {
                    throw new ArgumentException("DelayMinutes must be between 1 and 1440 minutes.", nameof(delayMinutes));
                }
                runAtUtc = now.AddMinutes(delayMinutes.Value);
            }
            else
            {
                throw new ArgumentException("TriggerType must be DailyTime or Countdown.", nameof(triggerType));
            }

            var entity = new AutomationEntity
            {
                Name = name.Trim(),
                TriggerType = normTrigger,
                TimeOfDay = formattedTime,
                RunAtUtc = runAtUtc,
                ActionType = normAction,
                TargetName = normAction == "AllOff" ? "All Devices" : normTarget,
                IsEnabled = true,
                CreatedAtUtc = now
            };

            _db.Automations.Add(entity);
            string whenText = normTrigger == "DailyTime" ? $"daily at {formattedTime}" : $"in {delayMinutes} min";
            await LogAsync("Automation", "Created", entity.Name,
                $"Scheduled '{entity.Name}' ({normAction} -> {entity.TargetName}, {whenText})", ct);
            await _db.SaveChangesAsync(ct);
            return entity;
        }

        public async Task<AutomationEntity?> ToggleAutomationAsync(int id, CancellationToken ct = default)
        {
            AutomationEntity? entity = await _db.Automations.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (entity == null)
            {
                return null;
            }

            entity.IsEnabled = !entity.IsEnabled;
            await _db.SaveChangesAsync(ct);
            return entity;
        }

        public async Task<bool> DeleteAutomationAsync(int id, CancellationToken ct = default)
        {
            AutomationEntity? entity = await _db.Automations.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (entity == null)
            {
                return false;
            }

            _db.Automations.Remove(entity);
            await LogAsync("Automation", "Deleted", entity.Name, $"Removed automation '{entity.Name}'", ct);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        public async Task<int> EvaluateDueAutomationsAsync(DateTime utcNow, CancellationToken ct = default)
        {
            List<AutomationEntity> enabled = await _db.Automations
                .Where(a => a.IsEnabled)
                .ToListAsync(ct);

            if (enabled.Count == 0)
            {
                return 0;
            }

            DateTime localNow = utcNow.ToLocalTime();
            string currentHm = localNow.ToString("HH:mm", CultureInfo.InvariantCulture);
            int fired = 0;

            foreach (AutomationEntity rule in enabled)
            {
                bool shouldFire = false;

                if (rule.TriggerType == "Countdown" && rule.RunAtUtc.HasValue && utcNow >= rule.RunAtUtc.Value)
                {
                    shouldFire = true;
                    rule.IsEnabled = false; // one-shot countdown
                }
                else if (rule.TriggerType == "DailyTime" && rule.TimeOfDay == currentHm)
                {
                    bool alreadyFiredThisMinute = rule.LastTriggeredUtc.HasValue &&
                        (utcNow - rule.LastTriggeredUtc.Value).TotalSeconds < 65;
                    if (!alreadyFiredThisMinute)
                    {
                        shouldFire = true;
                    }
                }

                if (!shouldFire)
                {
                    continue;
                }

                rule.LastTriggeredUtc = utcNow;
                fired++;

                switch (rule.ActionType)
                {
                    case "RunScene":
                        await ExecuteSceneByNameAsync(rule.TargetName, ct);
                        break;
                    case "DeviceOn":
                        await SetPowerAsync(rule.TargetName, true, ct);
                        break;
                    case "DeviceOff":
                        await SetPowerAsync(rule.TargetName, false, ct);
                        break;
                    case "AllOff":
                        await SetAllPowerAsync(false, ct);
                        break;
                }

                await LogAsync("Automation", "Triggered", rule.Name,
                    $"Executed '{rule.Name}' ({rule.ActionType} -> {rule.TargetName})", ct);
            }

            if (fired > 0)
            {
                await _db.SaveChangesAsync(ct);
            }

            return fired;
        }

        // ==================== Snapshot Export ====================

        public async Task<HomeExportSnapshot> ExportSnapshotAsync(CancellationToken ct = default)
        {
            return new HomeExportSnapshot
            {
                ExportedAtUtc = DateTime.UtcNow,
                Rooms = await GetAllRoomsAsync(ct),
                DeviceTypes = await GetAllDeviceTypesAsync(ct),
                Devices = await GetAllDeviceViewsAsync(ct),
                Scenes = await GetAllScenesAsync(ct),
                Automations = await GetAllAutomationsAsync(ct)
            };
        }

        public async Task<(int RoomsAdded, int TypesAdded, int DevicesAdded)> ImportSnapshotAsync(
            HomeExportSnapshot snapshot,
            CancellationToken ct = default)
        {
            if (snapshot == null)
            {
                throw new ArgumentException("Backup snapshot cannot be empty.", nameof(snapshot));
            }

            int roomsAdded = 0;
            int typesAdded = 0;
            int devicesAdded = 0;

            if (snapshot.Rooms != null)
            {
                foreach (RoomEntity r in snapshot.Rooms)
                {
                    if (string.IsNullOrWhiteSpace(r.Name)) continue;
                    bool exists = await _db.Rooms.AnyAsync(x => x.Name == r.Name.Trim(), ct);
                    if (!exists)
                    {
                        await AddRoomAsync(r.Name, r.Icon, ct);
                        roomsAdded++;
                    }
                }
            }

            if (snapshot.DeviceTypes != null)
            {
                foreach (DeviceTypeEntity t in snapshot.DeviceTypes.Where(x => !x.IsBuiltIn))
                {
                    if (string.IsNullOrWhiteSpace(t.TypeName)) continue;
                    bool exists = await _db.DeviceTypes.AnyAsync(x => x.TypeName == t.TypeName.Trim(), ct);
                    if (!exists)
                    {
                        await AddDeviceTypeAsync(t.TypeName, t.SettingName, t.MinValue, t.MaxValue, t.Unit, t.Icon, t.AccentColor, t.PowerWatts, ct);
                        typesAdded++;
                    }
                }
            }

            var roomLookup = (await GetAllRoomsAsync(ct))
                .ToDictionary(r => r.Name, r => r.Id, StringComparer.OrdinalIgnoreCase);

            if (snapshot.Devices != null)
            {
                foreach (DeviceView d in snapshot.Devices)
                {
                    if (string.IsNullOrWhiteSpace(d.Name)) continue;
                    bool exists = await _db.Devices.AnyAsync(x => x.Name == d.Name.Trim(), ct);
                    if (!exists)
                    {
                        int? targetRoomId = !string.IsNullOrWhiteSpace(d.RoomName) && roomLookup.TryGetValue(d.RoomName, out int rid)
                            ? rid
                            : (int?)null;

                        await AddDeviceAsync(d.Name, d.DeviceType, d.SettingValue, targetRoomId, ct);
                        if (d.IsOn)
                        {
                            await SetPowerAsync(d.Name, true, ct);
                        }
                        devicesAdded++;
                    }
                }
            }

            await LogAsync("System", "Imported", "Backup",
                $"Imported {roomsAdded} room(s), {typesAdded} custom type(s), {devicesAdded} device(s)", ct);
            await _db.SaveChangesAsync(ct);

            return (roomsAdded, typesAdded, devicesAdded);
        }

        // ==================== Helpers ====================

        private async Task<Dictionary<string, DeviceTypeEntity>> GetTypeMapAsync(CancellationToken ct)
        {
            List<DeviceTypeEntity> types = await _db.DeviceTypes.AsNoTracking().ToListAsync(ct);
            return types.ToDictionary(t => t.TypeName, StringComparer.OrdinalIgnoreCase);
        }

        private async Task<DeviceEntity?> FindTrackedEntityAsync(string name, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string normalized = name.Trim();
            return await _db.Devices
                .Include(d => d.Room)
                .FirstOrDefaultAsync(d => d.Name == normalized, ct);
        }

        public async Task<int> PruneOldActivityLogsAsync(CancellationToken ct = default)
        {
            int count = await _db.ActivityLogs.CountAsync(ct);
            if (count <= MaxActivityLogRows)
            {
                return 0;
            }

            List<ActivityLogEntity> stale = await _db.ActivityLogs
                .OrderByDescending(l => l.TimestampUtc)
                .ThenByDescending(l => l.Id)
                .Skip(MaxActivityLogRows)
                .ToListAsync(ct);

            _db.ActivityLogs.RemoveRange(stale);
            await _db.SaveChangesAsync(ct);
            return stale.Count;
        }

        private Task LogAsync(string category, string action, string targetName, string details, CancellationToken ct)
        {
            _db.ActivityLogs.Add(new ActivityLogEntity
            {
                Category = category,
                Action = action,
                TargetName = targetName,
                Details = details,
                TimestampUtc = DateTime.UtcNow
            });
            return Task.CompletedTask;
        }

        private static string NormalizeIcon(string? icon, string fallback)
        {
            return string.IsNullOrWhiteSpace(icon) || !AllowedIcons.Contains(icon.Trim())
                ? fallback
                : icon.Trim().ToLowerInvariant();
        }

        private static string NormalizeColor(string? color, string fallback)
        {
            return !string.IsNullOrWhiteSpace(color) && HexColorRegex.IsMatch(color.Trim())
                ? color.Trim().ToUpperInvariant()
                : fallback;
        }
    }
}
