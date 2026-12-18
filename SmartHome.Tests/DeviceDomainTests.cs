using System;
using SmartHome.Core.Devices;
using Xunit;

namespace SmartHome.Tests
{
    public sealed class DeviceDomainTests
    {
        [Theory]
        [InlineData(16)]
        [InlineData(22)]
        [InlineData(30)]
        public void AC_AcceptsValidTemperatureRange(int temp)
        {
            var ac = new AC("Salon AC", temp);
            Assert.Equal("Salon AC", ac.Name);
            Assert.Equal(temp, ac.Temperature);
            Assert.False(ac.IsOn);
        }

        [Theory]
        [InlineData(15)]
        [InlineData(31)]
        [InlineData(-5)]
        public void AC_ThrowsOnOutOfRangeTemperature(int invalidTemp)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new AC("Salon AC", invalidTemp));
        }

        [Fact]
        public void TV_EnforcesVolumeRangeAndToggle()
        {
            var tv = new TV("Bedroom TV", 40);
            tv.TogglePower();
            Assert.True(tv.IsOn);

            tv.UpdateSetting(100);
            Assert.Equal(100, tv.Volume);

            Assert.Throws<ArgumentOutOfRangeException>(() => tv.UpdateSetting(101));
            Assert.Throws<ArgumentOutOfRangeException>(() => tv.UpdateSetting(-1));
        }

        [Fact]
        public void BalconyDoor_SmartLight_SmartWindow_EnforceOwnBounds()
        {
            var door = new BalconyDoor("Main Balcony", 50);
            var light = new SmartLight("Desk Lamp", 80);
            var window = new SmartWindow("Kitchen Window", 45);

            Assert.Equal("%", door.SettingUnit);
            Assert.Equal("%", light.SettingUnit);
            Assert.Equal("°", window.SettingUnit);

            Assert.Throws<ArgumentOutOfRangeException>(() => door.UpdateSetting(120));
            Assert.Throws<ArgumentOutOfRangeException>(() => light.UpdateSetting(-10));
            Assert.Throws<ArgumentOutOfRangeException>(() => window.UpdateSetting(95));
        }

        [Fact]
        public void CustomDevice_ValidatesCustomBoundsAndName()
        {
            var humidifier = new CustomDevice("MistPro", "Humidifier", "Humidity", 30, 80, "%", 55);
            Assert.Equal("Humidifier", humidifier.DeviceType);
            Assert.Equal(55, humidifier.SettingValue);

            Assert.Throws<ArgumentOutOfRangeException>(() => humidifier.UpdateSetting(25));
            Assert.Throws<ArgumentException>(() => new CustomDevice("   ", "Humidifier", "Humidity", 30, 80, "%", 55));
            Assert.Throws<ArgumentException>(() => new CustomDevice("Bad", "Humidifier", "Humidity", 80, 30, "%", 55));
        }
    }
}
