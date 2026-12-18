using System;

namespace SmartHome.Core.Data
{
    public sealed class RoomEntity
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Icon { get; set; } = "home";
        public DateTime CreatedAtUtc { get; set; }
    }
}
