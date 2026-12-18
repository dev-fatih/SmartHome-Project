using System;

namespace SmartHome.Core.Data
{
    public sealed class AutomationEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// "DailyTime" (HH:mm local time) or "Countdown" (one-shot at RunAtUtc).
        /// </summary>
        public string TriggerType { get; set; } = "DailyTime";
        public string? TimeOfDay { get; set; }
        public DateTime? RunAtUtc { get; set; }

        /// <summary>
        /// "RunScene", "DeviceOn", "DeviceOff", or "AllOff".
        /// </summary>
        public string ActionType { get; set; } = "RunScene";
        public string TargetName { get; set; } = string.Empty;

        public bool IsEnabled { get; set; } = true;
        public DateTime? LastTriggeredUtc { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
