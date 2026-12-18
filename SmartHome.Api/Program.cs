using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartHome.Api.Contracts;
using SmartHome.Core.Data;
using SmartHome.Core.Devices;
using SmartHome.Core.Services;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

string connectionString = builder.Configuration["ConnectionStrings:SmartHome"]
    ?? DatabasePathResolver.GetConnectionString();

builder.Services.AddDbContext<SmartHomeDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddScoped<SmartHomeService>();

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    SmartHomeDbContext db = scope.ServiceProvider.GetRequiredService<SmartHomeDbContext>();
    db.Database.EnsureCreated();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/device-types", () =>
{
    var types = DeviceRegistry.All.Select(DeviceTypeResponse.FromInfo);
    return Results.Ok(types);
})
.WithName("GetDeviceTypes");

RouteGroupBuilder devices = app.MapGroup("/api/devices");

devices.MapGet("/", async (SmartHomeService service, CancellationToken ct) =>
{
    var all = await service.GetAllDevicesAsync(ct);
    return Results.Ok(all.Select(DeviceResponse.FromDomain));
})
.WithName("GetAllDevices");

devices.MapGet("/{name}", async (string name, SmartHomeService service, CancellationToken ct) =>
{
    IDevice? device = await service.GetDeviceAsync(name, ct);
    return device is null
        ? Results.NotFound(new { error = $"Device '{name}' was not found." })
        : Results.Ok(DeviceResponse.FromDomain(device));
})
.WithName("GetDeviceByName");

devices.MapPost("/", async (CreateDeviceRequest request, SmartHomeService service, CancellationToken ct) =>
{
    try
    {
        IDevice created = await service.AddDeviceAsync(request.Name, request.DeviceType, request.InitialSetting, ct);
        DeviceResponse dto = DeviceResponse.FromDomain(created);
        return Results.Created($"/api/devices/{Uri.EscapeDataString(dto.Name)}", dto);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.WithName("CreateDevice");

devices.MapPatch("/{name}/setting", async (string name, UpdateSettingRequest request, SmartHomeService service, CancellationToken ct) =>
{
    try
    {
        IDevice? updated = await service.UpdateSettingAsync(name, request.Value, ct);
        return updated is null
            ? Results.NotFound(new { error = $"Device '{name}' was not found." })
            : Results.Ok(DeviceResponse.FromDomain(updated));
    }
    catch (ArgumentOutOfRangeException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
})
.WithName("UpdateDeviceSetting");

devices.MapPost("/{name}/toggle", async (string name, SmartHomeService service, CancellationToken ct) =>
{
    IDevice? updated = await service.TogglePowerAsync(name, ct);
    return updated is null
        ? Results.NotFound(new { error = $"Device '{name}' was not found." })
        : Results.Ok(DeviceResponse.FromDomain(updated));
})
.WithName("ToggleDevicePower");

devices.MapPatch("/{name}/power", async (string name, SetPowerRequest request, SmartHomeService service, CancellationToken ct) =>
{
    IDevice? updated = await service.SetPowerAsync(name, request.IsOn, ct);
    return updated is null
        ? Results.NotFound(new { error = $"Device '{name}' was not found." })
        : Results.Ok(DeviceResponse.FromDomain(updated));
})
.WithName("SetDevicePower");

devices.MapDelete("/{name}", async (string name, SmartHomeService service, CancellationToken ct) =>
{
    bool deleted = await service.DeleteDeviceAsync(name, ct);
    return deleted
        ? Results.NoContent()
        : Results.NotFound(new { error = $"Device '{name}' was not found." });
})
.WithName("DeleteDevice");

app.Lifetime.ApplicationStarted.Register(() =>
{
    if (Environment.GetEnvironmentVariable("SMARTHOME_NO_BROWSER") == "1")
    {
        return;
    }

    string url = app.Urls.FirstOrDefault() ?? "http://localhost:5000";
    try
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
    catch
    {
        // Ignore if running in a headless environment without a default browser.
    }
});

app.Run();
