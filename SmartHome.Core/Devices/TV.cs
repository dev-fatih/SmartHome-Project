namespace SmartHome.Core.Devices
{
    public sealed class TV : SmartDevice
    {
        public const int MinVolume = 0;
        public const int MaxVolume = 100;

        public override string SettingName => "Volume";
        public override int MinSetting => MinVolume;
        public override int MaxSetting => MaxVolume;
        public override string SettingUnit => "%";

        public int Volume
        {
            get => SettingValue;
            set => SettingValue = value;
        }

        public TV(string name, int initialVolume, bool isOn = false)
            : base(name, initialVolume, isOn)
        {
        }
    }
}
