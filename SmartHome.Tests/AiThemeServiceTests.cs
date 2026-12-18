using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SmartHome.Core.Data;
using SmartHome.Core.Services;
using Xunit;

namespace SmartHome.Tests
{
    public sealed class AiThemeServiceTests : IAsyncLifetime
    {
        private SqliteConnection _connection = null!;
        private SmartHomeDbContext _db = null!;
        private AiThemeService _themeService = null!;

        public async Task InitializeAsync()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            await _connection.OpenAsync();

            var options = new DbContextOptionsBuilder<SmartHomeDbContext>()
                .UseSqlite(_connection)
                .Options;

            _db = new SmartHomeDbContext(options);
            await DatabaseInitializer.InitializeAsync(_db);
            AiThemeService.ResetRateLimitState();
            _themeService = new AiThemeService(_db);
        }

        public async Task DisposeAsync()
        {
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }

        [Fact]
        public void Sanitize_BlocksInvalidHexUnwhitelistedFontsAndHtmlInjection()
        {
            var malicious = new UiThemeConfig
            {
                Name = "<script>alert(1)</script>",
                BrandTitle = "<b>HackHome</b>",
                BgCanvas = "javascript:alert(1)",
                BrandPrimary = "#ZZZZZZ",
                FontDisplay = "Comic Sans MS",
                CardStyle = "malicious-style",
                RadiusStyle = "huge",
                AnimationLevel = "extreme"
            };

            var safe = AiThemeService.Sanitize(malicious);

            Assert.DoesNotContain("<", safe.Name);
            Assert.DoesNotContain("<", safe.BrandTitle);
            Assert.Equal("#F3EFE7", safe.BgCanvas);
            Assert.Equal("#D95338", safe.BrandPrimary);
            Assert.Equal("Space Grotesk", safe.FontDisplay);
            Assert.Equal("ceramic", safe.CardStyle);
            Assert.Equal("balanced", safe.RadiusStyle);
            Assert.Equal("lively", safe.AnimationLevel);
        }

        [Fact]
        public async Task ThemeHistory_CapsStrictlyAtFiveAndSupportsRestoreAndReset()
        {
            string[] prompts =
            {
                "cyberpunk neon",
                "kyoto zen garden",
                "luxury black gold hotel",
                "retro green hacker terminal",
                "pastel sakura pink",
                "nordic ocean blue",
                "warm espresso coffee başlık Fatih Loft olsun"
            };

            ThemeStateResponse? last = null;
            foreach (string p in prompts)
            {
                last = await _themeService.GenerateAndApplyAsync(p, "builtin", null);
            }

            Assert.NotNull(last);
            Assert.Equal(5, last!.History.Count);
            Assert.False(last.IsDefault);
            Assert.Equal("Fatih Loft", last.ActiveTheme.BrandTitle);
            Assert.Equal(1, last.History.Count(h => h.IsActive));

            // Restore an older entry from the 5-item history
            var oldest = last.History.Last();
            var restored = await _themeService.RestoreHistoryAsync(oldest.Id);
            Assert.NotNull(restored);
            Assert.Equal(oldest.ThemeName, restored!.ActiveTheme.Name);
            Assert.False(restored.IsDefault);

            // Reset to default Atelier theme (history preserved so user can still restore)
            var reset = await _themeService.ResetToDefaultAsync();
            Assert.True(reset.IsDefault);
            Assert.Equal("Atelier Warm Day", reset.ActiveTheme.Name);
            Assert.Equal("top", reset.ActiveTheme.NavLayout);
            Assert.Equal("topbar", reset.ActiveTheme.AddDevicePosition);
            Assert.Equal(5, reset.History.Count);
            Assert.All(reset.History, h => Assert.False(h.IsActive));
        }

        [Fact]
        public async Task LayoutCommands_MoveButtonsSwitchNavAndReorderSectionsSafely()
        {
            var res = await _themeService.GenerateAndApplyAsync(
                "Sol menü, sağ altta yüzen add device, liste görünümü, cihazlar en üstte, enerjiyi gizle",
                "builtin",
                null);

            Assert.Equal("sidebar-left", res.ActiveTheme.NavLayout);
            Assert.Equal("floating-right", res.ActiveTheme.AddDevicePosition);
            Assert.Equal("list", res.ActiveTheme.GridLayout);
            Assert.Equal("filters,devices,scenes,hero", res.ActiveTheme.SectionOrder);
            Assert.False(res.ActiveTheme.ShowEnergy);
        }

