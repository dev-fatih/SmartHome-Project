namespace SmartHome.Core.Devices
{
    public sealed class AC : SmartDevice
    {
        public const int MinTemperature = 16;
        public const int MaxTemperature = 30;

        public override string SettingName => "Temperature";
        public override int MinSetting => MinTemperature;
        public override int MaxSetting => MaxTemperature;
        public override string SettingUnit => "°C";

        public int Temperature
        {
            get => SettingValue;
            set => SettingValue = value;
        }

        public AC(string name, int initialTemperature, bool isOn = false)
            : base(name, initialTemperature, isOn)
        {
        }
    }
}
