using System;
using SmartHome.Core.Devices;

namespace SmartHome.Core.Data
{
    public sealed class DeviceTypeEntity
    {
        public int Id { get; set; }
        public string TypeName { get; set; } = string.Empty;
        public string SettingName { get; set; } = string.Empty;
        public int MinValue { get; set; }
        public int MaxValue { get; set; }
        public string Unit { get; set; } = string.Empty;
        public string Icon { get; set; } = "sliders";
        public string AccentColor { get; set; } = "#D95338";
        public int PowerWatts { get; set; } = 50;
        public bool IsBuiltIn { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        public string RangeLabel => $"{MinValue}-{MaxValue}{Unit}";
        public string InitialValuePrompt => $"Initial {SettingName.ToLowerInvariant()} ({RangeLabel}): ";

        public IDevice CreateDevice(string name, int initialSetting, bool isOn = false)
        {
            if (IsBuiltIn && DeviceRegistry.TryGet(TypeName, out DeviceTypeInfo? builtIn) && builtIn != null)
            {
                return builtIn.Create(name, initialSetting, isOn);
            }

            return new CustomDevice(
                name,
                TypeName,
                SettingName,
                MinValue,
                MaxValue,
                Unit,
                initialSetting,
                isOn);
        }
    }
}
