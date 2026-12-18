namespace SmartHome.Core.Devices
{
    public sealed class SmartLight : SmartDevice
    {
        public const int MinBrightness = 0;
        public const int MaxBrightness = 100;

        public override string SettingName => "Brightness";
        public override int MinSetting => MinBrightness;
        public override int MaxSetting => MaxBrightness;
        public override string SettingUnit => "%";

        public int Brightness
        {
            get => SettingValue;
            set => SettingValue = value;
        }

        public SmartLight(string name, int initialBrightness, bool isOn = false)
            : base(name, initialBrightness, isOn)
        {
        }
    }
}
