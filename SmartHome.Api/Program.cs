using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartHome.Api.Contracts;
using SmartHome.Api.Realtime;
using SmartHome.Api.Workers;
using SmartHome.Core.Data;
using SmartHome.Core.Services;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddSignalR();
builder.Services.AddSingleton<RealtimeBroadcaster>();
builder.Services.AddHostedService<AutomationWorker>();

string connectionString = builder.Configuration["ConnectionStrings:SmartHome"]
    ?? DatabasePathResolver.GetConnectionString();

builder.Services.AddDbContext<SmartHomeDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddScoped<SmartHomeService>();

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    SmartHomeDbContext db = scope.ServiceProvider.GetRequiredService<SmartHomeDbContext>();
    await DatabaseInitializer.InitializeAsync(db);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseDefaultFiles();
app.UseStaticFiles();

// ==================== Real-Time Endpoints (SignalR + Native SSE) ====================

app.MapHub<SmartHomeSignalRHub>("/hubs/smarthome");

app.MapGet("/api/events", async (HttpContext ctx, RealtimeBroadcaster broadcaster, CancellationToken ct) =>
{
    ctx.Response.Headers["Content-Type"] = "text/event-stream";
    ctx.Response.Headers["Cache-Control"] = "no-cache";
    ctx.Response.Headers["Connection"] = "keep-alive";

    var (clientId, reader) = broadcaster.SubscribeSse();
    try
    {
        await ctx.Response.WriteAsync("event: connected\ndata: {\"status\":\"ok\"}\n\n", ct);
        await ctx.Response.Body.FlushAsync(ct);

        await foreach (string payload in reader.ReadAllAsync(ct))
        {
            await ctx.Response.WriteAsync($"event: state\ndata: {payload}\n\n", ct);
            await ctx.Response.Body.FlushAsync(ct);
        }
    }
    catch (OperationCanceledException)
    {
        // Client disconnected cleanly
    }
    finally
    {
        broadcaster.UnsubscribeSse(clientId);
    }
});

// ==================== Rooms ====================

RouteGroupBuilder rooms = app.MapGroup("/api/rooms");

rooms.MapGet("/", async (SmartHomeService service, CancellationToken ct) =>
    Results.Ok(await service.GetAllRoomsAsync(ct)));

rooms.MapPost("/", async (CreateRoomRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        RoomEntity created = await service.AddRoomAsync(request.Name, request.Icon, ct);
        await rt.BroadcastStateChangedAsync("room_added", created.Name, ct);
        return Results.Created($"/api/rooms/{created.Id}", created);
    }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

rooms.MapDelete("/{id:int}", async (int id, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        bool deleted = await service.DeleteRoomAsync(id, ct);
        if (!deleted) return Results.NotFound(new { error = $"Room #{id} was not found." });
        await rt.BroadcastStateChangedAsync("room_deleted", id.ToString(), ct);
        return Results.NoContent();
    }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
});

rooms.MapPost("/{id:int}/power", async (int id, SetPowerRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        int affected = await service.SetRoomPowerAsync(id, request.IsOn, ct);
        await rt.BroadcastStateChangedAsync("room_power", id.ToString(), ct);
        return Results.Ok(new { roomId = id, isOn = request.IsOn, affectedDevices = affected });
    }
    catch (KeyNotFoundException ex) { return Results.NotFound(new { error = ex.Message }); }
});

// ==================== Device Types ====================

RouteGroupBuilder deviceTypes = app.MapGroup("/api/device-types");

deviceTypes.MapGet("/", async (SmartHomeService service, CancellationToken ct) =>
{
    var types = await service.GetAllDeviceTypesAsync(ct);
    return Results.Ok(types.Select(DeviceTypeResponse.FromEntity));
});

