using System;

namespace SmartHome.Core.Data
{
    public sealed class ActivityLogEntity
    {
        public int Id { get; set; }
        public string Category { get; set; } = "Device";
        public string Action { get; set; } = string.Empty;
        public string TargetName { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public DateTime TimestampUtc { get; set; }
    }
}
