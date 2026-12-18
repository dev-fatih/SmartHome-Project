using System;
using System.Collections.Generic;
using System.Linq;
using SmartHome.Core.Data;

namespace SmartHome.Api.Contracts
{
    public sealed class DeviceTypeResponse
    {
        public string TypeName { get; set; } = string.Empty;
        public string SettingName { get; set; } = string.Empty;
        public int MinValue { get; set; }
        public int MaxValue { get; set; }
        public string Unit { get; set; } = string.Empty;
        public string Icon { get; set; } = "sliders";
        public string AccentColor { get; set; } = "#D95338";
        public int PowerWatts { get; set; }
        public bool IsBuiltIn { get; set; }

        public static DeviceTypeResponse FromEntity(DeviceTypeEntity entity) => new DeviceTypeResponse
        {
            TypeName = entity.TypeName,
            SettingName = entity.SettingName,
            MinValue = entity.MinValue,
            MaxValue = entity.MaxValue,
            Unit = entity.Unit,
            Icon = entity.Icon,
            AccentColor = entity.AccentColor,
            PowerWatts = entity.PowerWatts,
            IsBuiltIn = entity.IsBuiltIn
        };
    }

    public sealed class CreateDeviceTypeRequest
    {
        public string TypeName { get; set; } = string.Empty;
        public string SettingName { get; set; } = string.Empty;
        public int MinValue { get; set; }
        public int MaxValue { get; set; }
        public string Unit { get; set; } = string.Empty;
        public string Icon { get; set; } = "sliders";
        public string AccentColor { get; set; } = "#D95338";
        public int PowerWatts { get; set; } = 50;
    }

    public sealed class CreateDeviceRequest
    {
        public string Name { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public int InitialSetting { get; set; }
        public int? RoomId { get; set; }
    }

    public sealed class UpdateSettingRequest
    {
        public int Value { get; set; }
    }

    public sealed class SetPowerRequest
    {
        public bool IsOn { get; set; }
    }

    public sealed class UpdateRoomRequest
    {
        public int? RoomId { get; set; }
    }

    public sealed class CreateRoomRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Icon { get; set; } = "home";
    }

    public sealed class SceneResponse
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Icon { get; set; } = "sparkles";
        public string AccentColor { get; set; } = "#D95338";
        public bool IsBuiltIn { get; set; }
        public int ActionCount { get; set; }

        public static SceneResponse FromEntity(SceneEntity entity) => new SceneResponse
        {
            Id = entity.Id,
            Name = entity.Name,
            Description = entity.Description,
            Icon = entity.Icon,
            AccentColor = entity.AccentColor,
            IsBuiltIn = entity.IsBuiltIn,
            ActionCount = entity.Actions?.Count ?? 0
        };
    }

    public sealed class CreateSceneSnapshotRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Icon { get; set; } = "sparkles";
        public string AccentColor { get; set; } = "#D95338";
    }

    public sealed class CreateAutomationRequest
    {
        public string Name { get; set; } = string.Empty;
        public string TriggerType { get; set; } = "DailyTime";
        public string? TimeOfDay { get; set; }
        public int? DelayMinutes { get; set; }
        public string ActionType { get; set; } = "RunScene";
        public string TargetName { get; set; } = string.Empty;
    }

    public sealed class AiThemePromptRequest
    {
        public string Prompt { get; set; } = string.Empty;
        public string? Provider { get; set; } = "auto"; // auto | builtin | gemini | openai
        public string? ApiKey { get; set; }
        public string? ImageMode { get; set; } = "auto"; // auto (hybrid) | ai | stock
    }

    public sealed class SetBackgroundRequest
    {
        public string ImageUrl { get; set; } = string.Empty;
    }
}
