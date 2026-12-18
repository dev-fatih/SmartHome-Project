using System;

namespace SmartHome.Core.Devices
{
    public sealed class CustomDevice : SmartDevice
    {
        private readonly string _deviceType;
        private readonly string _settingName;
        private readonly int _minSetting;
        private readonly int _maxSetting;
        private readonly string _settingUnit;

        public override string DeviceType => _deviceType;
        public override string SettingName => _settingName;
        public override int MinSetting => _minSetting;
        public override int MaxSetting => _maxSetting;
        public override string SettingUnit => _settingUnit;

        public CustomDevice(
            string name,
            string deviceType,
            string settingName,
            int minSetting,
            int maxSetting,
            string settingUnit,
            int initialSetting,
            bool isOn = false)
            : base(name)
        {
            if (string.IsNullOrWhiteSpace(deviceType))
            {
                throw new ArgumentException("Device type cannot be empty.", nameof(deviceType));
            }

            if (string.IsNullOrWhiteSpace(settingName))
            {
                throw new ArgumentException("Setting name cannot be empty.", nameof(settingName));
            }

            if (minSetting >= maxSetting)
            {
                throw new ArgumentException("Minimum value must be less than maximum value.");
            }

            _deviceType = deviceType.Trim();
            _settingName = settingName.Trim();
            _minSetting = minSetting;
            _maxSetting = maxSetting;
            _settingUnit = settingUnit?.Trim() ?? string.Empty;

            SetPower(isOn);
            SettingValue = initialSetting;
        }
    }
}
