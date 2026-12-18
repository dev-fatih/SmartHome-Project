using System;
using System.Collections.Generic;
using SmartHome.Core.Data;
using SmartHome.Core.Devices;

namespace SmartHome.Core.Services
{
    public sealed class DeviceView
    {
        public string Name { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public bool IsOn { get; set; }
        public string SettingName { get; set; } = string.Empty;
        public int SettingValue { get; set; }
        public int MinSetting { get; set; }
        public int MaxSetting { get; set; }
        public string SettingUnit { get; set; } = string.Empty;
        public int? RoomId { get; set; }
        public string RoomName { get; set; } = "Unassigned";
        public int RatedWatts { get; set; }
        public int LiveWatts { get; set; }

        public static DeviceView From(IDevice device, DeviceEntity entity, int ratedWatts, string? roomNameOverride = null)
        {
            return new DeviceView
            {
                Name = device.Name,
                DeviceType = device.DeviceType,
                IsOn = device.IsOn,
                SettingName = device.SettingName,
                SettingValue = device.SettingValue,
                MinSetting = device.MinSetting,
                MaxSetting = device.MaxSetting,
                SettingUnit = device.SettingUnit,
                RoomId = entity.RoomId,
                RoomName = roomNameOverride ?? entity.Room?.Name ?? "Unassigned",
                RatedWatts = ratedWatts,
                LiveWatts = ComputeLiveWatts(device, ratedWatts)
            };
        }

        public static int ComputeLiveWatts(IDevice device, int ratedWatts)
        {
            if (!device.IsOn || ratedWatts <= 0)
            {
                return 0;
            }

            double range = Math.Max(1, device.MaxSetting - device.MinSetting);
            double pct = (device.SettingValue - device.MinSetting) / range;

            switch (device.DeviceType)
            {
                case "AC":
                    // Lower temperature requires more compressor work (60% to 100% of rated watts)
                    return (int)Math.Round(ratedWatts * (0.60 + (1.0 - pct) * 0.40));
                case "SmartLight":
                    // Scales with brightness (20% base + 80% dimming curve)
                    return (int)Math.Round(ratedWatts * (0.20 + pct * 0.80));
                case "TV":
                    // Base display draw + slight audio scaling
                    return (int)Math.Round(ratedWatts * (0.80 + pct * 0.20));
                default:
                    return ratedWatts;
            }
        }
    }

    public sealed class RoomEnergyBreakdown
    {
        public int? RoomId { get; set; }
        public string RoomName { get; set; } = string.Empty;
        public int ActiveDevices { get; set; }
        public int TotalDevices { get; set; }
        public int LiveWatts { get; set; }
    }

    public sealed class EnergySummary
    {
        private const double UsdPerKwh = 0.16;

        public int TotalLiveWatts { get; set; }
        public double KilowattsNow { get; set; }
        public double EstimatedHourlyCostUsd { get; set; }
        public double EstimatedDailyKwh { get; set; }
        public int ActiveDeviceCount { get; set; }
        public int TotalDeviceCount { get; set; }
        public List<RoomEnergyBreakdown> ByRoom { get; set; } = new List<RoomEnergyBreakdown>();

        public static EnergySummary FromDeviceViews(IReadOnlyList<DeviceView> views)
        {
            int totalWatts = 0;
            int activeCount = 0;
            var roomMap = new Dictionary<string, RoomEnergyBreakdown>(StringComparer.OrdinalIgnoreCase);

            foreach (DeviceView v in views)
            {
                totalWatts += v.LiveWatts;
                if (v.IsOn) activeCount++;

                string key = $"{v.RoomId?.ToString() ?? "none"}:{v.RoomName}";
                if (!roomMap.TryGetValue(key, out RoomEnergyBreakdown? b))
                {
                    b = new RoomEnergyBreakdown
                    {
                        RoomId = v.RoomId,
                        RoomName = v.RoomName
                    };
                    roomMap[key] = b;
                }

                b.TotalDevices++;
                if (v.IsOn) b.ActiveDevices++;
                b.LiveWatts += v.LiveWatts;
            }

            double kw = totalWatts / 1000.0;
            var byRoom = new List<RoomEnergyBreakdown>(roomMap.Values);
            byRoom.Sort((a, b) =>
            {
                int cmp = b.LiveWatts.CompareTo(a.LiveWatts);
                return cmp != 0 ? cmp : string.Compare(a.RoomName, b.RoomName, StringComparison.OrdinalIgnoreCase);
            });

            return new EnergySummary
            {
                TotalLiveWatts = totalWatts,
                KilowattsNow = Math.Round(kw, 3),
                EstimatedHourlyCostUsd = Math.Round(kw * UsdPerKwh, 4),
                EstimatedDailyKwh = Math.Round(kw * 8.0, 2),
                ActiveDeviceCount = activeCount,
                TotalDeviceCount = views.Count,
                ByRoom = byRoom
            };
        }
    }

    public sealed class BootstrapPayload
    {
        public IReadOnlyList<RoomEntity> Rooms { get; set; } = Array.Empty<RoomEntity>();
        public IReadOnlyList<DeviceTypeEntity> DeviceTypes { get; set; } = Array.Empty<DeviceTypeEntity>();
        public IReadOnlyList<DeviceView> Devices { get; set; } = Array.Empty<DeviceView>();
        public IReadOnlyList<SceneEntity> Scenes { get; set; } = Array.Empty<SceneEntity>();
        public EnergySummary Energy { get; set; } = new EnergySummary();
        public IReadOnlyList<ActivityLogEntity> Activity { get; set; } = Array.Empty<ActivityLogEntity>();
        public IReadOnlyList<AutomationEntity> Automations { get; set; } = Array.Empty<AutomationEntity>();
    }

    public sealed class SceneExecutionResult
    {
        public string SceneName { get; set; } = string.Empty;
        public int AffectedDevices { get; set; }
    }

    public sealed class HomeExportSnapshot
    {
        public DateTime ExportedAtUtc { get; set; }
        public IReadOnlyList<RoomEntity> Rooms { get; set; } = Array.Empty<RoomEntity>();
        public IReadOnlyList<DeviceTypeEntity> DeviceTypes { get; set; } = Array.Empty<DeviceTypeEntity>();
        public IReadOnlyList<DeviceView> Devices { get; set; } = Array.Empty<DeviceView>();
        public IReadOnlyList<SceneEntity> Scenes { get; set; } = Array.Empty<SceneEntity>();
        public IReadOnlyList<AutomationEntity> Automations { get; set; } = Array.Empty<AutomationEntity>();
    }
}
