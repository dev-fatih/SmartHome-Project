using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SmartHome.Core.Data;
using SmartHome.Core.Devices;

namespace SmartHome.Core.Services
{
    public sealed class SmartHomeService
    {
        private readonly SmartHomeDbContext _db;

        public SmartHomeService(SmartHomeDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<IReadOnlyList<IDevice>> GetAllDevicesAsync(CancellationToken ct = default)
        {
            List<DeviceEntity> entities = await _db.Devices
                .AsNoTracking()
                .OrderBy(d => d.Name)
                .ToListAsync(ct);

            return entities.Select(e => e.ToDomain()).ToList();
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

            return entity?.ToDomain();
        }

        public async Task<IDevice> AddDeviceAsync(
            string name,
            string deviceType,
            int initialSetting,
            CancellationToken ct = default)
        {
            // Validates name, supported deviceType, and setting range via domain model.
            IDevice device = DeviceRegistry.Create(name, deviceType, initialSetting);

            bool exists = await _db.Devices.AnyAsync(d => d.Name == device.Name, ct);
            if (exists)
            {
                throw new InvalidOperationException($"A device named '{device.Name}' already exists.");
            }

            DateTime now = DateTime.UtcNow;
            var entity = new DeviceEntity
            {
                Name = device.Name,
                DeviceType = device.DeviceType,
                IsOn = device.IsOn,
                SettingValue = device.SettingValue,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            _db.Devices.Add(entity);
            await _db.SaveChangesAsync(ct);

            return device;
        }

        public async Task<IDevice?> UpdateSettingAsync(
            string name,
            int newValue,
            CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return null;
            }

            IDevice device = entity.ToDomain();
            device.UpdateSetting(newValue);

            entity.SettingValue = device.SettingValue;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            return device;
        }

        public async Task<IDevice?> TogglePowerAsync(string name, CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return null;
            }

            IDevice device = entity.ToDomain();
            device.TogglePower();

            entity.IsOn = device.IsOn;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            return device;
        }

        public async Task<IDevice?> SetPowerAsync(string name, bool isOn, CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return null;
            }

            IDevice device = entity.ToDomain();
            device.SetPower(isOn);

            entity.IsOn = device.IsOn;
            entity.UpdatedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            return device;
        }

        public async Task<bool> DeleteDeviceAsync(string name, CancellationToken ct = default)
        {
            DeviceEntity? entity = await FindTrackedEntityAsync(name, ct);
            if (entity == null)
            {
                return false;
            }

            _db.Devices.Remove(entity);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        private async Task<DeviceEntity?> FindTrackedEntityAsync(string name, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string normalized = name.Trim();
            return await _db.Devices.FirstOrDefaultAsync(d => d.Name == normalized, ct);
        }
    }
}
