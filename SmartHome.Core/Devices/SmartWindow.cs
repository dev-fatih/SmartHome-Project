namespace SmartHome.Core.Devices
{
    public sealed class SmartWindow : SmartDevice
    {
        public const int MinAngle = 0;
        public const int MaxAngle = 90;

        public override string SettingName => "Tilt Angle";
        public override int MinSetting => MinAngle;
        public override int MaxSetting => MaxAngle;
        public override string SettingUnit => "°";

        public int TiltAngle
        {
            get => SettingValue;
            set => SettingValue = value;
        }

        public SmartWindow(string name, int initialAngle, bool isOn = false)
            : base(name, initialAngle, isOn)
        {
        }
    }
}
