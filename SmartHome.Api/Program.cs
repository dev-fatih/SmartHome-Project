using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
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
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[] { "application/json", "image/svg+xml" });
});
builder.Services.AddSignalR();
builder.Services.AddSingleton<RealtimeBroadcaster>();
builder.Services.AddHostedService<AutomationWorker>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("ai-studio", cfg =>
    {
        cfg.PermitLimit = 20;
        cfg.Window = TimeSpan.FromMinutes(1);
        cfg.QueueLimit = 0;
    });
});

builder.Services.AddDbContext<SmartHomeDbContext>((sp, options) =>
{
    Microsoft.Extensions.Configuration.IConfiguration cfg = sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
    string connectionString = cfg["ConnectionStrings:SmartHome"] ?? DatabasePathResolver.GetConnectionString();
    options.UseSqlite(connectionString);
});
builder.Services.AddScoped<SmartHomeService>();
builder.Services.AddHttpClient("AiTheme", client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<AiThemeService>(sp =>
{
    string webRoot = builder.Environment.WebRootPath
        ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot");
    return new AiThemeService(
        sp.GetRequiredService<SmartHomeDbContext>(),
        sp.GetRequiredService<IHttpClientFactory>().CreateClient("AiTheme"),
        Path.Combine(webRoot, "generated-bg"));
});

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    SmartHomeDbContext db = scope.ServiceProvider.GetRequiredService<SmartHomeDbContext>();
    await DatabaseInitializer.InitializeAsync(db);
}

DateTime startedAtUtc = DateTime.UtcNow;

app.UseExceptionHandler();
app.UseResponseCompression();
app.MapOpenApi();

app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();

// Production Health Check
app.MapGet("/health", async (SmartHomeDbContext db, CancellationToken ct) =>
{
    bool canConnect = await db.Database.CanConnectAsync(ct);
    int deviceCount = canConnect ? await db.Devices.CountAsync(ct) : 0;
    var status = new
    {
        status = canConnect ? "healthy" : "unhealthy",
        uptimeSeconds = Math.Round((DateTime.UtcNow - startedAtUtc).TotalSeconds, 1),
        deviceCount,
        memoryMb = Math.Round(GC.GetTotalMemory(false) / (1024.0 * 1024.0), 2),
        timestampUtc = DateTime.UtcNow
    };
    return canConnect ? Results.Ok(status) : Results.Json(status, statusCode: StatusCodes.Status503ServiceUnavailable);
});

// Interactive OpenAPI Documentation Playground (Scalar)
app.MapGet("/docs", () => Results.Content(@"<!doctype html>
<html>
<head>
  <title>Atelier SmartHome — API Docs</title>
  <meta charset='utf-8' />
  <meta name='viewport' content='width=device-width, initial-scale=1' />
</head>
<body>
  <script id='api-reference' data-url='/openapi/v1.json'></script>
  <script src='https://cdn.jsdelivr.net/npm/@scalar/api-reference'></script>
</body>
</html>", "text/html"));

// Single-Roundtrip Bootstrap Endpoint (zero duplicate SQL queries)
app.MapGet("/api/bootstrap", async (SmartHomeService service, AiThemeService aiTheme, CancellationToken ct) =>
{
    BootstrapPayload data = await service.GetBootstrapDataAsync(40, ct);
    ThemeStateResponse theme = await aiTheme.GetStateAsync(ct);
    return Results.Ok(new
    {
        rooms = data.Rooms,
        deviceTypes = data.DeviceTypes.Select(DeviceTypeResponse.FromEntity),
        devices = data.Devices,
        scenes = data.Scenes.Select(SceneResponse.FromEntity),
        energy = data.Energy,
        activity = data.Activity,
        automations = data.Automations,
        theme
    });
});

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

app.MapPost("/api/import", async (HomeExportSnapshot snapshot, SmartHomeService service, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        var result = await service.ImportSnapshotAsync(snapshot, ct);
        await rt.BroadcastStateChangedAsync("backup_imported", null, ct);
        return Results.Ok(new
        {
            roomsAdded = result.RoomsAdded,
            typesAdded = result.TypesAdded,
            devicesAdded = result.DevicesAdded
        });
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

// ==================== AI UI Studio & Theme History (Last 5) ====================

RouteGroupBuilder themeApi = app.MapGroup("/api/theme");

themeApi.MapGet("/", async (AiThemeService aiTheme, CancellationToken ct) =>
    Results.Ok(await aiTheme.GetStateAsync(ct)));

themeApi.MapPost("/ai", async (AiThemePromptRequest request, AiThemeService aiTheme, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        ThemeStateResponse state = await aiTheme.GenerateAndApplyAsync(
            request.Prompt,
            request.Provider,
            request.ApiKey,
            ct,
            request.ImageMode);
        await rt.BroadcastStateChangedAsync("theme_changed", state.ActiveTheme.Name, ct);
        return Results.Ok(state);
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (TaskCanceledException) { return Results.StatusCode(StatusCodes.Status504GatewayTimeout); }
    catch (HttpRequestException ex) { return Results.BadRequest(new { error = $"AI network error: {ex.Message}" }); }
}).RequireRateLimiting("ai-studio");

themeApi.MapPost("/background", async (SetBackgroundRequest request, AiThemeService aiTheme, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    try
    {
        ThemeStateResponse state = await aiTheme.SetActiveBackgroundAsync(request.ImageUrl, ct);
        await rt.BroadcastStateChangedAsync("theme_changed", state.ActiveTheme.Name, ct);
        return Results.Ok(state);
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

themeApi.MapPost("/restore/{id:int}", async (int id, AiThemeService aiTheme, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    ThemeStateResponse? state = await aiTheme.RestoreHistoryAsync(id, ct);
    if (state is null) return Results.NotFound(new { error = $"Theme history #{id} was not found." });
    await rt.BroadcastStateChangedAsync("theme_changed", state.ActiveTheme.Name, ct);
    return Results.Ok(state);
});

themeApi.MapPost("/reset", async (AiThemeService aiTheme, RealtimeBroadcaster rt, CancellationToken ct) =>
{
    ThemeStateResponse state = await aiTheme.ResetToDefaultAsync(ct);
    await rt.BroadcastStateChangedAsync("theme_changed", state.ActiveTheme.Name, ct);
    return Results.Ok(state);
});

app.MapGet("/api/network-info", (HttpContext ctx) =>
{
    int port = ctx.Request.Host.Port ?? 5000;
    string scheme = ctx.Request.Scheme;

    List<string> lanIps = NetworkInterface.GetAllNetworkInterfaces()
        .Where(ni => ni.OperationalStatus == OperationalStatus.Up
                     && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(ni => ni.GetIPProperties().UnicastAddresses)
        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
        .Select(a => a.Address.ToString())
        .Distinct()
        .ToList();

    string primaryLan = lanIps.FirstOrDefault() ?? "localhost";
    return Results.Ok(new
    {
        localMobileUrl = $"{scheme}://localhost:{port}/mobile/",
        lanMobileUrl = $"{scheme}://{primaryLan}:{port}/mobile/",
        lanIps
    });
});

app.Lifetime.ApplicationStarted.Register(() =>
{
    if (Environment.GetEnvironmentVariable("SMARTHOME_NO_BROWSER") == "1")
    {
        return;
    }

    string url = app.Urls.FirstOrDefault() ?? "http://localhost:5000";
    url = url.Replace("://0.0.0.0", "://localhost").Replace("://*", "://localhost").Replace("://+", "://localhost");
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

public partial class Program { }
