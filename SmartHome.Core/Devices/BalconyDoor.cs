namespace SmartHome.Core.Devices
{
    public sealed class BalconyDoor : SmartDevice
    {
        public const int MinOpening = 0;
        public const int MaxOpening = 100;

        public override string SettingName => "Opening";
        public override int MinSetting => MinOpening;
        public override int MaxSetting => MaxOpening;
        public override string SettingUnit => "%";

        public int OpeningPercentage
        {
            get => SettingValue;
            set => SettingValue = value;
        }

        public BalconyDoor(string name, int initialOpening, bool isOn = false)
            : base(name, initialOpening, isOn)
        {
        }
    }
}