        [Fact]
        public void SanitizeCss_BlocksUnsafeDirectivesWhilePreservingSafeLayoutCss()
        {
            string dirty = "@import url('https://evil.com/x.css'); <script>alert(1)</script> .kpi-clock { order: -1; border: 2px solid gold; background: url(https://evil.com/img); }";
            string clean = AiThemeService.SanitizeCss(dirty);

            Assert.DoesNotContain("@import", clean);
            Assert.DoesNotContain("<script>", clean);
            Assert.DoesNotContain("https://evil.com", clean);
            Assert.Contains(".kpi-clock", clean);
            Assert.Contains("order: -1", clean);
        }

        [Fact]
        public async Task Gemini_503HighDemand_FailsOverAcrossDiverseTiers()
        {
            var requestedModels = new List<string>();
            var handler = new StubHttpMessageHandler(req =>
            {
                string url = req.RequestUri!.ToString();
                if (url.Contains("/v1beta/models?", StringComparison.OrdinalIgnoreCase))
                {
                    string modelsJson = "{\"models\":[" +
                        "{\"name\":\"models/gemini-3.8-flash\",\"supportedGenerationMethods\":[\"generateContent\"]}," +
                        "{\"name\":\"models/gemini-3.5-flash-lite\",\"supportedGenerationMethods\":[\"generateContent\"]}" +
                        "]}";
                    return JsonResponse(HttpStatusCode.OK, modelsJson);
                }

                requestedModels.Add(url);
                if (url.Contains("gemini-3.8-flash", StringComparison.OrdinalIgnoreCase))
                {
                    return JsonResponse(HttpStatusCode.ServiceUnavailable,
                        "{\"error\":{\"message\":\"This model is currently experiencing high demand.\"}}");
                }

                string okPayload = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"name\\\":\\\"Midnight Neon\\\",\\\"baseMode\\\":\\\"dark\\\",\\\"summary\\\":\\\"Switched to dark neon\\\"}\"}]}}]}";
                return JsonResponse(HttpStatusCode.OK, okPayload);
            });

            var svc = new AiThemeService(_db, new HttpClient(handler));
            ThemeStateResponse state = await svc.GenerateAndApplyAsync(
                "karanlık neon tema yap",
                "gemini",
                "fake-key-failover-test-" + Guid.NewGuid().ToString("N"));

            Assert.Equal("gemini-3.5-flash-lite", state.ModelUsed);
            Assert.Equal("Midnight Neon", state.ActiveTheme.Name);
            Assert.Equal("dark", state.ActiveTheme.BaseMode);
            Assert.Equal(2, requestedModels.Count);
        }

        [Fact]
        public async Task Gemini_AllModels503_FallsBackGracefullyToBuiltInEngine()
        {
            var handler = new StubHttpMessageHandler(req =>
            {
                string url = req.RequestUri!.ToString();
                if (url.Contains("/v1beta/models?", StringComparison.OrdinalIgnoreCase))
                {
                    string modelsJson = "{\"models\":[" +
                        "{\"name\":\"models/gemini-3.8-flash\",\"supportedGenerationMethods\":[\"generateContent\"]}," +
                        "{\"name\":\"models/gemini-3.5-flash-lite\",\"supportedGenerationMethods\":[\"generateContent\"]}" +
                        "]}";
                    return JsonResponse(HttpStatusCode.OK, modelsJson);
                }

                return JsonResponse(HttpStatusCode.ServiceUnavailable,
                    "{\"error\":{\"message\":\"This model is currently experiencing high demand.\"}}");
            });

            var svc = new AiThemeService(_db, new HttpClient(handler));
            ThemeStateResponse state = await svc.GenerateAndApplyAsync(
                "cyberpunk neon karanlık tema",
                "gemini",
                "fake-key-all503-test-" + Guid.NewGuid().ToString("N"));

            Assert.Equal("fallback (503)", state.ModelUsed);
            Assert.Equal("dark", state.ActiveTheme.BaseMode);
            Assert.Contains("503", state.ActiveTheme.Summary);
        }

