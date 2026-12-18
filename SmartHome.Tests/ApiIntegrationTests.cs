using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace SmartHome.Tests
{
    public sealed class ApiIntegrationTests : IAsyncLifetime
    {
        private string _tempDbPath = string.Empty;
        private WebApplicationFactory<Program> _factory = null!;
        private HttpClient _client = null!;

        public Task InitializeAsync()
        {
            _tempDbPath = Path.Combine(Path.GetTempPath(), $"smarthome_api_test_{Guid.NewGuid():N}.db");
            Environment.SetEnvironmentVariable("SMARTHOME_NO_BROWSER", "1");

            _factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.ConfigureAppConfiguration((_, cfg) =>
                    {
                        cfg.AddInMemoryCollection(new[]
                        {
                            new System.Collections.Generic.KeyValuePair<string, string?>(
                                "ConnectionStrings:SmartHome",
                                $"Data Source={_tempDbPath}")
                        });
                    });
                });

            _client = _factory.CreateClient();
            return Task.CompletedTask;
        }

        public async Task DisposeAsync()
        {
            _client.Dispose();
            await _factory.DisposeAsync();
            foreach (string suffix in new[] { "", "-wal", "-shm" })
            {
                try { File.Delete(_tempDbPath + suffix); } catch { }
            }
        }

        [Fact]
        public async Task Bootstrap_And_StaticPages_ReturnOk()
        {
            HttpResponseMessage boot = await _client.GetAsync("/api/bootstrap");
            Assert.Equal(HttpStatusCode.OK, boot.StatusCode);

            using JsonDocument doc = JsonDocument.Parse(await boot.Content.ReadAsStringAsync());
            Assert.True(doc.RootElement.TryGetProperty("rooms", out _));
            Assert.True(doc.RootElement.TryGetProperty("deviceTypes", out _));
            Assert.True(doc.RootElement.TryGetProperty("scenes", out _));
            Assert.True(doc.RootElement.TryGetProperty("theme", out _));

            HttpResponseMessage docs = await _client.GetAsync("/docs");
            Assert.Equal(HttpStatusCode.OK, docs.StatusCode);

            HttpResponseMessage mobile = await _client.GetAsync("/mobile/");
            Assert.Equal(HttpStatusCode.OK, mobile.StatusCode);

            HttpResponseMessage health = await _client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            using JsonDocument hDoc = JsonDocument.Parse(await health.Content.ReadAsStringAsync());
            Assert.Equal("healthy", hDoc.RootElement.GetProperty("status").GetString());
        }

        [Fact]
        public async Task Devices_HttpLifecycle_StatusCodesAndValidation()
        {
            // 201 Created
            HttpResponseMessage create = await _client.PostAsJsonAsync("/api/devices", new
            {
                name = "HttpAC",
                deviceType = "AC",
                initialSetting = 22
            });
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);

            // 409 Conflict on duplicate
            HttpResponseMessage dup = await _client.PostAsJsonAsync("/api/devices", new
            {
                name = "HttpAC",
                deviceType = "AC",
                initialSetting = 24
            });
            Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

            // 400 BadRequest on out-of-range setting
            HttpResponseMessage badSetting = await _client.PatchAsJsonAsync("/api/devices/HttpAC/setting", new { value = 99 });
            Assert.Equal(HttpStatusCode.BadRequest, badSetting.StatusCode);

            // 404 NotFound on missing device
            HttpResponseMessage missing = await _client.GetAsync("/api/devices/DoesNotExist");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

            // Export -> Delete -> Import roundtrip
            string backupJson = await _client.GetStringAsync("/api/export");
            HttpResponseMessage del = await _client.DeleteAsync("/api/devices/HttpAC");
            Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);

            using var importContent = new StringContent(backupJson, System.Text.Encoding.UTF8, "application/json");
            HttpResponseMessage imp = await _client.PostAsync("/api/import", importContent);
            Assert.Equal(HttpStatusCode.OK, imp.StatusCode);

            HttpResponseMessage restored = await _client.GetAsync("/api/devices/HttpAC");
            Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        }
    }
}
