using SmartHome.Core.Devices;

namespace SmartHome.Api.Contracts
{
    public sealed class DeviceResponse
    {
        public string Name { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public bool IsOn { get; set; }
        public string SettingName { get; set; } = string.Empty;
        public int SettingValue { get; set; }
        public int MinSetting { get; set; }
        public int MaxSetting { get; set; }
        public string SettingUnit { get; set; } = string.Empty;

        public static DeviceResponse FromDomain(IDevice device) => new DeviceResponse
        {
            Name = device.Name,
            DeviceType = device.DeviceType,
            IsOn = device.IsOn,
            SettingName = device.SettingName,
            SettingValue = device.SettingValue,
            MinSetting = device.MinSetting,
            MaxSetting = device.MaxSetting,
            SettingUnit = device.SettingUnit
        };
    }

    public sealed class DeviceTypeResponse
    {
        public string TypeName { get; set; } = string.Empty;
        public string SettingName { get; set; } = string.Empty;
        public int MinValue { get; set; }
        public int MaxValue { get; set; }
        public string Unit { get; set; } = string.Empty;

        public static DeviceTypeResponse FromInfo(DeviceTypeInfo info) => new DeviceTypeResponse
        {
            TypeName = info.TypeName,
            SettingName = info.SettingName,
            MinValue = info.MinValue,
            MaxValue = info.MaxValue,
            Unit = info.Unit
        };
    }

    public sealed class CreateDeviceRequest
    {
        public string Name { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public int InitialSetting { get; set; }
    }

    public sealed class UpdateSettingRequest
    {
        public int Value { get; set; }
    }

    public sealed class SetPowerRequest
    {
        public bool IsOn { get; set; }
    }
}
