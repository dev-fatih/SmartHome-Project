using System;

namespace SmartHome.Core.Devices
{
    public abstract class SmartDevice : IDevice
    {
        private int _settingValue;

        public string Name { get; }
        public string DeviceType => GetType().Name;
        public bool IsOn { get; private set; }

        public abstract string SettingName { get; }
        public abstract int MinSetting { get; }
        public abstract int MaxSetting { get; }
        public abstract string SettingUnit { get; }

        public int SettingValue
        {
            get => _settingValue;
            protected set
            {
                if (value < MinSetting || value > MaxSetting)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        value,
                        $"{SettingName} must be between {MinSetting} and {MaxSetting}{SettingUnit}.");
                }

                _settingValue = value;
            }
        }

        protected SmartDevice(string name, int initialSetting, bool isOn = false)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Device name cannot be empty.", nameof(name));
            }

            Name = name.Trim();
            IsOn = isOn;
            SettingValue = initialSetting;
        }

        public void TogglePower()
        {
            IsOn = !IsOn;
        }

        public void SetPower(bool isOn)
        {
            IsOn = isOn;
        }

        public virtual void UpdateSetting(int value)
        {
            SettingValue = value;
        }

        public string GetStatus()
        {
            return string.Join(Environment.NewLine,
                $"Device Name : {Name}",
                $"Device Type : {DeviceType}",
                $"Status      : {(IsOn ? "ON" : "OFF")}",
                $"{SettingName,-11} : {SettingValue}{SettingUnit}");
        }
    }
}
