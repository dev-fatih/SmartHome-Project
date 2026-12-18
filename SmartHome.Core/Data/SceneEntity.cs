using System;
using System.Collections.Generic;

namespace SmartHome.Core.Data
{
    public sealed class SceneEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Icon { get; set; } = "sparkles";
        public string AccentColor { get; set; } = "#D95338";
        public bool IsBuiltIn { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        public List<SceneActionEntity> Actions { get; set; } = new List<SceneActionEntity>();
    }

    public sealed class SceneActionEntity
    {
        public int Id { get; set; }
        public int SceneId { get; set; }

        /// <summary>
        /// Target a specific device name, OR a device type (when TargetDeviceName is null), OR "*" for all devices.
        /// </summary>
        public string? TargetDeviceName { get; set; }
        public string? TargetDeviceType { get; set; }
        public bool? SetPower { get; set; }
        public int? SetSettingValue { get; set; }

        public SceneEntity? Scene { get; set; }
    }
}
