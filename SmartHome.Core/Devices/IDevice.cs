namespace SmartHome.Core.Devices
{
    public interface IDevice
    {
        string Name { get; }
        string DeviceType { get; }
        bool IsOn { get; }
        string SettingName { get; }
        int SettingValue { get; }
        int MinSetting { get; }
        int MaxSetting { get; }
        string SettingUnit { get; }

        void TogglePower();
        void SetPower(bool isOn);
        void UpdateSetting(int value);
        string GetStatus();
    }
}