        [Fact]
        public async Task Gemini_InvalidApiKey403_ThrowsInvalidOperationException()
        {
            var handler = new StubHttpMessageHandler(req =>
            {
                string url = req.RequestUri!.ToString();
                if (url.Contains("/v1beta/models?", StringComparison.OrdinalIgnoreCase))
                {
                    return JsonResponse(HttpStatusCode.Forbidden, "{\"error\":{\"message\":\"API key not valid.\"}}");
                }

                return JsonResponse(HttpStatusCode.Forbidden, "{\"error\":{\"message\":\"API key not valid.\"}}");
            });

            var svc = new AiThemeService(_db, new HttpClient(handler));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.GenerateAndApplyAsync(
                    "dark theme",
                    "gemini",
                    "fake-key-invalid-test-" + Guid.NewGuid().ToString("N")));
        }

        [Fact]
        public async Task Gemini_400InvalidArgumentOnThinkingConfig_RetriesWithoutThinkingAndSucceeds()
        {
            int attemptsOnLite = 0;
            var handler = new StubHttpMessageHandler(req =>
            {
                string url = req.RequestUri!.ToString();
                if (url.Contains("/v1beta/models?", StringComparison.OrdinalIgnoreCase))
                {
                    string modelsJson = "{\"models\":[" +
                        "{\"name\":\"models/gemini-flash-lite-latest\",\"supportedGenerationMethods\":[\"generateContent\"]}" +
                        "]}";
                    return JsonResponse(HttpStatusCode.OK, modelsJson);
                }

                attemptsOnLite++;
                string body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                if (body.Contains("thinkingConfig", StringComparison.Ordinal))
                {
                    return JsonResponse(HttpStatusCode.BadRequest,
                        "{\"error\":{\"message\":\"Request contains an invalid argument.\"}}");
                }

                string okPayload = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"name\\\":\\\"Lite Dark\\\",\\\"baseMode\\\":\\\"dark\\\",\\\"summary\\\":\\\"Worked without thinkingConfig\\\"}\"}]}}]}";
                return JsonResponse(HttpStatusCode.OK, okPayload);
            });

            var svc = new AiThemeService(_db, new HttpClient(handler));
            ThemeStateResponse state = await svc.GenerateAndApplyAsync(
                "karanlık tema yap",
                "gemini",
                "fake-key-lite400-test-" + Guid.NewGuid().ToString("N"));

            Assert.Equal(2, attemptsOnLite);
            Assert.Equal("gemini-flash-lite-latest", state.ModelUsed);
            Assert.Equal("Lite Dark", state.ActiveTheme.Name);
        }

        [Fact]
        public async Task SearchRealPhoto_PrefersRelevantWidescreenPhotoOverGiantUnrelatedImageAndRotatesOnRetry()
        {
            var handler = new StubHttpMessageHandler(_ =>
            {
                string openverseJson = "{\"results\":[" +
                    "{\"title\":\"Two people walking up pink stairs\",\"width\":4000,\"height\":3000,\"url\":\"https://example.com/stairs-legs.jpg\"}," +
                    "{\"title\":\"Futuristic cyberpunk city at night with neon skyscrapers\",\"width\":1280,\"height\":720,\"url\":\"https://example.com/cyberpunk-city-1.jpg\"}," +
                    "{\"title\":\"Cyberpunk neon city street rainy night\",\"width\":1280,\"height\":720,\"url\":\"https://example.com/cyberpunk-city-2.jpg\"}" +
                    "]}";
                return JsonResponse(HttpStatusCode.OK, openverseJson);
            });

            var svc = new AiThemeService(_db, new HttpClient(handler));
            string uniqueQuery = "cyberpunk city night neon " + Guid.NewGuid().ToString("N").Substring(0, 6);

            string? first = await svc.SearchRealPhotoAsync(uniqueQuery);
            string? second = await svc.SearchRealPhotoAsync(uniqueQuery, excludeUrl: first);

            Assert.Equal("https://example.com/cyberpunk-city-1.jpg", first);
            Assert.Equal("https://example.com/cyberpunk-city-2.jpg", second);
        }

        [Fact]
        public void AnalyzeImageGenerationRisk_RoutesHighLatencyOrComplexPromptsToStockDatabase()
        {
            var (okSimple, _) = AiThemeService.AnalyzeImageGenerationRisk(
                "modern villa", "modern luxury villa pool", "gemini", "test-key-risk-1", "auto", themeElapsedMs: 1200);
            Assert.True(okSimple);

            var (okSlow, slowReason) = AiThemeService.AnalyzeImageGenerationRisk(
                "modern villa", "modern luxury villa pool", "gemini", "test-key-risk-1", "auto", themeElapsedMs: 14000);
            Assert.False(okSlow);
            Assert.Contains("timeout", slowReason, StringComparison.OrdinalIgnoreCase);

            var (okComplex, complexReason) = AiThemeService.AnalyzeImageGenerationRisk(
                "kalabalık bir meydanda yüzlerce insan ve detaylı harita çiz", "crowded plaza map", "gemini", "test-key-risk-1", "auto", themeElapsedMs: 800);
            Assert.False(okComplex);
            Assert.Contains("stock", complexReason, StringComparison.OrdinalIgnoreCase);

            var (okStockMode, _) = AiThemeService.AnalyzeImageGenerationRisk(
                "modern villa", "modern luxury villa pool", "gemini", "test-key-risk-1", "stock", themeElapsedMs: 500);
            Assert.False(okStockMode);
        }

        [Fact]
        public async Task HybridImage_GeneratesWithGeminiSavesToDiskAndReusesFromDbCache()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "smarthome-img-test-" + Guid.NewGuid().ToString("N"));
            int imageGenCalls = 0;

            try
            {
                byte[] fakePng = new byte[256];
                fakePng[0] = 0x89; fakePng[1] = 0x50; fakePng[2] = 0x4E; fakePng[3] = 0x47;
                string fakeB64 = Convert.ToBase64String(fakePng);

                var handler = new StubHttpMessageHandler(req =>
                {
                    string url = req.RequestUri!.ToString();
                    if (url.Contains("/v1beta/models?", StringComparison.OrdinalIgnoreCase))
                    {
                        string modelsJson = "{\"models\":[" +
                            "{\"name\":\"models/gemini-3.5-flash-lite\",\"supportedGenerationMethods\":[\"generateContent\"]}," +
                            "{\"name\":\"models/gemini-2.5-flash-image\",\"supportedGenerationMethods\":[\"generateContent\"]}" +
                            "]}";
                        return JsonResponse(HttpStatusCode.OK, modelsJson);
                    }

                    if (url.Contains("gemini-2.5-flash-image:generateContent", StringComparison.OrdinalIgnoreCase))
                    {
                        imageGenCalls++;
                        string imgResp = "{\"candidates\":[{\"content\":{\"parts\":[{\"inlineData\":{\"mimeType\":\"image/png\",\"data\":\"" + fakeB64 + "\"}}]}}]}";
                        return JsonResponse(HttpStatusCode.OK, imgResp);
                    }

                    if (url.Contains("openverse.org", StringComparison.OrdinalIgnoreCase))
                    {
                        string ov = "{\"results\":[{\"title\":\"Modern luxury villa pool\",\"width\":1280,\"height\":720,\"url\":\"https://example.com/villa-stock.jpg\"}]}";
                        return JsonResponse(HttpStatusCode.OK, ov);
                    }

                    string themeResp = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"name\\\":\\\"Villa Sunset\\\",\\\"baseMode\\\":\\\"dark\\\",\\\"backgroundImageQuery\\\":\\\"modern luxury villa pool\\\",\\\"summary\\\":\\\"Modern villa theme\\\"}\"}]}}]}";
                    return JsonResponse(HttpStatusCode.OK, themeResp);
                });

                var svc = new AiThemeService(_db, new HttpClient(handler), tempDir);
                string key = "fake-hybrid-gen-key-" + Guid.NewGuid().ToString("N");

                // First call generates custom AI artwork on disk
                ThemeStateResponse first = await svc.GenerateAndApplyAsync("modern havuzlu villa arka plan", "gemini", key, imageMode: "auto");
                Assert.Equal(1, imageGenCalls);
                Assert.StartsWith("/generated-bg/bg-", first.ActiveTheme.BackgroundImageUrl);
                Assert.Contains("ai-generated", first.ImageSource ?? string.Empty);
                Assert.True(File.Exists(Path.Combine(tempDir, Path.GetFileName(first.ActiveTheme.BackgroundImageUrl))));

                // Reset to default theme, then ask for modern villa again -> should reuse cached DB image (0 extra image gen calls!)
                await svc.ResetToDefaultAsync();
                ThemeStateResponse second = await svc.GenerateAndApplyAsync("modern havuzlu villa tema", "gemini", key, imageMode: "auto");
                Assert.Equal(1, imageGenCalls);
                Assert.Equal("ai-cache (db)", second.ImageSource);
                Assert.Equal(first.ActiveTheme.BackgroundImageUrl, second.ActiveTheme.BackgroundImageUrl);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public async Task HybridImage_Quota429OnAiImage_FallsBackCleanlyToOpenverseStock()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "smarthome-img-429-" + Guid.NewGuid().ToString("N"));
            try
            {
                var handler = new StubHttpMessageHandler(req =>
                {
                    string url = req.RequestUri!.ToString();
                    if (url.Contains("/v1beta/models?", StringComparison.OrdinalIgnoreCase))
                    {
                        string modelsJson = "{\"models\":[" +
                            "{\"name\":\"models/gemini-3.5-flash-lite\",\"supportedGenerationMethods\":[\"generateContent\"]}," +
                            "{\"name\":\"models/gemini-2.5-flash-image\",\"supportedGenerationMethods\":[\"generateContent\"]}" +
                            "]}";
                        return JsonResponse(HttpStatusCode.OK, modelsJson);
                    }

                    if (url.Contains("gemini-2.5-flash-image:generateContent", StringComparison.OrdinalIgnoreCase))
                    {
                        return JsonResponse(HttpStatusCode.TooManyRequests, "{\"error\":{\"message\":\"Quota exceeded\"}}");
                    }

                    if (url.Contains("openverse.org", StringComparison.OrdinalIgnoreCase))
                    {
                        string ov = "{\"results\":[{\"title\":\"Modern glass villa pool nature\",\"width\":1280,\"height\":720,\"url\":\"https://example.com/fallback-villa.jpg\"}]}";
                        return JsonResponse(HttpStatusCode.OK, ov);
                    }

                    string themeResp = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"name\\\":\\\"Villa Glass\\\",\\\"baseMode\\\":\\\"dark\\\",\\\"backgroundImageQuery\\\":\\\"modern glass villa pool\\\",\\\"summary\\\":\\\"Villa glass\\\"}\"}]}}]}";
                    return JsonResponse(HttpStatusCode.OK, themeResp);
                });

                var svc = new AiThemeService(_db, new HttpClient(handler), tempDir);
                string key = "fake-hybrid-429-key-" + Guid.NewGuid().ToString("N");

                ThemeStateResponse res = await svc.GenerateAndApplyAsync("modern villa fotoğrafı", "gemini", key, imageMode: "auto");

                Assert.Equal("stock-openverse", res.ImageSource);
                Assert.Equal("https://example.com/fallback-villa.jpg", res.ActiveTheme.BackgroundImageUrl);
                Assert.Contains("429", res.ImageDecisionReason ?? string.Empty);
                Assert.NotEmpty(res.PhotoCandidates);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Fact]
        public async Task SwapClockWithActivity_SetsExactOneToOneSwapWithoutMovingOtherKpis()
        {
            var handler = new StubHttpMessageHandler(_ =>
                JsonResponse(HttpStatusCode.TooManyRequests, "{\"detail\":\"throttled\"}"));

            var svc = new AiThemeService(_db, new HttpClient(handler));
            ThemeStateResponse res = await svc.GenerateAndApplyAsync(
                "Arka plan bahçeli villa olsun aynı zamanda saat kısmını home activity kısmıyla değiştir",
                "builtin",
                null);

            Assert.True(res.ActiveTheme.SwapClockActivity);
            Assert.Equal("activity,energy,kpis", res.ActiveTheme.HeroOrder);
            Assert.Equal("devices,active,rooms,clock", res.ActiveTheme.KpiOrder);
            Assert.Contains("images.unsplash.com/photo-", res.ActiveTheme.BackgroundImageUrl);
            Assert.True(res.PhotoCandidates.Count >= 4);
        }

        [Fact]
        public void Sanitize_EnforcesWcagContrastAndBlocksLayoutBreakingCss()
        {
            var broken = new UiThemeConfig
            {
                BgCard = "#FFFFFF",
                InkPrimary = "#F8F8F8",
                InkSecondary = "#EEEEEE",
                CustomCss = ".hero-strip { grid-template-areas: 'a b'; position: fixed; z-index: 9999; display: none; box-shadow: 0 0 12px cyan; }"
            };

            UiThemeConfig safe = AiThemeService.Sanitize(broken);

            Assert.Equal("#1B1815", safe.InkPrimary);
            Assert.DoesNotContain("grid-template-areas", safe.CustomCss);
            Assert.DoesNotContain("position", safe.CustomCss);
            Assert.DoesNotContain("z-index", safe.CustomCss);
            Assert.DoesNotContain("display", safe.CustomCss);
            Assert.Contains("box-shadow: 0 0 12px cyan", safe.CustomCss);
        }

        [Fact]
        public async Task PartialGeminiJson_PreservesExistingDarkModeAndLayoutInsteadOfResettingToDefaults()
        {
            // First put user on dark sidebar theme
            await _themeService.GenerateAndApplyAsync("Neon cyberpunk dark, sol menü", "builtin", null);

            // Simulate Gemini returning ONLY the changed property in partial JSON
            var handler = new StubHttpMessageHandler(req =>
            {
                string url = req.RequestUri!.ToString();
                if (url.Contains("/v1beta/models?", StringComparison.OrdinalIgnoreCase))
                {
                    return JsonResponse(HttpStatusCode.OK, "{\"models\":[{\"name\":\"models/gemini-3.5-flash-lite\",\"supportedGenerationMethods\":[\"generateContent\"]}]}");
                }
                string partial = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"swapClockActivity\\\":true,\\\"summary\\\":\\\"Swapped clock and activity\\\"}\"}]}}]}";
                return JsonResponse(HttpStatusCode.OK, partial);
            });

            var svc = new AiThemeService(_db, new HttpClient(handler));
            ThemeStateResponse res = await svc.GenerateAndApplyAsync(
                "saat ile home activity yer değiştir",
                "gemini",
                "fake-partial-json-key-" + Guid.NewGuid().ToString("N"));

            Assert.True(res.ActiveTheme.SwapClockActivity);
            Assert.Equal("dark", res.ActiveTheme.BaseMode);
            Assert.Equal("sidebar-left", res.ActiveTheme.NavLayout);
            Assert.Equal("#0B0816", res.ActiveTheme.BgCanvas);
        }

        [Fact]
        public async Task BuiltInVibeSwitch_PreservesLayoutAndSupportsPhotoRemoval()
        {
            var handler = new StubHttpMessageHandler(_ => JsonResponse(HttpStatusCode.TooManyRequests, "{}"));
            var svc = new AiThemeService(_db, new HttpClient(handler));

            await svc.GenerateAndApplyAsync("Arka plan bahçeli villa olsun, sol menü, saat ile home activity yer değiştir", "builtin", null);
            ThemeStateResponse afterVibe = await svc.GenerateAndApplyAsync("cyberpunk neon tema yap", "builtin", null);

            Assert.Equal("sidebar-left", afterVibe.ActiveTheme.NavLayout);
            Assert.True(afterVibe.ActiveTheme.SwapClockActivity);
            Assert.Equal("dark", afterVibe.ActiveTheme.BaseMode);

            ThemeStateResponse afterRemove = await svc.GenerateAndApplyAsync("fotoğrafı kaldır", "builtin", null);
            Assert.Equal(string.Empty, afterRemove.ActiveTheme.BackgroundImageUrl);
            Assert.Equal("none", afterRemove.ActiveTheme.BackgroundScene);

            // Turkish word "yüzen" (floating) must NOT accidentally trigger "zen" (Kyoto Zen Garden) theme!
            ThemeStateResponse afterFloating = await svc.GenerateAndApplyAsync("sağ altta yüzen add device, dock alt menü", "builtin", null);
            Assert.Equal("dark", afterFloating.ActiveTheme.BaseMode);
            Assert.Equal("Neon Cyberpunk", afterFloating.ActiveTheme.Name);
            Assert.Equal("floating-right", afterFloating.ActiveTheme.AddDevicePosition);
            Assert.Equal("dock-bottom", afterFloating.ActiveTheme.NavLayout);
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json)
        {
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        private sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

            public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
            {
                _responder = responder;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(_responder(request));
            }
        }
    }
}
