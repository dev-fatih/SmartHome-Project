using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SmartHome.Core.Data;
using SmartHome.Core.Devices;
using SmartHome.Core.Services;

namespace SmartHome
{
    internal static class Program
    {
        private static async Task Main()
        {
            DbContextOptions<SmartHomeDbContext> dbOptions = new DbContextOptionsBuilder<SmartHomeDbContext>()
                .UseSqlite(DatabasePathResolver.GetConnectionString())
                .Options;

            using (var db = new SmartHomeDbContext(dbOptions))
            {
                await DatabaseInitializer.InitializeAsync(db);
                var service = new SmartHomeService(db);

                bool running = true;
                while (running)
                {
                    PrintMenu();

                    if (!TryReadLine(out string input))
                    {
                        break;
                    }

                    if (!int.TryParse(input.Trim(), out int choice))
                    {
                        Console.WriteLine("Invalid choice. Please enter a number between 1 and 6.\n");
                        continue;
                    }

                    switch (choice)
                    {
                        case 1:
                            await HandleAddDeviceAsync(service);
                            break;
                        case 2:
                            await HandleUpdateDeviceAsync(service);
                            break;
                        case 3:
                            await HandleToggleDeviceAsync(service);
                            break;
                        case 4:
                            await HandleShowDevicesAsync(service);
                            break;
                        case 5:
                            await HandleDeleteDeviceAsync(service);
                            break;
                        case 6:
                            running = false;
                            break;
                        default:
                            Console.WriteLine("Invalid choice. Please enter a number between 1 and 6.\n");
                            break;
                    }
                }
            }
        }

        private static void PrintMenu()
        {
            Console.WriteLine("Choose an action:");
            Console.WriteLine("  1: Add new device");
            Console.WriteLine("  2: Update device setting");
            Console.WriteLine("  3: Turn device ON/OFF");
            Console.WriteLine("  4: Show devices");
            Console.WriteLine("  5: Remove device");
            Console.WriteLine("  6: Exit");
            Console.Write("> ");
        }

        private static async Task HandleAddDeviceAsync(SmartHomeService service)
        {
            Console.Write("Device name: ");
            if (!TryReadLine(out string name))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                Console.WriteLine("Device name cannot be empty.\n");
                return;
            }

            IReadOnlyList<DeviceTypeEntity> allTypes = await service.GetAllDeviceTypesAsync();
            string supportedSummary = string.Join(", ", allTypes.Select(t => t.TypeName));

            Console.Write($"Device type ({supportedSummary}): ");
            if (!TryReadLine(out string deviceType))
            {
                return;
            }

            DeviceTypeEntity typeInfo = await service.GetDeviceTypeAsync(deviceType);
            if (typeInfo == null)
            {
                Console.WriteLine($"Unsupported device type '{deviceType.Trim()}'. Supported types: {supportedSummary}.\n");
                return;
            }

            Console.Write(typeInfo.InitialValuePrompt);
            if (!TryReadInt(out int initialValue))
            {
                Console.WriteLine("Invalid number. Please enter a valid integer.\n");
                return;
            }

            try
            {
                DeviceView device = await service.AddDeviceAsync(name, typeInfo.TypeName, initialValue);
                Console.WriteLine($"Device '{device.Name}' ({device.DeviceType}) added in {device.RoomName}.\n");
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                Console.WriteLine($"Device could not be added: {ex.Message}\n");
            }
        }

        private static async Task HandleUpdateDeviceAsync(SmartHomeService service)
        {
            Console.Write("Device name: ");
            if (!TryReadLine(out string name))
            {
                return;
            }

            IDevice device = await service.GetDeviceAsync(name);
            if (device == null)
            {
                Console.WriteLine("Device not found. Please try again.\n");
                return;
            }

            Console.Write($"New {device.SettingName.ToLowerInvariant()} ({device.MinSetting}-{device.MaxSetting}{device.SettingUnit}): ");
            if (!TryReadInt(out int newValue))
            {
                Console.WriteLine("Invalid number. Please enter a valid integer.\n");
                return;
            }

            try
            {
                DeviceView updated = await service.UpdateSettingAsync(device.Name, newValue);
                Console.WriteLine($"Updated '{updated.Name}' ({updated.SettingName}: {updated.SettingValue}{updated.SettingUnit}).\n");
            }
            catch (ArgumentOutOfRangeException ex)
            {
                Console.WriteLine($"Value could not be updated: {ex.Message}\n");
            }
        }

        private static async Task HandleToggleDeviceAsync(SmartHomeService service)
        {
            Console.Write("Device name to toggle ON/OFF: ");
            if (!TryReadLine(out string name))
            {
                return;
            }

            DeviceView device = await service.TogglePowerAsync(name);
            if (device == null)
            {
                Console.WriteLine("Device not found. Please try again.\n");
                return;
            }

            Console.WriteLine($"Device '{device.Name}' is now {(device.IsOn ? "ON" : "OFF")}.\n");
        }

        private static async Task HandleShowDevicesAsync(SmartHomeService service)
        {
            IReadOnlyList<IDevice> devices = await service.GetAllDevicesAsync();
            if (devices.Count == 0)
            {
                Console.WriteLine("No devices registered yet.\n");
                return;
            }

            Console.WriteLine();
            foreach (IDevice device in devices)
            {
                Console.WriteLine(device.GetStatus());
                Console.WriteLine(new string('-', 30));
            }
            Console.WriteLine();
        }

        private static async Task HandleDeleteDeviceAsync(SmartHomeService service)
        {
            Console.Write("Device name to remove: ");
            if (!TryReadLine(out string name))
            {
                return;
            }

            bool deleted = await service.DeleteDeviceAsync(name);
            Console.WriteLine(deleted
                ? $"Device '{name.Trim()}' removed successfully.\n"
                : "Device not found. Please try again.\n");
        }

        private static bool TryReadLine(out string value)
        {
            value = Console.ReadLine();
            return value != null;
        }

        private static bool TryReadInt(out int value)
        {
            value = 0;
            return TryReadLine(out string raw) && int.TryParse(raw.Trim(), out value);
        }
    }
}