deviceTypes.MapPost("/", async (CreateDeviceTypeRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        DeviceTypeEntity created = await service.AddDeviceTypeAsync(
            request.TypeName,
            request.SettingName,
            request.MinValue,
            request.MaxValue,
            request.Unit,
            request.Icon,
            request.AccentColor,
            request.PowerWatts,
            ct);

        await rt.BroadcastStateChangedAsync("type_added", created.TypeName, ct);
        DeviceTypeResponse dto = DeviceTypeResponse.FromEntity(created);
        return Results.Created($"/api/device-types/{Uri.EscapeDataString(dto.TypeName)}", dto);
    }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

deviceTypes.MapDelete("/{typeName}", async (string typeName, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        bool deleted = await service.DeleteDeviceTypeAsync(typeName, ct);
        if (!deleted) return Results.NotFound(new { error = $"Device type '{typeName}' was not found." });
        await rt.BroadcastStateChangedAsync("type_deleted", typeName, ct);
        return Results.NoContent();
    }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

// ==================== Devices ====================

RouteGroupBuilder devices = app.MapGroup("/api/devices");

devices.MapGet("/", async (SmartHomeService service, CancellationToken ct) =>
    Results.Ok(await service.GetAllDeviceViewsAsync(ct)));

devices.MapGet("/{name}", async (string name, SmartHomeService service, CancellationToken ct) =>
{
    DeviceView? device = await service.GetDeviceViewAsync(name, ct);
    return device is null
        ? Results.NotFound(new { error = $"Device '{name}' was not found." })
        : Results.Ok(device);
});

devices.MapPost("/", async (CreateDeviceRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        DeviceView created = await service.AddDeviceAsync(request.Name, request.DeviceType, request.InitialSetting, request.RoomId, ct);
        await rt.BroadcastStateChangedAsync("device_added", created.Name, ct);
        return Results.Created($"/api/devices/{Uri.EscapeDataString(created.Name)}", created);
    }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

devices.MapPatch("/{name}/setting", async (string name, UpdateSettingRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        DeviceView? updated = await service.UpdateSettingAsync(name, request.Value, ct);
        if (updated is null) return Results.NotFound(new { error = $"Device '{name}' was not found." });
        await rt.BroadcastStateChangedAsync("device_setting", updated.Name, ct);
        return Results.Ok(updated);
    }
    catch (ArgumentOutOfRangeException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

devices.MapPatch("/{name}/room", async (string name, UpdateRoomRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        DeviceView? updated = await service.UpdateDeviceRoomAsync(name, request.RoomId, ct);
        if (updated is null) return Results.NotFound(new { error = $"Device '{name}' was not found." });
        await rt.BroadcastStateChangedAsync("device_moved", updated.Name, ct);
        return Results.Ok(updated);
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

devices.MapPost("/{name}/toggle", async (string name, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    DeviceView? updated = await service.TogglePowerAsync(name, ct);
    if (updated is null) return Results.NotFound(new { error = $"Device '{name}' was not found." });
    await rt.BroadcastStateChangedAsync("device_toggled", updated.Name, ct);
    return Results.Ok(updated);
});

devices.MapPatch("/{name}/power", async (string name, SetPowerRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    DeviceView? updated = await service.SetPowerAsync(name, request.IsOn, ct);
    if (updated is null) return Results.NotFound(new { error = $"Device '{name}' was not found." });
    await rt.BroadcastStateChangedAsync("device_power", updated.Name, ct);
    return Results.Ok(updated);
});

devices.MapPost("/all-power", async (SetPowerRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    int affected = await service.SetAllPowerAsync(request.IsOn, ct);
    await rt.BroadcastStateChangedAsync("all_power", null, ct);
    return Results.Ok(new { isOn = request.IsOn, affectedDevices = affected });
});

devices.MapDelete("/{name}", async (string name, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    bool deleted = await service.DeleteDeviceAsync(name, ct);
    if (!deleted) return Results.NotFound(new { error = $"Device '{name}' was not found." });
    await rt.BroadcastStateChangedAsync("device_deleted", name, ct);
    return Results.NoContent();
});

// ==================== Scenes ====================

RouteGroupBuilder scenes = app.MapGroup("/api/scenes");

scenes.MapGet("/", async (SmartHomeService service, CancellationToken ct) =>
{
    var all = await service.GetAllScenesAsync(ct);
    return Results.Ok(all.Select(SceneResponse.FromEntity));
});

scenes.MapPost("/snapshot", async (CreateSceneSnapshotRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        SceneEntity created = await service.SaveCurrentStateAsSceneAsync(request.Name, request.Description, request.Icon, request.AccentColor, ct);
        await rt.BroadcastStateChangedAsync("scene_created", created.Name, ct);
        return Results.Created($"/api/scenes/{created.Id}", SceneResponse.FromEntity(created));
    }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

scenes.MapPost("/{id:int}/execute", async (int id, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    SceneExecutionResult? result = await service.ExecuteSceneAsync(id, ct);
    if (result is null) return Results.NotFound(new { error = $"Scene #{id} was not found." });
    await rt.BroadcastStateChangedAsync("scene_executed", result.SceneName, ct);
    return Results.Ok(result);
});

scenes.MapDelete("/{id:int}", async (int id, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        bool deleted = await service.DeleteSceneAsync(id, ct);
        if (!deleted) return Results.NotFound(new { error = $"Scene #{id} was not found." });
        await rt.BroadcastStateChangedAsync("scene_deleted", id.ToString(), ct);
        return Results.NoContent();
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

// ==================== Energy, Activity, Automations, Export ====================

app.MapGet("/api/energy", async (SmartHomeService service, CancellationToken ct) =>
    Results.Ok(await service.GetEnergySummaryAsync(ct)));

app.MapGet("/api/activity", async (int? take, SmartHomeService service, CancellationToken ct) =>
    Results.Ok(await service.GetRecentActivityAsync(take ?? 40, ct)));

app.MapDelete("/api/activity", async (SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    await service.ClearActivityAsync(ct);
    await rt.BroadcastStateChangedAsync("activity_cleared", null, ct);
    return Results.NoContent();
});

RouteGroupBuilder automations = app.MapGroup("/api/automations");

automations.MapGet("/", async (SmartHomeService service, CancellationToken ct) =>
    Results.Ok(await service.GetAllAutomationsAsync(ct)));

automations.MapPost("/", async (CreateAutomationRequest request, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        AutomationEntity created = await service.AddAutomationAsync(
            request.Name,
            request.TriggerType,
            request.TimeOfDay,
            request.DelayMinutes,
            request.ActionType,
            request.TargetName,
            ct);

        await rt.BroadcastStateChangedAsync("automation_added", created.Name, ct);
        return Results.Created($"/api/automations/{created.Id}", created);
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

automations.MapPost("/{id:int}/toggle", async (int id, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    AutomationEntity? updated = await service.ToggleAutomationAsync(id, ct);
    if (updated is null) return Results.NotFound(new { error = $"Automation #{id} was not found." });
    await rt.BroadcastStateChangedAsync("automation_toggled", updated.Name, ct);
    return Results.Ok(updated);
});

automations.MapDelete("/{id:int}", async (int id, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    bool deleted = await service.DeleteAutomationAsync(id, ct);
    if (!deleted) return Results.NotFound(new { error = $"Automation #{id} was not found." });
    await rt.BroadcastStateChangedAsync("automation_deleted", id.ToString(), ct);
    return Results.NoContent();
});

app.MapGet("/api/export", async (SmartHomeService service, CancellationToken ct) =>
{
    HomeExportSnapshot snapshot = await service.ExportSnapshotAsync(ct);
    var options = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
    };
    byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot, options);
    return Results.File(bytes, "application/json", $"smarthome-backup-{DateTime.UtcNow:yyyyMMdd-HHmm}.json");
});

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
