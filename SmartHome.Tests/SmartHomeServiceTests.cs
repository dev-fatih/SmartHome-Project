using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SmartHome.Core.Data;
using SmartHome.Core.Services;
using Xunit;

namespace SmartHome.Tests
{
    public sealed class SmartHomeServiceTests : IAsyncLifetime
    {
        private SqliteConnection _connection = null!;
        private SmartHomeDbContext _db = null!;
        private SmartHomeService _service = null!;

        public async Task InitializeAsync()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            await _connection.OpenAsync();

            var options = new DbContextOptionsBuilder<SmartHomeDbContext>()
                .UseSqlite(_connection)
                .Options;

            _db = new SmartHomeDbContext(options);
            await DatabaseInitializer.InitializeAsync(_db);
            _service = new SmartHomeService(_db);
        }

        public async Task DisposeAsync()
        {
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }

        [Fact]
        public async Task Initializer_SeedsBuiltInTypesRoomsAndScenes()
        {
            var types = await _service.GetAllDeviceTypesAsync();
            var rooms = await _service.GetAllRoomsAsync();
            var scenes = await _service.GetAllScenesAsync();

            Assert.Equal(5, types.Count);
            Assert.True(rooms.Count >= 5);
            Assert.True(scenes.Count >= 4);
        }

        [Fact]
        public async Task CustomDeviceType_LifecycleAndConflictProtection()
        {
            var createdType = await _service.AddDeviceTypeAsync("Humidifier", "Humidity", 30, 80, "%", "droplet", "#237A65", 40);
            Assert.False(createdType.IsBuiltIn);
            Assert.Equal(40, createdType.PowerWatts);

            var dev = await _service.AddDeviceAsync("Master Humidifier", "Humidifier", 55);
            Assert.Equal("Humidifier", dev.DeviceType);
            Assert.Equal(55, dev.SettingValue);

            // Deleting an in-use custom type must throw InvalidOperationException
            await Assert.ThrowsAsync<InvalidOperationException>(() => _service.DeleteDeviceTypeAsync("Humidifier"));

            // Deleting a built-in type must throw ArgumentException
            await Assert.ThrowsAsync<ArgumentException>(() => _service.DeleteDeviceTypeAsync("AC"));

            await _service.DeleteDeviceAsync("Master Humidifier");
            Assert.True(await _service.DeleteDeviceTypeAsync("Humidifier"));
        }

        [Fact]
        public async Task Rooms_AssignDevicesAndToggleRoomPower()
        {
            var studio = await _service.AddRoomAsync("Studio", "zap");
            await _service.AddDeviceAsync("Studio AC", "AC", 20, studio.Id);
            await _service.AddDeviceAsync("Studio Light", "SmartLight", 90, studio.Id);

            // Cannot delete room with devices
            await Assert.ThrowsAsync<InvalidOperationException>(() => _service.DeleteRoomAsync(studio.Id));

            int turnedOn = await _service.SetRoomPowerAsync(studio.Id, true);
            Assert.Equal(2, turnedOn);

            var energy = await _service.GetEnergySummaryAsync();
            Assert.True(energy.TotalLiveWatts > 0);
            Assert.Equal(2, energy.ActiveDeviceCount);

            int turnedOff = await _service.SetRoomPowerAsync(studio.Id, false);
            Assert.Equal(2, turnedOff);

            var afterOff = await _service.GetEnergySummaryAsync();
            Assert.Equal(0, afterOff.TotalLiveWatts);
        }

        [Fact]
        public async Task Scenes_ExecuteBuiltInAndSaveCustomSnapshot()
        {
            await _service.AddDeviceAsync("Lounge TV", "TV", 20);
            await _service.AddDeviceAsync("Ceiling Light", "SmartLight", 90);
            await _service.AddDeviceAsync("Patio Door", "BalconyDoor", 80);

            var movieResult = await _service.ExecuteSceneByNameAsync("Movie Night");
            Assert.NotNull(movieResult);
            Assert.Equal(3, movieResult!.AffectedDevices);

            var tv = await _service.GetDeviceViewAsync("Lounge TV");
            var light = await _service.GetDeviceViewAsync("Ceiling Light");
            var door = await _service.GetDeviceViewAsync("Patio Door");

            Assert.True(tv!.IsOn);
            Assert.Equal(45, tv.SettingValue);
            Assert.True(light!.IsOn);
            Assert.Equal(15, light.SettingValue);
            Assert.False(door!.IsOn);
            Assert.Equal(0, door.SettingValue);

            // Save snapshot, scramble state, then replay snapshot
            var customScene = await _service.SaveCurrentStateAsSceneAsync("Cinema Snapshot", "My custom movie setup");
            await _service.SetAllPowerAsync(false);
            await _service.UpdateSettingAsync("Ceiling Light", 100);

            var replay = await _service.ExecuteSceneAsync(customScene.Id);
            Assert.NotNull(replay);
            Assert.Equal(3, replay!.AffectedDevices);

            var restoredLight = await _service.GetDeviceViewAsync("Ceiling Light");
            Assert.True(restoredLight!.IsOn);
            Assert.Equal(15, restoredLight.SettingValue);
        }

        [Fact]
        public async Task Automations_CountdownFiresOnceAndLogsActivity()
        {
            await _service.AddDeviceAsync("Night Lamp", "SmartLight", 60);
            await _service.SetPowerAsync("Night Lamp", true);

            var rule = await _service.AddAutomationAsync(
                "Sleep Lamp Timer",
                "Countdown",
                null,
                5,
                "DeviceOff",
                "Night Lamp");

            // Before due time -> should not fire
            int firedEarly = await _service.EvaluateDueAutomationsAsync(DateTime.UtcNow.AddMinutes(2));
            Assert.Equal(0, firedEarly);

            // After due time -> fires once and disables itself
            int firedDue = await _service.EvaluateDueAutomationsAsync(DateTime.UtcNow.AddMinutes(6));
            Assert.Equal(1, firedDue);

            var lamp = await _service.GetDeviceViewAsync("Night Lamp");
            Assert.False(lamp!.IsOn);

            var logs = await _service.GetRecentActivityAsync(20);
            Assert.Contains(logs, l => l.Category == "Automation" && l.Action == "Triggered" && l.TargetName == "Sleep Lamp Timer");
        }
    }
}
