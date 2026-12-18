using System;
using SmartHome.Core.Devices;

namespace SmartHome.Core.Data
{
    public sealed class DeviceEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public bool IsOn { get; set; }
        public int SettingValue { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }

        public IDevice ToDomain()
        {
            return DeviceRegistry.Create(Name, DeviceType, SettingValue, IsOn);
        }
    }
}
