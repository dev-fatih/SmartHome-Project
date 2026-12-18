using System;
using System.Collections.Generic;
using System.Linq;

namespace SmartHome.Core.Devices
{
    public sealed class DeviceTypeInfo
    {
        public string TypeName { get; }
        public string SettingName { get; }
        public int MinValue { get; }
        public int MaxValue { get; }
        public string Unit { get; }
        private readonly Func<string, int, bool, IDevice> _factory;

        public DeviceTypeInfo(
            string typeName,
            string settingName,
            int minValue,
            int maxValue,
            string unit,
            Func<string, int, bool, IDevice> factory)
        {
            TypeName = typeName;
            SettingName = settingName;
            MinValue = minValue;
            MaxValue = maxValue;
            Unit = unit;
            _factory = factory;
        }

        public string RangeLabel => $"{MinValue}-{MaxValue}{Unit}";
        public string InitialValuePrompt => $"Initial {SettingName.ToLowerInvariant()} ({RangeLabel}): ";
        public string UpdateValuePrompt => $"New {SettingName.ToLowerInvariant()} ({RangeLabel}): ";

        public IDevice Create(string name, int initialValue, bool isOn = false)
            => _factory(name, initialValue, isOn);
    }

    public static class DeviceRegistry
    {
        private static readonly Dictionary<string, DeviceTypeInfo> Types =
            new[]
            {
                new DeviceTypeInfo("AC", "Temperature", AC.MinTemperature, AC.MaxTemperature, "°C", (n, v, on) => new AC(n, v, on)),
                new DeviceTypeInfo("TV", "Volume", TV.MinVolume, TV.MaxVolume, "%", (n, v, on) => new TV(n, v, on)),
                new DeviceTypeInfo("BalconyDoor", "Opening", BalconyDoor.MinOpening, BalconyDoor.MaxOpening, "%", (n, v, on) => new BalconyDoor(n, v, on)),
                new DeviceTypeInfo("SmartLight", "Brightness", SmartLight.MinBrightness, SmartLight.MaxBrightness, "%", (n, v, on) => new SmartLight(n, v, on)),
                new DeviceTypeInfo("SmartWindow", "Tilt Angle", SmartWindow.MinAngle, SmartWindow.MaxAngle, "°", (n, v, on) => new SmartWindow(n, v, on)),
            }
            .ToDictionary(t => t.TypeName, StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyCollection<DeviceTypeInfo> All => Types.Values;

        public static string SupportedTypesSummary => string.Join(", ", Types.Keys);

        public static bool TryGet(string? typeName, out DeviceTypeInfo? info)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                info = null;
                return false;
            }

            return Types.TryGetValue(typeName.Trim(), out info);
        }

        public static IDevice Create(string name, string typeName, int initialValue, bool isOn = false)
        {
            if (!TryGet(typeName, out DeviceTypeInfo? info) || info == null)
            {
                throw new ArgumentException(
                    $"Unsupported device type '{typeName?.Trim()}'. Supported types: {SupportedTypesSummary}.",
                    nameof(typeName));
            }

            return info.Create(name, initialValue, isOn);
        }
    }
}
