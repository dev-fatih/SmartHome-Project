using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SmartHome.Core.Data;

namespace SmartHome.Core.Services
{
    public sealed class ThemeHistoryItem
    {
        public int Id { get; set; }
        public string ThemeName { get; set; } = string.Empty;
        public string Prompt { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public UiThemeConfig Config { get; set; } = UiThemeConfig.CreateDefault();
    }

    public sealed class ThemeStateResponse
    {
        public UiThemeConfig ActiveTheme { get; set; } = UiThemeConfig.CreateDefault();
        public bool IsDefault { get; set; } = true;
        public long? ElapsedMs { get; set; }
        public string? ModelUsed { get; set; }
        public string? ImageSource { get; set; }
        public string? ImageDecisionReason { get; set; }
        public IReadOnlyList<string> PhotoCandidates { get; set; } = Array.Empty<string>();
        public IReadOnlyList<ThemeHistoryItem> History { get; set; } = Array.Empty<ThemeHistoryItem>();
    }

    public sealed class AiThemeService
    {
        public const int MaxHistoryCount = 5;

        private static readonly Regex HexRegex = new Regex("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static readonly HashSet<string> AllowedFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Space Grotesk", "Plus Jakarta Sans", "Playfair Display", "JetBrains Mono", "Sora", "Fraunces", "Outfit", "DM Sans"
        };

        private static readonly HashSet<string> AllowedCardStyles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ceramic", "glass", "minimal", "brutalist", "clay"
        };

        private static readonly HashSet<string> AllowedRadiusStyles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "sharp", "balanced", "pill"
        };

        private static readonly HashSet<string> AllowedDensities = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "compact", "comfortable", "spacious"
        };

        private static readonly HashSet<string> AllowedAnimations = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "calm", "lively", "none"
        };

        private static readonly HashSet<string> AllowedAmbient = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "sunbeams", "aurora", "dots", "grid", "solid"
        };

        private static readonly HashSet<string> AllowedBackgroundScenes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "none", "villa-nature", "ocean-villa", "mountain-cabin", "tokyo-night", "desert-modern"
        };

        private static readonly Regex LocalGeneratedBgRegex = new Regex("^/generated-bg/[a-zA-Z0-9_-]+\\.(png|jpg|jpeg|webp)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly ConcurrentDictionary<string, (List<string> Models, DateTime CachedAtUtc)> GeminiModelCache = new();
        private static readonly ConcurrentDictionary<string, (List<string> Models, DateTime CachedAtUtc)> GeminiImageModelCache = new();
        private static readonly ConcurrentDictionary<string, string> LastWorkingGeminiModelByKey = new();
        private static readonly ConcurrentDictionary<string, (DateTime UntilUtc, string Reason)> ImageGenCooldownByKey = new();
        private static readonly ConcurrentDictionary<string, (List<string> Urls, DateTime CachedAtUtc)> PhotoQueryCache = new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _openverseBlockedUntilUtc = DateTime.MinValue;

        public static void ResetRateLimitState() => _openverseBlockedUntilUtc = DateTime.MinValue;

        private static readonly HashSet<string> AllowedNavLayouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "top", "sidebar-left", "dock-bottom"
        };

        private static readonly HashSet<string> AllowedAddPositions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "topbar", "floating-right", "floating-left", "above-grid"
        };

        private static readonly HashSet<string> AllowedGridLayouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "auto", "2-col", "3-col", "list"
        };

        private static readonly string[] ValidSections = { "hero", "scenes", "filters", "devices" };
        private static readonly string[] ValidHeroItems = { "activity", "energy", "kpis" };
        private static readonly string[] ValidKpiItems = { "devices", "active", "rooms", "clock" };

        private const string SystemPrompt = @"You are an expert UI theme and layout designer for a smart home control hub.
Return ONLY a valid JSON object matching this exact schema (no markdown, no explanation):
{
  ""name"": ""Short creative theme name (max 30 chars)"",
  ""summary"": ""1 short sentence summarizing the exact change made for the user"",
  ""brandTitle"": ""Home title (max 32 chars, keep current unless user asks to change)"",
  ""baseMode"": ""light"" or ""dark"",
  ""bgCanvas"": ""#RRGGBB page background"",
  ""bgCard"": ""#RRGGBB card surface (high contrast with inkPrimary)"",
  ""bgRecessed"": ""#RRGGBB inner recessed panel"",
  ""inkPrimary"": ""#RRGGBB primary text (WCAG AA contrast against bgCard)"",
  ""inkSecondary"": ""#RRGGBB muted text"",
  ""brandPrimary"": ""#RRGGBB primary accent color"",
  ""brandSage"": ""#RRGGBB secondary/active accent color"",
  ""sunbeam1"": ""#RRGGBB ambient orb 1"",
  ""sunbeam2"": ""#RRGGBB ambient orb 2"",
  ""sunbeam3"": ""#RRGGBB ambient orb 3"",
  ""fontDisplay"": one of [""Space Grotesk"",""Plus Jakarta Sans"",""Playfair Display"",""JetBrains Mono"",""Sora"",""Fraunces"",""Outfit"",""DM Sans""],
  ""fontBody"": one of [""Plus Jakarta Sans"",""DM Sans"",""Outfit"",""Sora"",""JetBrains Mono""],
  ""cardStyle"": one of [""ceramic"",""glass"",""minimal"",""brutalist"",""clay""],
  ""radiusStyle"": one of [""sharp"",""balanced"",""pill""],
  ""density"": one of [""compact"",""comfortable"",""spacious""],
  ""animationLevel"": one of [""calm"",""lively"",""none""],
  ""ambientStyle"": one of [""sunbeams"",""aurora"",""dots"",""grid"",""solid""],
  ""backgroundScene"": one of [""none"",""villa-nature"",""ocean-villa"",""mountain-cabin"",""tokyo-night"",""desert-modern""],
  ""backgroundImageQuery"": ""Optional 2-4 word English photography search query (e.g. 'cyberpunk neon city night', 'luxury modern villa forest') to fetch a REAL HD photograph from the internet, or empty string for none"",
  ""backgroundImageUrl"": ""Keep current URL if user did not ask to change photo, or empty string when using backgroundImageQuery or removing photo"",
  ""navLayout"": one of [""top"",""sidebar-left"",""dock-bottom""],
  ""addDevicePosition"": one of [""topbar"",""floating-right"",""floating-left"",""above-grid""],
  ""gridLayout"": one of [""auto"",""2-col"",""3-col"",""list""],
  ""sectionOrder"": comma-separated order of [""hero"",""scenes"",""filters"",""devices""],
  ""heroOrder"": comma-separated order of [""activity"",""energy"",""kpis""],
  ""kpiOrder"": comma-separated order of [""devices"",""active"",""rooms"",""clock""],
  ""swapClockActivity"": true or false (when true, swaps ONLY the Clock tile into the big Home Activity card slot and puts Home Activity into the small Clock tile slot, leaving Devices/Active/Rooms untouched),
  ""showHero"": true or false,
  ""showScenes"": true or false,
  ""showEnergy"": true or false,
  ""customCss"": ""Optional safe CSS overrides (no @import, no url(), max 3500 chars) for fine-grained styling/layout tweaks.""
}

Key DOM selectors you can style or reorder in customCss if needed:
- .topbar, .brand, .search-box, .topbar-actions, #openAddModalBtn, #openAiStudioBtn, #openAddTypeModalBtn
- .hero-strip (CSS Grid containing [data-hero-item='activity'] .hero-pulse-card, [data-hero-item='energy'] .energy-card, [data-hero-item='kpis'] .kpi-cluster)
- .kpi-cluster (CSS Grid containing .kpi-devices, .kpi-active, .kpi-rooms, .kpi-clock)
- .scenes-section, .scene-card, .room-bar, .filter-bar, .devices-grid, .device-card, .visual-stage, .power-switch

Rules:
- Keep ALL unchanged properties identical to the Current theme JSON unless the user explicitly asks to change them!
- If the user asks to swap Clock with Home Activity (e.g. 'saat kısmını home activity ile değiştir' / 'swap clock with home activity'), set swapClockActivity to true, keep heroOrder as ""activity,energy,kpis"", and leave customCss empty (NEVER write grid-template-areas or grid-area in customCss — swapClockActivity handles the 1-to-1 DOM swap natively!).
- Whenever the user asks for a realistic photograph background (e.g. 'cyberpunk şehir fotoğrafı', 'bahçeli villa', 'real photo of a villa', 'ocean sunset photo', 'forest'), ALWAYS set backgroundImageQuery to a clean 2-4 word English photo search query (like 'cyberpunk neon city night' or 'modern villa garden pool'), set backgroundScene to 'none', set backgroundImageUrl to '', and set cardStyle to 'glass' so the real photograph shines through cleanly!
- Only use backgroundScene (vector art) if the user specifically asks for an illustration/drawing.
- If the user asks for something impossible (like deleting built-in scenes or moving buttons into unrelated data lists), be honest in 'summary' rather than pretending it worked.
- Keep customCss short (under 500 chars) and ONLY for visual polish (colors, gradients, borders, glows, shadows). NEVER write display:none, position, z-index, grid-template-areas, grid-area, grid-template-columns, or width/height hacks in customCss — use the structured layout fields instead! Never generate inline SVG data URIs.";

        private readonly SmartHomeDbContext _db;
        private readonly HttpClient _http;
        private readonly string? _generatedImagesDir;

        public AiThemeService(SmartHomeDbContext db, HttpClient? httpClient = null, string? generatedImagesDirectory = null)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            _generatedImagesDir = string.IsNullOrWhiteSpace(generatedImagesDirectory) ? null : generatedImagesDirectory;
        }

        public async Task<ThemeStateResponse> GetStateAsync(CancellationToken ct = default)
        {
            List<UiThemeHistoryEntity> rows = await _db.ThemeHistory
                .AsNoTracking()
                .OrderByDescending(h => h.CreatedAtUtc)
                .ThenByDescending(h => h.Id)
                .Take(MaxHistoryCount)
                .ToListAsync(ct);

            UiThemeHistoryEntity? activeRow = rows.FirstOrDefault(r => r.IsActive);
            UiThemeConfig activeConfig = activeRow != null
                ? Sanitize(UiThemeConfig.FromJson(activeRow.ConfigJson))
                : UiThemeConfig.CreateDefault();

            return new ThemeStateResponse
            {
                ActiveTheme = activeConfig,
                IsDefault = activeRow == null,
                History = rows.Select(ToHistoryItem).ToList()
            };
        }

        public async Task<ThemeStateResponse> GenerateAndApplyAsync(
            string prompt,
            string? provider,
            string? apiKey,
            CancellationToken ct = default,
            string? imageMode = "auto")
        {
            if (string.IsNullOrWhiteSpace(prompt))
            {
                throw new ArgumentException("Please describe the UI style you want.", nameof(prompt));
            }

            string cleanPrompt = prompt.Trim();
            if (cleanPrompt.Length > 500)
            {
                cleanPrompt = cleanPrompt.Substring(0, 500);
            }

            string normalizedImageMode = (imageMode ?? "auto").Trim().ToLowerInvariant();
            if (normalizedImageMode != "ai" && normalizedImageMode != "stock")
            {
                normalizedImageMode = "auto";
            }

            ThemeStateResponse currentState = await GetStateAsync(ct);
            string normalizedProvider = (provider ?? "auto").Trim().ToLowerInvariant();
            string? resolvedKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();

            // Resolve provider + optional environment key fallback
            if (normalizedProvider == "auto")
            {
                if (!string.IsNullOrEmpty(resolvedKey))
                {
                    normalizedProvider = resolvedKey.StartsWith("sk-", StringComparison.Ordinal) ? "openai" : "gemini";
                }
                else if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY")))
                {
                    normalizedProvider = "gemini";
                    resolvedKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
                }
                else if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENAI_API_KEY")))
                {
                    normalizedProvider = "openai";
                    resolvedKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
                }
                else
                {
                    normalizedProvider = "builtin";
                }
            }
            else if (normalizedProvider == "gemini" && string.IsNullOrEmpty(resolvedKey))
            {
                resolvedKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
            }
            else if (normalizedProvider == "openai" && string.IsNullOrEmpty(resolvedKey))
            {
                resolvedKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            }

            Stopwatch sw = Stopwatch.StartNew();
            UiThemeConfig generated;
            string usedProvider;
            string modelUsed;

            if (normalizedProvider == "gemini" && !string.IsNullOrEmpty(resolvedKey))
            {
                try
                {
                    (generated, modelUsed) = await GenerateWithGeminiAsync(cleanPrompt, currentState.ActiveTheme, resolvedKey, ct);
                    usedProvider = "gemini";
                }
                catch (TransientAiException ex)
                {
                    // All Gemini models are temporarily overloaded (503/429/timeout) -> graceful fallback
                    generated = GenerateBuiltIn(cleanPrompt, currentState.ActiveTheme);
                    generated.Summary = string.IsNullOrWhiteSpace(generated.Summary)
                        ? $"Gemini is temporarily overloaded ({ex.StatusCodeLabel}) — applied with Built-in Engine."
                        : $"{generated.Summary} (Built-in fallback: Gemini {ex.StatusCodeLabel})";
                    usedProvider = "builtin-fallback";
                    modelUsed = $"fallback ({ex.StatusCodeLabel})";
                }
            }
            else if (normalizedProvider == "openai" && !string.IsNullOrEmpty(resolvedKey))
            {
                generated = await GenerateWithOpenAiAsync(cleanPrompt, currentState.ActiveTheme, resolvedKey, ct);
                usedProvider = "openai";
                modelUsed = "gpt-4o-mini";
            }
            else if (normalizedProvider == "gemini" || normalizedProvider == "openai")
            {
                throw new ArgumentException($"Please provide a valid {normalizedProvider.ToUpperInvariant()} API key, or switch provider to 'Built-in Smart Engine'.");
            }
            else
            {
                generated = GenerateBuiltIn(cleanPrompt, currentState.ActiveTheme);
                usedProvider = "builtin";
                modelUsed = "builtin-nlp";
            }

            // Safety net: handle explicit Clock <-> Home Activity swap or restore requests deterministically
            if (ContainsAny(cleanPrompt, "clock", "saat") && ContainsAny(cleanPrompt, "activity", "aktivite"))
            {
                if (ContainsAny(cleanPrompt, "geri al", "eski haline", "restore", "undo", "normal"))
                {
                    generated.SwapClockActivity = false;
                    generated.HeroOrder = "activity,energy,kpis";
                    generated.KpiOrder = "devices,active,rooms,clock";
                }
                else if (ContainsAny(cleanPrompt, "değiş", "degis", "swap", "yer", "switch"))
                {
                    generated.SwapClockActivity = !currentState.ActiveTheme.SwapClockActivity || !ContainsAny(cleanPrompt, "tekrar");
                    generated.HeroOrder = "activity,energy,kpis";
                    generated.KpiOrder = "devices,active,rooms,clock";
                }
            }

            // Safety net: explicit photo removal commands
            if (ContainsAny(cleanPrompt, "fotoğrafı kaldır", "fotografi kaldir", "arka planı kaldır", "arkaplani kaldir", "resmi kaldır", "remove background", "remove photo", "no photo", "düz arka plan"))
            {
                generated.BackgroundImageUrl = string.Empty;
                generated.BackgroundImageQuery = string.Empty;
                generated.BackgroundScene = "none";
            }

            long themeElapsedMs = sw.ElapsedMilliseconds;
            string? imageSource = null;
            string? imageReason = null;
            List<string> photoCandidates = new List<string>();

            // Hybrid Background Image Resolution: Local DB Cache -> Risk/Quota Analyzer -> Gemini Image Gen -> Openverse Stock DB
            bool queryChanged = !string.IsNullOrWhiteSpace(generated.BackgroundImageQuery)
                && !string.Equals(generated.BackgroundImageQuery, currentState.ActiveTheme.BackgroundImageQuery, StringComparison.OrdinalIgnoreCase);
            bool userAskedPhoto = ContainsAny(cleanPrompt,
                "fotoğraf", "fotograf", "photo", "picture", "image", "resim",
                "arka plan", "arkaplan", "background", "wallpaper", "duvar kağıdı", "manzara", "villa", "başka", "another", "different");

            if (!string.IsNullOrWhiteSpace(generated.BackgroundImageQuery)
                && (string.IsNullOrWhiteSpace(generated.BackgroundImageUrl) || queryChanged || userAskedPhoto))
            {
                (string? resolvedPhotoUrl, string source, string reason, List<string> candidates) =
                    await ResolveHybridBackgroundImageAsync(
                        cleanPrompt,
                        generated.BackgroundImageQuery,
                        normalizedProvider,
                        resolvedKey,
                        normalizedImageMode,
                        themeElapsedMs,
                        currentState.ActiveTheme.BackgroundImageUrl,
                        ct);

                imageSource = source;
                imageReason = reason;
                photoCandidates = candidates;

                if (!string.IsNullOrWhiteSpace(resolvedPhotoUrl))
                {
                    generated.BackgroundImageUrl = resolvedPhotoUrl;
                    generated.BackgroundScene = "none";
                    if (generated.CardStyle == "ceramic")
                    {
                        generated.CardStyle = "glass";
                    }
                }
            }

            ThemeStateResponse saved = await SaveNewThemeAsync(generated, cleanPrompt, usedProvider, ct);
            sw.Stop();
            saved.ElapsedMs = sw.ElapsedMilliseconds;
            saved.ModelUsed = modelUsed;
            saved.ImageSource = imageSource;
            saved.ImageDecisionReason = imageReason;
            saved.PhotoCandidates = photoCandidates;
            return saved;
        }

        public async Task<ThemeStateResponse> SetActiveBackgroundAsync(string imageUrl, CancellationToken ct = default)
        {
            string safeUrl = CleanImageUrl(imageUrl);
            if (string.IsNullOrEmpty(safeUrl))
            {
                throw new ArgumentException("Invalid background image URL.", nameof(imageUrl));
            }

            List<UiThemeHistoryEntity> rows = await _db.ThemeHistory
                .OrderByDescending(h => h.CreatedAtUtc)
                .ThenByDescending(h => h.Id)
                .ToListAsync(ct);

            UiThemeHistoryEntity? active = rows.FirstOrDefault(r => r.IsActive);
            if (active != null)
            {
                UiThemeConfig cfg = Sanitize(UiThemeConfig.FromJson(active.ConfigJson));
                cfg.BackgroundImageUrl = safeUrl;
                cfg.BackgroundScene = "none";
                if (cfg.CardStyle == "ceramic") cfg.CardStyle = "glass";
                active.ConfigJson = cfg.ToJson();
                await _db.SaveChangesAsync(ct);
                return await GetStateAsync(ct);
            }

            UiThemeConfig def = UiThemeConfig.CreateDefault();
            def.Name = "Custom Backdrop";
            def.BackgroundImageUrl = safeUrl;
            def.BackgroundScene = "none";
            def.CardStyle = "glass";
            return await SaveNewThemeAsync(def, "Selected background photo", "stock", ct);
        }

        public async Task<ThemeStateResponse> SaveNewThemeAsync(
            UiThemeConfig config,
            string prompt,
            string provider,
            CancellationToken ct = default)
        {
            UiThemeConfig safe = Sanitize(config);

            List<UiThemeHistoryEntity> existing = await _db.ThemeHistory
                .OrderByDescending(h => h.CreatedAtUtc)
                .ThenByDescending(h => h.Id)
                .ToListAsync(ct);

            foreach (UiThemeHistoryEntity row in existing)
            {
                row.IsActive = false;
            }

            var entry = new UiThemeHistoryEntity
            {
                ThemeName = safe.Name,
                Prompt = (prompt ?? string.Empty).Trim(),
                Provider = string.IsNullOrWhiteSpace(provider) ? "builtin" : provider.Trim().ToLowerInvariant(),
                ConfigJson = safe.ToJson(),
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            _db.ThemeHistory.Add(entry);

            // Keep strictly the latest MaxHistoryCount (5) snapshots in history
            if (existing.Count >= MaxHistoryCount)
            {
                IEnumerable<UiThemeHistoryEntity> toPrune = existing.Skip(MaxHistoryCount - 1);
                _db.ThemeHistory.RemoveRange(toPrune);
            }

            _db.ActivityLogs.Add(new ActivityLogEntity
            {
                Category = "Theme",
                Action = "Applied",
                TargetName = safe.Name,
                Details = $"Applied UI theme '{safe.Name}' via {entry.Provider} ({safe.CardStyle}, {safe.BaseMode})",
                TimestampUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            return await GetStateAsync(ct);
        }

        public async Task<ThemeStateResponse?> RestoreHistoryAsync(int historyId, CancellationToken ct = default)
        {
            List<UiThemeHistoryEntity> all = await _db.ThemeHistory.ToListAsync(ct);
            UiThemeHistoryEntity? target = all.FirstOrDefault(h => h.Id == historyId);
            if (target == null)
            {
                return null;
            }

            foreach (UiThemeHistoryEntity row in all)
            {
                row.IsActive = row.Id == historyId;
            }

            _db.ActivityLogs.Add(new ActivityLogEntity
            {
                Category = "Theme",
                Action = "Restored",
                TargetName = target.ThemeName,
                Details = $"Restored UI theme '{target.ThemeName}' from history",
                TimestampUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            return await GetStateAsync(ct);
        }

        public async Task<ThemeStateResponse> ResetToDefaultAsync(CancellationToken ct = default)
        {
            List<UiThemeHistoryEntity> all = await _db.ThemeHistory.Where(h => h.IsActive).ToListAsync(ct);
            foreach (UiThemeHistoryEntity row in all)
            {
                row.IsActive = false;
            }

            _db.ActivityLogs.Add(new ActivityLogEntity
            {
                Category = "Theme",
                Action = "Reset",
                TargetName = "Atelier Warm Day",
                Details = "Reset UI appearance to default Atelier theme",
                TimestampUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            return await GetStateAsync(ct);
        }

        // ==================== Real AI Providers ====================

        private async Task<(UiThemeConfig Config, string ModelUsed)> GenerateWithGeminiAsync(
            string prompt,
            UiThemeConfig current,
            string apiKey,
            CancellationToken ct)
        {
            string keyFingerprint = ComputeKeyFingerprint(apiKey);
            List<string> candidateModels = new List<string>(await DiscoverGeminiModelsAsync(apiKey, keyFingerprint, ct));
            if (LastWorkingGeminiModelByKey.TryGetValue(keyFingerprint, out string? preferred) && !string.IsNullOrWhiteSpace(preferred))
            {
                candidateModels.RemoveAll(m => string.Equals(m, preferred, StringComparison.OrdinalIgnoreCase));
                candidateModels.Insert(0, preferred);
            }

            string payloadNoThinking = BuildGeminiPayload(prompt, current, disableThinking: true);
            string payloadStandard = BuildGeminiPayload(prompt, current, disableThinking: false);
            string lastError = "No compatible Gemini model responded in time.";
            int lastStatus = 503;

            // Ensure diverse model tiers are tried (so a 503 spike on one tier falls over to flash-lite / 2.5 / 2.0)
            List<string> diverseCandidates = SelectDiverseGeminiCandidates(candidateModels, maxCount: 6);
            Stopwatch totalBudget = Stopwatch.StartNew();

            foreach (string modelId in diverseCandidates)
            {
                if (totalBudget.Elapsed.TotalSeconds >= 45)
                {
                    break;
                }

                (bool ok, UiThemeConfig? result, int statusCode, string error) attempt =
                    await SendGeminiAttemptAsync(modelId, payloadNoThinking, current, apiKey, ct);

                // Many flash-lite / 2.0 models reject thinkingConfig with generic 400 "Request contains an invalid argument."
                if (!attempt.ok && attempt.statusCode == 400 && !IsInvalidApiKeyError(attempt.statusCode, attempt.error))
                {
                    attempt = await SendGeminiAttemptAsync(modelId, payloadStandard, current, apiKey, ct);
                }

                if (attempt.ok && attempt.result != null)
                {
                    LastWorkingGeminiModelByKey[keyFingerprint] = modelId;
                    return (attempt.result, modelId);
                }

                // Evict overloaded/unavailable model from sticky cache
                if (LastWorkingGeminiModelByKey.TryGetValue(keyFingerprint, out string? sticky)
                    && string.Equals(sticky, modelId, StringComparison.OrdinalIgnoreCase))
                {
                    LastWorkingGeminiModelByKey.TryRemove(keyFingerprint, out _);
                }

                lastError = attempt.error;
                lastStatus = attempt.statusCode;

                if (IsInvalidApiKeyError(attempt.statusCode, attempt.error))
                {
                    throw new InvalidOperationException(lastError);
                }
            }

            throw new TransientAiException(lastStatus == 0 ? "timeout" : lastStatus.ToString(), lastError);
        }

        private static bool IsInvalidApiKeyError(int statusCode, string error)
        {
            if (statusCode == 401 || statusCode == 403)
            {
                return true;
            }

            if (statusCode == 400 && ContainsAny(error ?? string.Empty, "api key", "api_key", "invalid key", "permission denied"))
            {
                return true;
            }

            return false;
        }

        private static List<string> SelectDiverseGeminiCandidates(List<string> discovered, int maxCount)
        {
            var picked = new List<string>();
            void TryAddFirst(Func<string, bool> predicate)
            {
                string? m = discovered.FirstOrDefault(x => !picked.Contains(x, StringComparer.OrdinalIgnoreCase) && predicate(x));
                if (m != null && picked.Count < maxCount) picked.Add(m);
            }

            // Pick 1 from each distinct tier first so a 503 on one model family doesn't block all retries
            if (discovered.Count > 0) picked.Add(discovered[0]);
            TryAddFirst(id => id.Contains("flash-lite", StringComparison.OrdinalIgnoreCase));
            TryAddFirst(id => id.Contains("2.5-flash", StringComparison.OrdinalIgnoreCase));
            TryAddFirst(id => id.Contains("2.0-flash", StringComparison.OrdinalIgnoreCase));
            TryAddFirst(id => id.Contains("hydrogen", StringComparison.OrdinalIgnoreCase));
            TryAddFirst(id => id.Contains("flash", StringComparison.OrdinalIgnoreCase));

            foreach (string m in discovered)
            {
                if (picked.Count >= maxCount) break;
                if (!picked.Contains(m, StringComparer.OrdinalIgnoreCase)) picked.Add(m);
            }

            return picked;
        }

        private sealed class TransientAiException : Exception
        {
            public string StatusCodeLabel { get; }
            public TransientAiException(string statusCodeLabel, string message) : base(message)
            {
                StatusCodeLabel = statusCodeLabel;
            }
        }

        private static string ComputeKeyFingerprint(string apiKey)
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(apiKey));
            return Convert.ToHexString(hash, 0, 8);
        }

        private static string BuildCompactCurrentJson(UiThemeConfig current)
        {
            // Trim verbose fields from prompt context to speed up AI token processing
            UiThemeConfig slim = UiThemeConfig.FromJson(current.ToJson());
            slim.Summary = string.Empty;
            if (slim.CustomCss.Length > 700)
            {
                slim.CustomCss = slim.CustomCss.Substring(0, 700);
            }
            return slim.ToJson();
        }

        private static string BuildGeminiPayload(string prompt, UiThemeConfig current, bool disableThinking)
        {
            object genConfig = disableThinking
                ? (object)new
                {
                    responseMimeType = "application/json",
                    temperature = 0.6,
                    maxOutputTokens = 1400,
                    thinkingConfig = new { thinkingBudget = 0 }
                }
                : new
                {
                    responseMimeType = "application/json",
                    temperature = 0.6,
                    maxOutputTokens = 1400
                };

            var body = new
            {
                systemInstruction = new { parts = new[] { new { text = SystemPrompt } } },
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[]
                        {
                            new { text = $"Current theme JSON:\n{BuildCompactCurrentJson(current)}\n\nUser request:\n{prompt}" }
                        }
                    }
                },
                generationConfig = genConfig
            };

            return JsonSerializer.Serialize(body);
        }

        private async Task<(bool Ok, UiThemeConfig? Result, int StatusCode, string Error)> SendGeminiAttemptAsync(
            string modelId,
            string payload,
            UiThemeConfig current,
            string apiKey,
            CancellationToken ct)
        {
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(modelId)}:generateContent";
            using (var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                attemptCts.CancelAfter(TimeSpan.FromSeconds(25));
                try
                {
                    using (var req = new HttpRequestMessage(HttpMethod.Post, url))
                    {
                        req.Headers.Add("X-goog-api-key", apiKey);
                        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

                        using (HttpResponseMessage res = await _http.SendAsync(req, attemptCts.Token))
                        {
                            string raw = await res.Content.ReadAsStringAsync(attemptCts.Token);
                            if (res.IsSuccessStatusCode)
                            {
                                using (JsonDocument doc = JsonDocument.Parse(raw))
                                {
                                    string? text = doc.RootElement
                                        .GetProperty("candidates")[0]
                                        .GetProperty("content")
                                        .GetProperty("parts")[0]
                                        .GetProperty("text")
                                        .GetString();

                                    return (true, ParseAiThemeJson(text, current), 200, string.Empty);
                                }
                            }

                            string err = ExtractProviderError(raw, $"Gemini API error ({(int)res.StatusCode}) on '{modelId}'");
                            return (false, null, (int)res.StatusCode, err);
                        }
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    return (false, null, 0, $"Gemini model '{modelId}' timed out after 25s.");
                }
                catch (HttpRequestException ex)
                {
                    return (false, null, 0, $"Network error contacting Gemini ({modelId}): {ex.Message}");
                }
            }
        }

        private async Task<List<string>> DiscoverGeminiModelsAsync(string apiKey, string keyFingerprint, CancellationToken ct)
        {
            if (GeminiModelCache.TryGetValue(keyFingerprint, out var cached)
                && (DateTime.UtcNow - cached.CachedAtUtc).TotalMinutes < 15)
            {
                return cached.Models;
            }

            var fallback = new List<string>
            {
                "gemini-2.0-flash",
                "gemini-flash-latest",
                "gemini-2.5-flash-lite",
                "gemini-3.5-flash-lite"
            };

            try
            {
                using (var discCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    discCts.CancelAfter(TimeSpan.FromSeconds(8));
                    using (var req = new HttpRequestMessage(HttpMethod.Get, "https://generativelanguage.googleapis.com/v1beta/models?pageSize=100"))
                    {
                        req.Headers.Add("X-goog-api-key", apiKey);
                        using (HttpResponseMessage res = await _http.SendAsync(req, discCts.Token))
                        {
                            if (!res.IsSuccessStatusCode)
                            {
                                return fallback;
                            }

                            string raw = await res.Content.ReadAsStringAsync(discCts.Token);
                            using (JsonDocument doc = JsonDocument.Parse(raw))
                            {
                                if (!doc.RootElement.TryGetProperty("models", out JsonElement modelsEl))
                                {
                                    return fallback;
                                }

                                var discovered = new List<string>();
                                foreach (JsonElement m in modelsEl.EnumerateArray())
                                {
                                    string? fullName = m.TryGetProperty("name", out JsonElement n) ? n.GetString() : null;
                                    if (string.IsNullOrWhiteSpace(fullName)) continue;

                                    string shortName = fullName.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
                                        ? fullName.Substring("models/".Length)
                                        : fullName;

                                    if (!shortName.Contains("gemini", StringComparison.OrdinalIgnoreCase)) continue;
                                    if (ContainsAny(shortName, "embedding", "imagen", "image", "tts", "audio", "robotics", "computer-use", "deep-research", "thinking")) continue;

                                    bool supportsGenerate = m.TryGetProperty("supportedGenerationMethods", out JsonElement methods)
                                        && methods.EnumerateArray().Any(x => string.Equals(x.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase));

                                    if (supportsGenerate)
                                    {
                                        discovered.Add(shortName);
                                    }
                                }

                                if (discovered.Count > 0)
                                {
                                    List<string> ordered = discovered
                                        .OrderByDescending(id => id.Contains("flash-latest", StringComparison.OrdinalIgnoreCase))
                                        .ThenByDescending(id => id.Contains("flash", StringComparison.OrdinalIgnoreCase) && !id.Contains("lite", StringComparison.OrdinalIgnoreCase))
                                        .ThenByDescending(id => id.Contains("flash-lite", StringComparison.OrdinalIgnoreCase))
                                        .ThenBy(id => id.Contains("pro", StringComparison.OrdinalIgnoreCase))
                                        .ThenBy(id => id.Contains("preview", StringComparison.OrdinalIgnoreCase) || id.Contains("exp", StringComparison.OrdinalIgnoreCase))
                                        .ThenByDescending(id => id, StringComparer.OrdinalIgnoreCase)
                                        .ToList();

                                    GeminiModelCache[keyFingerprint] = (ordered, DateTime.UtcNow);
                                    return ordered;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Fall back to curated list if discovery fails or times out
            }

            return fallback;
        }

        private static string ExtractProviderError(string rawJson, string defaultMsg)
        {
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(rawJson))
                {
                    if (doc.RootElement.TryGetProperty("error", out JsonElement errEl)
                        && errEl.TryGetProperty("message", out JsonElement msgEl))
                    {
                        string? msg = msgEl.GetString();
                        if (!string.IsNullOrWhiteSpace(msg))
                        {
                            return $"{defaultMsg}: {msg}";
                        }
                    }
                }
            }
            catch
            {
                // Ignore non-JSON error bodies
            }

            return defaultMsg;
        }

        private async Task<UiThemeConfig> GenerateWithOpenAiAsync(
            string prompt,
            UiThemeConfig current,
            string apiKey,
            CancellationToken ct)
        {
            var body = new
            {
                model = "gpt-4o-mini",
                response_format = new { type = "json_object" },
                temperature = 0.7,
                messages = new[]
                {
                    new { role = "system", content = SystemPrompt },
                    new { role = "user", content = $"Current theme JSON:\n{current.ToJson()}\n\nUser request:\n{prompt}" }
                }
            };

            using (var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/chat/completions"))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

                using (HttpResponseMessage res = await _http.SendAsync(req, ct))
                {
                    string raw = await res.Content.ReadAsStringAsync(ct);
                    if (!res.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(ExtractProviderError(raw, $"OpenAI API error ({(int)res.StatusCode})"));
                    }

                    using (JsonDocument doc = JsonDocument.Parse(raw))
                    {
                        string? text = doc.RootElement
                            .GetProperty("choices")[0]
                            .GetProperty("message")
                            .GetProperty("content")
                            .GetString();

                        return ParseAiThemeJson(text, current);
                    }
                }
            }
        }

        private static UiThemeConfig ParseAiThemeJson(string? text, UiThemeConfig fallback)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return Sanitize(fallback);
            }

            string cleaned = text.Trim();
            if (cleaned.StartsWith("```", StringComparison.Ordinal))
            {
                int firstBrace = cleaned.IndexOf('{');
                int lastBrace = cleaned.LastIndexOf('}');
                if (firstBrace >= 0 && lastBrace > firstBrace)
                {
                    cleaned = cleaned.Substring(firstBrace, lastBrace - firstBrace + 1);
                }
            }

            // Merge only fields explicitly present in the AI JSON onto a clone of current theme
            // so partial AI replies never clobber existing dark mode, layout, or background settings!
            UiThemeConfig merged = UiThemeConfig.FromJson(fallback.ToJson());
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(cleaned))
                {
                    if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        return Sanitize(merged);
                    }

                    JsonElement root = doc.RootElement;
                    string? GetStr(string prop)
                    {
                        foreach (JsonProperty p in root.EnumerateObject())
                        {
                            if (string.Equals(p.Name, prop, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                                return p.Value.GetString();
                        }
                        return null;
                    }
                    bool? GetBool(string prop)
                    {
                        foreach (JsonProperty p in root.EnumerateObject())
                        {
                            if (string.Equals(p.Name, prop, StringComparison.OrdinalIgnoreCase))
                            {
                                if (p.Value.ValueKind == JsonValueKind.True) return true;
                                if (p.Value.ValueKind == JsonValueKind.False) return false;
                            }
                        }
                        return null;
                    }

                    merged.Name = GetStr("name") ?? merged.Name;
                    merged.BrandTitle = GetStr("brandTitle") ?? merged.BrandTitle;
                    merged.BaseMode = GetStr("baseMode") ?? merged.BaseMode;
                    merged.BgCanvas = GetStr("bgCanvas") ?? merged.BgCanvas;
                    merged.BgCard = GetStr("bgCard") ?? merged.BgCard;
                    merged.BgRecessed = GetStr("bgRecessed") ?? merged.BgRecessed;
                    merged.InkPrimary = GetStr("inkPrimary") ?? merged.InkPrimary;
                    merged.InkSecondary = GetStr("inkSecondary") ?? merged.InkSecondary;
                    merged.BrandPrimary = GetStr("brandPrimary") ?? merged.BrandPrimary;
                    merged.BrandSage = GetStr("brandSage") ?? merged.BrandSage;
                    merged.Sunbeam1 = GetStr("sunbeam1") ?? merged.Sunbeam1;
                    merged.Sunbeam2 = GetStr("sunbeam2") ?? merged.Sunbeam2;
                    merged.Sunbeam3 = GetStr("sunbeam3") ?? merged.Sunbeam3;
                    merged.FontDisplay = GetStr("fontDisplay") ?? merged.FontDisplay;
                    merged.FontBody = GetStr("fontBody") ?? merged.FontBody;
                    merged.CardStyle = GetStr("cardStyle") ?? merged.CardStyle;
                    merged.RadiusStyle = GetStr("radiusStyle") ?? merged.RadiusStyle;
                    merged.Density = GetStr("density") ?? merged.Density;
                    merged.AnimationLevel = GetStr("animationLevel") ?? merged.AnimationLevel;
                    merged.AmbientStyle = GetStr("ambientStyle") ?? merged.AmbientStyle;
                    merged.BackgroundScene = GetStr("backgroundScene") ?? merged.BackgroundScene;
                    merged.BackgroundImageQuery = GetStr("backgroundImageQuery") ?? merged.BackgroundImageQuery;
                    merged.BackgroundImageUrl = GetStr("backgroundImageUrl") ?? merged.BackgroundImageUrl;
                    merged.NavLayout = GetStr("navLayout") ?? merged.NavLayout;
                    merged.AddDevicePosition = GetStr("addDevicePosition") ?? merged.AddDevicePosition;
                    merged.GridLayout = GetStr("gridLayout") ?? merged.GridLayout;
                    merged.SectionOrder = GetStr("sectionOrder") ?? merged.SectionOrder;
                    merged.HeroOrder = GetStr("heroOrder") ?? merged.HeroOrder;
                    merged.KpiOrder = GetStr("kpiOrder") ?? merged.KpiOrder;
                    merged.SwapClockActivity = GetBool("swapClockActivity") ?? merged.SwapClockActivity;
                    merged.ShowHero = GetBool("showHero") ?? merged.ShowHero;
                    merged.ShowScenes = GetBool("showScenes") ?? merged.ShowScenes;
                    merged.ShowEnergy = GetBool("showEnergy") ?? merged.ShowEnergy;
                    merged.CustomCss = GetStr("customCss") ?? string.Empty;
                    merged.Summary = GetStr("summary") ?? merged.Summary;
                }
            }
            catch
            {
                return Sanitize(fallback);
            }

            return Sanitize(merged);
        }

        // ==================== Built-In Smart NLP Theme Engine (Zero API Key) ====================

        public static UiThemeConfig GenerateBuiltIn(string prompt, UiThemeConfig current)
        {
            string p = prompt.ToLowerInvariant();
            UiThemeConfig theme = UiThemeConfig.FromJson(current.ToJson());
            theme.CustomCss = string.Empty;

            // Preserve existing user layout choices across color/vibe switches
            string prevNav = current.NavLayout;
            string prevAddPos = current.AddDevicePosition;
            string prevGrid = current.GridLayout;
            string prevSecOrder = current.SectionOrder;
            string prevHeroOrder = current.HeroOrder;
            string prevKpiOrder = current.KpiOrder;
            bool prevSwapClock = current.SwapClockActivity;
            bool prevShowHero = current.ShowHero;
            bool prevShowScenes = current.ShowScenes;
            bool prevShowEnergy = current.ShowEnergy;
            string prevBgUrl = current.BackgroundImageUrl;
            string prevBgQuery = current.BackgroundImageQuery;
            bool vibeMatched = true;

            if (ContainsWord(p, "cyberpunk", "neon", "synthwave", "futuristic", "gelecek"))
            {
                theme = new UiThemeConfig
                {
                    Name = "Neon Cyberpunk",
                    BrandTitle = current.BrandTitle,
                    BaseMode = "dark",
                    BgCanvas = "#0B0816",
                    BgCard = "#151029",
                    BgRecessed = "#0F0B1F",
                    InkPrimary = "#F4F1FF",
                    InkSecondary = "#A699C9",
                    BrandPrimary = "#FF2E88",
                    BrandSage = "#00F5D4",
                    Sunbeam1 = "#FF2E88",
                    Sunbeam2 = "#00F5D4",
                    Sunbeam3 = "#7B2CBF",
                    FontDisplay = "Sora",
                    FontBody = "Space Grotesk",
                    CardStyle = "glass",
                    RadiusStyle = "sharp",
                    Density = "comfortable",
                    AnimationLevel = "lively",
                    AmbientStyle = "aurora"
                };
            }
            else if (ContainsWord(p, "zen", "japon", "japan", "orman", "forest", "doğa", "doga", "nature", "yeşil", "yesil", "matcha", "botanik"))
            {
                theme = new UiThemeConfig
                {
                    Name = "Kyoto Zen Garden",
                    BrandTitle = current.BrandTitle,
                    BaseMode = "light",
                    BgCanvas = "#EEF2EC",
                    BgCard = "#FAFCF9",
                    BgRecessed = "#E5ECE2",
                    InkPrimary = "#1C271E",
                    InkSecondary = "#5B6E5E",
                    BrandPrimary = "#3D6B4F",
                    BrandSage = "#789960",
                    Sunbeam1 = "#D4E6D0",
                    Sunbeam2 = "#E8E3CE",
                    Sunbeam3 = "#C6DEC6",
                    FontDisplay = "Fraunces",
                    FontBody = "DM Sans",
                    CardStyle = "minimal",
                    RadiusStyle = "balanced",
                    Density = "spacious",
                    AnimationLevel = "calm",
                    AmbientStyle = "sunbeams"
                };
            }
            else if (ContainsWord(p, "lüks", "luks", "luxury", "altın", "altin", "gold", "otel", "hotel", "noir", "siyah"))
            {
                theme = new UiThemeConfig
                {
                    Name = "Noir Gold Suite",
                    BrandTitle = current.BrandTitle,
                    BaseMode = "dark",
                    BgCanvas = "#0E0D0B",
                    BgCard = "#1A1815",
                    BgRecessed = "#13110F",
                    InkPrimary = "#F7F3EA",
                    InkSecondary = "#A89E8E",
                    BrandPrimary = "#D4AF37",
                    BrandSage = "#C29B59",
                    Sunbeam1 = "#6E541B",
                    Sunbeam2 = "#3A2D14",
                    Sunbeam3 = "#4A3A22",
                    FontDisplay = "Playfair Display",
                    FontBody = "Plus Jakarta Sans",
                    CardStyle = "ceramic",
                    RadiusStyle = "sharp",
                    Density = "spacious",
                    AnimationLevel = "calm",
                    AmbientStyle = "sunbeams"
                };
            }
            else if (ContainsWord(p, "hacker", "matrix", "terminal", "retro", "kod", "pixel"))
            {
                theme = new UiThemeConfig
                {
                    Name = "Phosphor Terminal",
                    BrandTitle = current.BrandTitle,
                    BaseMode = "dark",
                    BgCanvas = "#070D08",
                    BgCard = "#0D170F",
                    BgRecessed = "#09110B",
                    InkPrimary = "#D8FFE0",
                    InkSecondary = "#63A371",
                    BrandPrimary = "#22C55E",
                    BrandSage = "#4ADE80",
                    Sunbeam1 = "#14532D",
                    Sunbeam2 = "#064E3B",
                    Sunbeam3 = "#166534",
                    FontDisplay = "JetBrains Mono",
                    FontBody = "JetBrains Mono",
                    CardStyle = "brutalist",
                    RadiusStyle = "sharp",
                    Density = "compact",
                    AnimationLevel = "lively",
                    AmbientStyle = "grid"
                };
            }
            else if (ContainsWord(p, "pastel", "pembe", "pink", "sakura", "şeker", "seker", "soft", "kawaii"))
            {
                theme = new UiThemeConfig
                {
                    Name = "Sakura Soft Clay",
                    BrandTitle = current.BrandTitle,
                    BaseMode = "light",
                    BgCanvas = "#FDF2F5",
                    BgCard = "#FFFFFF",
                    BgRecessed = "#FCE7EE",
                    InkPrimary = "#2E1A22",
                    InkSecondary = "#855D6E",
                    BrandPrimary = "#E05780",
                    BrandSage = "#5E9F8B",
                    Sunbeam1 = "#FFD6E4",
                    Sunbeam2 = "#E4D9FF",
                    Sunbeam3 = "#FFE5D4",
                    FontDisplay = "Outfit",
                    FontBody = "Plus Jakarta Sans",
                    CardStyle = "clay",
                    RadiusStyle = "pill",
                    Density = "comfortable",
                    AnimationLevel = "lively",
                    AmbientStyle = "sunbeams"
                };
            }
            else if (ContainsWord(p, "okyanus", "ocean", "deniz", "sea", "mavi", "blue", "nordic", "buz", "ice"))
            {
                theme = new UiThemeConfig
                {
                    Name = "Nordic Fjord",
                    BrandTitle = current.BrandTitle,
                    BaseMode = "light",
                    BgCanvas = "#EDF3F7",
                    BgCard = "#FFFFFF",
                    BgRecessed = "#E2ECF2",
                    InkPrimary = "#132230",
                    InkSecondary = "#526D82",
                    BrandPrimary = "#1D6FA5",
                    BrandSage = "#218C8D",
                    Sunbeam1 = "#C6E2F5",
                    Sunbeam2 = "#C9EFEA",
                    Sunbeam3 = "#DCE8F7",
                    FontDisplay = "Sora",
                    FontBody = "DM Sans",
                    CardStyle = "glass",
                    RadiusStyle = "balanced",
                    Density = "comfortable",
                    AnimationLevel = "calm",
                    AmbientStyle = "aurora"
                };
            }
            else if (ContainsWord(p, "kahve", "coffee", "espresso", "sonbahar", "autumn", "sıcak", "sicak", "warm", "cozy"))
            {
                theme = new UiThemeConfig
                {
                    Name = "Warm Espresso",
                    BrandTitle = current.BrandTitle,
                    BaseMode = "dark",
                    BgCanvas = "#181310",
                    BgCard = "#251E19",
                    BgRecessed = "#1D1713",
                    InkPrimary = "#F6EFE6",
                    InkSecondary = "#B2A292",
                    BrandPrimary = "#E07A48",
                    BrandSage = "#52A687",
                    Sunbeam1 = "#7A3B1E",
                    Sunbeam2 = "#3B2818",
                    Sunbeam3 = "#5C3D24",
                    FontDisplay = "Fraunces",
                    FontBody = "Plus Jakarta Sans",
                    CardStyle = "ceramic",
                    RadiusStyle = "balanced",
                    Density = "comfortable",
                    AnimationLevel = "calm",
                    AmbientStyle = "sunbeams"
                };
            }
            else if (ContainsWord(p, "minimal", "sade", "beyaz", "white", "clean", "apple"))
            {
                theme = new UiThemeConfig
                {
                    Name = "Pure Minimal",
                    BrandTitle = current.BrandTitle,
                    BaseMode = "light",
                    BgCanvas = "#F7F7F7",
                    BgCard = "#FFFFFF",
                    BgRecessed = "#F0F0F0",
                    InkPrimary = "#111111",
                    InkSecondary = "#666666",
                    BrandPrimary = "#111111",
                    BrandSage = "#1F8A5B",
                    Sunbeam1 = "#EAEAEA",
                    Sunbeam2 = "#E5E5E5",
                    Sunbeam3 = "#EFEFEF",
                    FontDisplay = "DM Sans",
                    FontBody = "DM Sans",
                    CardStyle = "minimal",
                    RadiusStyle = "balanced",
                    Density = "spacious",
                    AnimationLevel = "calm",
                    AmbientStyle = "solid"
                };
            }
            else
            {
                vibeMatched = false;
            }

            if (vibeMatched)
            {
                theme.NavLayout = prevNav;
                theme.AddDevicePosition = prevAddPos;
                theme.GridLayout = prevGrid;
                theme.SectionOrder = prevSecOrder;
                theme.HeroOrder = prevHeroOrder;
                theme.KpiOrder = prevKpiOrder;
                theme.SwapClockActivity = prevSwapClock;
                theme.ShowHero = prevShowHero;
                theme.ShowScenes = prevShowScenes;
                theme.ShowEnergy = prevShowEnergy;
                theme.BackgroundImageUrl = prevBgUrl;
                theme.BackgroundImageQuery = prevBgQuery;
            }

            // Granular modifiers (stackable on any theme!)
            if (ContainsAny(p, "cam", "glass", "şeffaf", "seffaf")) theme.CardStyle = "glass";
            if (ContainsAny(p, "brutal", "sert çizgi", "kalın kenar")) theme.CardStyle = "brutalist";
            if (ContainsAny(p, "clay", "yumuşak", "yumusak", "kabartma")) theme.CardStyle = "clay";

            if (ContainsAny(p, "keskin", "sharp", "köşeli", "koseli")) theme.RadiusStyle = "sharp";
            if (ContainsAny(p, "yuvarlak", "round", "pill")) theme.RadiusStyle = "pill";

            if (ContainsAny(p, "sıkışık", "sikisik", "compact", "küçük", "kucuk")) theme.Density = "compact";
            if (ContainsAny(p, "ferah", "spacious", "geniş", "genis")) theme.Density = "spacious";

            if (ContainsAny(p, "animasyon kapat", "animasyonsuz", "no animation", "static")) theme.AnimationLevel = "none";
            else if (ContainsAny(p, "sakin", "yavaş", "yavas", "calm", "slow")) theme.AnimationLevel = "calm";
            else if (ContainsAny(p, "canlı", "canli", "hızlı", "hizli", "lively", "enerjik")) theme.AnimationLevel = "lively";

            if (ContainsAny(p, "ızgara", "izgara", "grid")) theme.AmbientStyle = "grid";
            else if (ContainsAny(p, "nokta", "dots")) theme.AmbientStyle = "dots";
            else if (ContainsAny(p, "aurora")) theme.AmbientStyle = "aurora";
            else if (ContainsAny(p, "düz arka plan", "solid")) theme.AmbientStyle = "solid";

            if (ContainsAny(p, "serif", "klasik font")) theme.FontDisplay = "Playfair Display";
            if (ContainsAny(p, "mono", "kod font")) { theme.FontDisplay = "JetBrains Mono"; theme.FontBody = "JetBrains Mono"; }

            // Layout & Component Placement modifiers
            if (ContainsAny(p, "sol menü", "sol menu", "sidebar", "kenar çubuğu", "kenar cubugu", "solda menü", "solda menu"))
                theme.NavLayout = "sidebar-left";
            else if (ContainsAny(p, "dock", "alt menü", "alt menu", "altta menü", "altta menu", "macos"))
                theme.NavLayout = "dock-bottom";
            else if (ContainsAny(p, "üst menü", "ust menu", "top nav", "klasik menü"))
                theme.NavLayout = "top";

            if (ContainsAny(p, "sol alt", "bottom left", "floating-left", "sol altta"))
                theme.AddDevicePosition = "floating-left";
            else if (ContainsAny(p, "sağ alt", "sag alt", "yüzen", "yuzen", "floating", "fab", "sağ altta", "sag altta"))
                theme.AddDevicePosition = "floating-right";
            else if (ContainsAny(p, "cihazların üstü", "cihazlarin ustu", "above grid", "kartların üstü"))
                theme.AddDevicePosition = "above-grid";
            else if (ContainsAny(p, "add device üstte", "add device topbar"))
                theme.AddDevicePosition = "topbar";

            if (ContainsAny(p, "liste", "list", "tek sütun", "tek sutun"))
                theme.GridLayout = "list";
            else if (ContainsAny(p, "2 sütun", "2 sutun", "2-col", "iki sütun"))
                theme.GridLayout = "2-col";
            else if (ContainsAny(p, "3 sütun", "3 sutun", "3-col", "üç sütun"))
                theme.GridLayout = "3-col";
            else if (ContainsAny(p, "auto grid", "otomatik ızgara"))
                theme.GridLayout = "auto";

            if (ContainsAny(p, "cihazlar en üstte", "cihazlar ustte", "devices first", "devices top"))
                theme.SectionOrder = "filters,devices,scenes,hero";
            else if (ContainsAny(p, "senaryolar en üstte", "scenes first", "scenes top"))
                theme.SectionOrder = "scenes,filters,devices,hero";
            else if (ContainsAny(p, "senaryolar altta", "scenes bottom"))
                theme.SectionOrder = "hero,filters,devices,scenes";

            if (ContainsAny(p, "hepsini göster", "hepsini goster", "show all"))
            {
                theme.ShowHero = true;
                theme.ShowScenes = true;
                theme.ShowEnergy = true;
            }
            if (ContainsAny(p, "enerjiyi gizle", "enerji gizle", "hide energy")) theme.ShowEnergy = false;
            if (ContainsAny(p, "senaryoları gizle", "senaryo gizle", "hide scenes")) theme.ShowScenes = false;
            if (ContainsAny(p, "hero gizle", "istatistikleri gizle", "sadece cihazlar", "hide hero")) theme.ShowHero = false;

            if (ContainsAny(p, "clock", "saat") && ContainsAny(p, "activity", "aktivite") && ContainsAny(p, "swap", "değiş", "degis", "yer", "switch"))
            {
                theme.SwapClockActivity = true;
                theme.HeroOrder = "activity,energy,kpis";
                theme.KpiOrder = "devices,active,rooms,clock";
                theme.Summary = "Swapped Clock into the large Hero card and Home Activity into the compact KPI tile.";
            }

            if (ContainsAny(p, "villa", "müstakil", "mustakil") && ContainsAny(p, "bahçe", "bahce", "garden", "havuz", "pool", "doğa", "doga", "nature", "orman", "forest", "yeşil", "yesil"))
            {
                theme.BackgroundImageQuery = "modern luxury villa garden pool";
                theme.BackgroundImageUrl = string.Empty;
                theme.BackgroundScene = "none";
                theme.CardStyle = "glass";
            }
            else if (ContainsAny(p, "villa") && ContainsAny(p, "deniz", "okyanus", "ocean", "sea", "sahil"))
            {
                theme.BackgroundImageQuery = "luxury ocean villa sunset";
                theme.BackgroundImageUrl = string.Empty;
                theme.BackgroundScene = "none";
                theme.CardStyle = "glass";
            }
            else if (ContainsAny(p, "villa"))
            {
                theme.BackgroundImageQuery = "modern luxury villa architecture garden";
                theme.BackgroundImageUrl = string.Empty;
                theme.BackgroundScene = "none";
                theme.CardStyle = "glass";
            }
            else if (ContainsWord(p, "dağ", "dag", "mountain", "kabin", "cabin"))
            {
                theme.BackgroundImageQuery = "mountain cabin snow nature";
                theme.BackgroundImageUrl = string.Empty;
                theme.BackgroundScene = "none";
                theme.CardStyle = "glass";
            }
            else if (ContainsAny(p, "cyberpunk", "tokyo", "şehir", "sehir", "city") && ContainsAny(p, "fotoğraf", "fotograf", "photo", "gerçekçi", "gercekci", "arka plan", "background"))
            {
                theme.BackgroundImageQuery = "cyberpunk neon city night";
                theme.BackgroundImageUrl = string.Empty;
                theme.BackgroundScene = "none";
                theme.CardStyle = "glass";
            }
            else if (ContainsWord(p, "çöl", "col", "desert"))
            {
                theme.BackgroundImageQuery = "desert modern architecture sunset";
                theme.BackgroundImageUrl = string.Empty;
                theme.BackgroundScene = "none";
                theme.CardStyle = "glass";
            }

            // Extract optional custom brand title: e.g., "başlık Fatih Home olsun" or "title Neo Loft"
            Match titleMatch = Regex.Match(prompt, @"(?:başlık|baslik|isim|title|name)\s*[:=]?\s*[""']?([A-Za-z0-9ÇçĞğİıÖöŞşÜü\s\-']{2,32}?)[""']?(?:\s+olsun\b|[.,;]|$)", RegexOptions.IgnoreCase);
            if (titleMatch.Success)
            {
                string extracted = Regex.Replace(titleMatch.Groups[1].Value.Trim(), @"\s+olsun$", "", RegexOptions.IgnoreCase).Trim();
                if (!string.IsNullOrWhiteSpace(extracted))
                {
                    theme.BrandTitle = extracted;
                }
            }

            return Sanitize(theme);
        }

        public static UiThemeConfig Sanitize(UiThemeConfig input)
        {
            UiThemeConfig def = UiThemeConfig.CreateDefault();
            string bgCard = CleanHex(input.BgCard, def.BgCard);
            string inkPrimary = CleanHex(input.InkPrimary, def.InkPrimary);
            string inkSecondary = CleanHex(input.InkSecondary, def.InkSecondary);

            // Automatic WCAG AA readability guard: never allow unreadable light-on-light or dark-on-dark cards
            if (ComputeContrastRatio(bgCard, inkPrimary) < 4.2)
            {
                bool cardIsLight = RelativeLuminance(bgCard) > 0.42;
                inkPrimary = cardIsLight ? "#1B1815" : "#F7F4EE";
                inkSecondary = cardIsLight ? "#5E564D" : "#B4ABA0";
            }
            else if (ComputeContrastRatio(bgCard, inkSecondary) < 2.6)
            {
                bool cardIsLight = RelativeLuminance(bgCard) > 0.42;
                inkSecondary = cardIsLight ? "#5E564D" : "#B4ABA0";
            }

            return new UiThemeConfig
            {
                Name = CleanText(input.Name, def.Name, 36),
                BrandTitle = CleanText(input.BrandTitle, def.BrandTitle, 36),
                BaseMode = string.Equals(input.BaseMode, "dark", StringComparison.OrdinalIgnoreCase) ? "dark" : "light",
                BgCanvas = CleanHex(input.BgCanvas, def.BgCanvas),
                BgCard = bgCard,
                BgRecessed = CleanHex(input.BgRecessed, def.BgRecessed),
                InkPrimary = inkPrimary,
                InkSecondary = inkSecondary,
                BrandPrimary = CleanHex(input.BrandPrimary, def.BrandPrimary),
                BrandSage = CleanHex(input.BrandSage, def.BrandSage),
                Sunbeam1 = CleanHex(input.Sunbeam1, def.Sunbeam1),
                Sunbeam2 = CleanHex(input.Sunbeam2, def.Sunbeam2),
                Sunbeam3 = CleanHex(input.Sunbeam3, def.Sunbeam3),
                FontDisplay = CleanEnum(input.FontDisplay, AllowedFonts, def.FontDisplay),
                FontBody = CleanEnum(input.FontBody, AllowedFonts, def.FontBody),
                CardStyle = CleanEnum(input.CardStyle, AllowedCardStyles, def.CardStyle).ToLowerInvariant(),
                RadiusStyle = CleanEnum(input.RadiusStyle, AllowedRadiusStyles, def.RadiusStyle).ToLowerInvariant(),
                Density = CleanEnum(input.Density, AllowedDensities, def.Density).ToLowerInvariant(),
                AnimationLevel = CleanEnum(input.AnimationLevel, AllowedAnimations, def.AnimationLevel).ToLowerInvariant(),
                AmbientStyle = CleanEnum(input.AmbientStyle, AllowedAmbient, def.AmbientStyle).ToLowerInvariant(),
                BackgroundScene = CleanEnum(input.BackgroundScene, AllowedBackgroundScenes, def.BackgroundScene).ToLowerInvariant(),
                BackgroundImageQuery = CleanText(input.BackgroundImageQuery, string.Empty, 80),
                BackgroundImageUrl = CleanImageUrl(input.BackgroundImageUrl),
                NavLayout = CleanEnum(input.NavLayout, AllowedNavLayouts, def.NavLayout).ToLowerInvariant(),
                AddDevicePosition = CleanEnum(input.AddDevicePosition, AllowedAddPositions, def.AddDevicePosition).ToLowerInvariant(),
                GridLayout = CleanEnum(input.GridLayout, AllowedGridLayouts, def.GridLayout).ToLowerInvariant(),
                SectionOrder = CleanOrder(input.SectionOrder, ValidSections, def.SectionOrder),
                HeroOrder = CleanOrder(input.HeroOrder, ValidHeroItems, def.HeroOrder),
                KpiOrder = CleanOrder(input.KpiOrder, ValidKpiItems, def.KpiOrder),
                SwapClockActivity = input.SwapClockActivity,
                ShowHero = input.ShowHero,
                ShowScenes = input.ShowScenes,
                ShowEnergy = input.ShowEnergy,
                CustomCss = CleanConflictingLayoutCss(SanitizeCss(input.CustomCss), input.SwapClockActivity),
                Summary = CleanText(input.Summary, string.Empty, 160)
            };
        }

        private static double RelativeLuminance(string hex)
        {
            int r = Convert.ToInt32(hex.Substring(1, 2), 16);
            int g = Convert.ToInt32(hex.Substring(3, 2), 16);
            int b = Convert.ToInt32(hex.Substring(5, 2), 16);
            static double Channel(int v)
            {
                double s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return (0.2126 * Channel(r)) + (0.7152 * Channel(g)) + (0.0722 * Channel(b));
        }

        private static double ComputeContrastRatio(string hex1, string hex2)
        {
            double l1 = RelativeLuminance(hex1);
            double l2 = RelativeLuminance(hex2);
            double bright = Math.Max(l1, l2);
            double dark = Math.Min(l1, l2);
            return (bright + 0.05) / (dark + 0.05);
        }

        private static string CleanConflictingLayoutCss(string css, bool swapClockActivity)
        {
            if (string.IsNullOrWhiteSpace(css)) return string.Empty;
            if (swapClockActivity && ContainsAny(css, "grid-template-areas", "grid-area", ".hero-strip", ".kpi-cluster"))
            {
                return string.Empty;
            }
            return css;
        }

        private static string CleanOrder(string? order, string[] validItems, string fallback)
        {
            if (string.IsNullOrWhiteSpace(order)) return fallback;
            var parts = order.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim().ToLowerInvariant())
                .Where(s => validItems.Contains(s))
                .Distinct()
                .ToList();

            foreach (string item in validItems)
            {
                if (!parts.Contains(item)) parts.Add(item);
            }

            return string.Join(",", parts);
        }

        public static string SanitizeCss(string? css)
        {
            if (string.IsNullOrWhiteSpace(css)) return string.Empty;

            string cleaned = css.Trim();
            if (cleaned.Length > 4000)
            {
                cleaned = cleaned.Substring(0, 4000);
            }

            // Block any HTML injection, external resource loading, or legacy CSS script execution
            cleaned = cleaned.Replace("<", string.Empty).Replace(">", string.Empty);
            cleaned = Regex.Replace(cleaned, @"@import\b[^;]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"url\s*\([^)]*\)", "none", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"expression\s*\([^)]*\)", "none", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"javascript\s*:", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"behavior\s*:[^;]*;?", string.Empty, RegexOptions.IgnoreCase);

            // Block layout-destroying CSS declarations so AI can never lock out buttons, break responsive grids, or overlap drawers
            cleaned = Regex.Replace(cleaned, @"grid-template-areas\s*:[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"grid-area\s*:[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"grid-template-columns\s*:[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"grid-template-rows\s*:[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\bposition\s*:\s*(?:fixed|absolute)[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\bz-index\s*:[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\bdisplay\s*:\s*none\b[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\bvisibility\s*:\s*hidden\b[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\bpointer-events\s*:\s*none\b[^;{}]*;?", string.Empty, RegexOptions.IgnoreCase);

            return cleaned.Trim();
        }

        // ==================== Hybrid Background Image Engine (DB Cache -> Risk Analyzer -> AI Gen -> Openverse) ====================

        public static (bool ShouldTryAi, string Reason) AnalyzeImageGenerationRisk(
            string prompt,
            string imageQuery,
            string provider,
            string? apiKey,
            string imageMode,
            long themeElapsedMs)
        {
            if (string.Equals(imageMode, "stock", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Stock photo mode selected.");
            }

            if (!string.Equals(provider, "gemini", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(apiKey))
            {
                return (false, "No Gemini key active — using Openverse stock database.");
            }

            string keyFp = ComputeKeyFingerprint(apiKey);
            if (ImageGenCooldownByKey.TryGetValue(keyFp, out var cooldown) && DateTime.UtcNow < cooldown.UntilUtc)
            {
                return (false, $"AI image quota/billing cooldown active ({cooldown.Reason}) — routed to stock database.");
            }

            if (string.Equals(imageMode, "ai", StringComparison.OrdinalIgnoreCase))
            {
                return (true, "Forced AI Image mode — attempting Gemini image generation.");
            }

            // Auto Hybrid Risk Analysis: detect likely timeout or heavy token/render cost before calling AI image gen
            if (themeElapsedMs >= 12_000)
            {
                return (false, "High AI latency detected (timeout risk) — routed to fast stock database.");
            }

            string combined = $"{prompt} {imageQuery}".Trim();
            int wordCount = combined.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
            if (combined.Length > 220 || wordCount > 32)
            {
                return (false, "Long/complex prompt (high token & timeout risk) — routed to stock database.");
            }

            if (ContainsAny(combined,
                "kalabalık", "crowd", "yüzlerce", "hundreds", "yazı yaz", "with text",
                "blueprint", "harita", "detailed map", "infographic", "collage", "kolaj", "diagram"))
            {
                return (false, "High render-complexity scene (timeout/artifact risk) — routed to stock database.");
            }

            return (true, "Prompt passed risk & quota check — generating custom AI artwork.");
        }

        private async Task<(string? Url, string Source, string Reason, List<string> Candidates)> ResolveHybridBackgroundImageAsync(
            string cleanPrompt,
            string imageQuery,
            string provider,
            string? apiKey,
            string imageMode,
            long themeElapsedMs,
            string? currentImageUrl,
            CancellationToken ct)
        {
            bool wantsFresh = ContainsAny(cleanPrompt, "başka", "farklı", "yeni foto", "another", "different", "regenerate", "yeniden çiz");

            // Stage 1: Check local DB theme history for a matching previously AI-generated image (0 tokens, instant!)
            if (!wantsFresh && !string.Equals(imageMode, "stock", StringComparison.OrdinalIgnoreCase))
            {
                string? cachedLocal = await TryFindCachedLocalImageAsync(imageQuery, currentImageUrl, ct);
                if (!string.IsNullOrEmpty(cachedLocal))
                {
                    List<string> stockOptions = await SearchRealPhotoCandidatesAsync(imageQuery, ct);
                    var combined = new List<string> { cachedLocal };
                    combined.AddRange(stockOptions.Take(5));
                    return (cachedLocal, "ai-cache (db)", "Matched saved AI image from local database (0 tokens).", combined);
                }
            }

            // Stage 2: Pre-flight prompt complexity, timeout & quota risk analyzer
            (bool shouldTryAi, string riskReason) = AnalyzeImageGenerationRisk(
                cleanPrompt, imageQuery, provider, apiKey, imageMode, themeElapsedMs);

            if (shouldTryAi && !string.IsNullOrWhiteSpace(apiKey) && !string.IsNullOrWhiteSpace(_generatedImagesDir))
            {
                (string? generatedUrl, string? modelUsed, string failReason) =
                    await TryGenerateGeminiImageAsync(imageQuery, apiKey, ct);

                if (!string.IsNullOrEmpty(generatedUrl))
                {
                    // Also include fast Openverse options (if cached or quick) so user can pick alternatives
                    var cands = new List<string> { generatedUrl };
                    List<string> extras = await SearchRealPhotoCandidatesAsync(imageQuery, ct);
                    cands.AddRange(extras.Take(5));
                    return (generatedUrl, $"ai-generated ({modelUsed})", "Generated custom 16:9 artwork with Gemini.", cands);
                }

                riskReason = $"AI image fallback ({failReason}) — loaded from stock database.";
            }

            // Stage 3: Fast Openverse Stock Photo Database + ranked 16:9 candidates
            List<string> rankedStock = await SearchRealPhotoCandidatesAsync(imageQuery, ct);
            string? bestStock = rankedStock.Count > 0 ? PickBestCandidateUrl(rankedStock, currentImageUrl) : null;
            return (bestStock, "stock-openverse", riskReason, rankedStock.Take(6).ToList());
        }

        private async Task<string?> TryFindCachedLocalImageAsync(string imageQuery, string? excludeUrl, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(_generatedImagesDir)) return null;

            string[] targetTokens = imageQuery
                .Split(new[] { ' ', ',', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length >= 3)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (targetTokens.Length == 0) return null;

            List<UiThemeHistoryEntity> history = await _db.ThemeHistory
                .AsNoTracking()
                .OrderByDescending(h => h.CreatedAtUtc)
                .Take(10)
                .ToListAsync(ct);

            foreach (UiThemeHistoryEntity row in history)
            {
                UiThemeConfig cfg = UiThemeConfig.FromJson(row.ConfigJson);
                if (string.IsNullOrWhiteSpace(cfg.BackgroundImageUrl)
                    || !LocalGeneratedBgRegex.IsMatch(cfg.BackgroundImageUrl))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(excludeUrl)
                    && string.Equals(cfg.BackgroundImageUrl, excludeUrl, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string fileName = Path.GetFileName(cfg.BackgroundImageUrl);
                string diskPath = Path.Combine(_generatedImagesDir, fileName);
                if (!File.Exists(diskPath)) continue;

                int matches = targetTokens.Count(t =>
                    cfg.BackgroundImageQuery.Contains(t, StringComparison.OrdinalIgnoreCase)
                    || row.Prompt.Contains(t, StringComparison.OrdinalIgnoreCase));

                if ((double)matches / targetTokens.Length >= 0.65)
                {
                    return cfg.BackgroundImageUrl;
                }
            }

            return null;
        }

        private async Task<(string? LocalUrl, string? ModelUsed, string FailReason)> TryGenerateGeminiImageAsync(
            string imageQuery,
            string apiKey,
            CancellationToken ct)
        {
            string keyFp = ComputeKeyFingerprint(apiKey);
            List<string> imageModels = await DiscoverGeminiImageModelsAsync(apiKey, keyFp, ct);
            if (imageModels.Count == 0)
            {
                ImageGenCooldownByKey[keyFp] = (DateTime.UtcNow.AddMinutes(15), "no image model on key");
                return (null, null, "no image generation model available on this key");
            }

            string artPrompt = $"Photorealistic wide-angle 16:9 architectural background photograph for a modern smart home dashboard: {imageQuery}. Clean cinematic lighting, uncluttered composition, no text, no watermark, no logos.";
            string lastFail = "unavailable";

            foreach (string modelId in imageModels.Take(3))
            {
                using (var imgCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    imgCts.CancelAfter(TimeSpan.FromSeconds(16));
                    try
                    {
                        bool isImagen = modelId.StartsWith("imagen", StringComparison.OrdinalIgnoreCase);
                        string endpoint = isImagen
                            ? $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(modelId)}:predict"
                            : $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(modelId)}:generateContent";

                        string jsonBody = isImagen
                            ? JsonSerializer.Serialize(new
                            {
                                instances = new[] { new { prompt = artPrompt } },
                                parameters = new { sampleCount = 1, aspectRatio = "16:9" }
                            })
                            : JsonSerializer.Serialize(new
                            {
                                contents = new[]
                                {
                                    new
                                    {
                                        role = "user",
                                        parts = new[] { new { text = artPrompt } }
                                    }
                                },
                                generationConfig = new
                                {
                                    responseModalities = new[] { "TEXT", "IMAGE" }
                                }
                            });

                        using (var req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                        {
                            req.Headers.Add("X-goog-api-key", apiKey);
                            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

                            using (HttpResponseMessage res = await _http.SendAsync(req, imgCts.Token))
                            {
                                string raw = await res.Content.ReadAsStringAsync(imgCts.Token);
                                if (res.IsSuccessStatusCode)
                                {
                                    (byte[]? bytes, string ext) = ExtractGeneratedImageBytes(raw, isImagen);
                                    if (bytes != null && bytes.Length > 100)
                                    {
                                        string savedUrl = await SaveGeneratedImageToDiskAsync(bytes, ext, ct);
                                        return (savedUrl, modelId, string.Empty);
                                    }
                                    lastFail = "empty image response";
                                    continue;
                                }

                                int code = (int)res.StatusCode;
                                lastFail = $"HTTP {code}";
                                if (code == 402 || code == 403 || code == 429)
                                {
                                    ImageGenCooldownByKey[keyFp] = (DateTime.UtcNow.AddMinutes(15), code == 429 ? "quota limit" : "billing/permission required");
                                    return (null, null, code == 429 ? "image quota limit (429)" : $"billing/permission required ({code})");
                                }
                            }
                        }
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        lastFail = "timeout (16s)";
                    }
                    catch (HttpRequestException)
                    {
                        lastFail = "network error";
                    }
                }
            }

            return (null, null, lastFail);
        }

        private async Task<List<string>> DiscoverGeminiImageModelsAsync(string apiKey, string keyFp, CancellationToken ct)
        {
            if (GeminiImageModelCache.TryGetValue(keyFp, out var cached)
                && (DateTime.UtcNow - cached.CachedAtUtc).TotalMinutes < 15)
            {
                return cached.Models;
            }

            var found = new List<string>();
            try
            {
                using (var discCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    discCts.CancelAfter(TimeSpan.FromSeconds(6));
                    using (var req = new HttpRequestMessage(HttpMethod.Get, "https://generativelanguage.googleapis.com/v1beta/models?pageSize=100"))
                    {
                        req.Headers.Add("X-goog-api-key", apiKey);
                        using (HttpResponseMessage res = await _http.SendAsync(req, discCts.Token))
                        {
                            if (res.IsSuccessStatusCode)
                            {
                                string raw = await res.Content.ReadAsStringAsync(discCts.Token);
                                using (JsonDocument doc = JsonDocument.Parse(raw))
                                {
                                    if (doc.RootElement.TryGetProperty("models", out JsonElement modelsEl))
                                    {
                                        foreach (JsonElement m in modelsEl.EnumerateArray())
                                        {
                                            string? fullName = m.TryGetProperty("name", out JsonElement n) ? n.GetString() : null;
                                            if (string.IsNullOrWhiteSpace(fullName)) continue;

                                            string shortName = fullName.StartsWith("models/", StringComparison.OrdinalIgnoreCase)
                                                ? fullName.Substring("models/".Length)
                                                : fullName;

                                            bool isGeminiImg = shortName.Contains("gemini", StringComparison.OrdinalIgnoreCase)
                                                && shortName.Contains("image", StringComparison.OrdinalIgnoreCase);
                                            bool isImagen = shortName.StartsWith("imagen-", StringComparison.OrdinalIgnoreCase)
                                                && !shortName.Contains("ultra", StringComparison.OrdinalIgnoreCase);

                                            if (isGeminiImg || isImagen)
                                            {
                                                found.Add(shortName);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore discovery failure
            }

            List<string> ordered = found
                .OrderByDescending(id => id.Contains("gemini", StringComparison.OrdinalIgnoreCase) && id.Contains("flash", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(id => id.Contains("fast", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(id => id, StringComparer.OrdinalIgnoreCase)
                .ToList();

            GeminiImageModelCache[keyFp] = (ordered, DateTime.UtcNow);
            return ordered;
        }

        private static (byte[]? Bytes, string Extension) ExtractGeneratedImageBytes(string rawJson, bool isImagen)
        {
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(rawJson))
                {
                    if (isImagen)
                    {
                        if (doc.RootElement.TryGetProperty("predictions", out JsonElement preds) && preds.GetArrayLength() > 0)
                        {
                            JsonElement first = preds[0];
                            if (first.TryGetProperty("bytesBase64Encoded", out JsonElement b64El))
                            {
                                string? b64 = b64El.GetString();
                                string mime = first.TryGetProperty("mimeType", out JsonElement mEl) ? (mEl.GetString() ?? "image/png") : "image/png";
                                if (!string.IsNullOrWhiteSpace(b64))
                                {
                                    return (Convert.FromBase64String(b64), MimeToExtension(mime));
                                }
                            }
                        }
                        return (null, "png");
                    }

                    if (doc.RootElement.TryGetProperty("candidates", out JsonElement cands) && cands.GetArrayLength() > 0)
                    {
                        JsonElement parts = cands[0].GetProperty("content").GetProperty("parts");
                        foreach (JsonElement part in parts.EnumerateArray())
                        {
                            if (part.TryGetProperty("inlineData", out JsonElement inlineEl)
                                || part.TryGetProperty("inline_data", out inlineEl))
                            {
                                string? b64 = inlineEl.TryGetProperty("data", out JsonElement dEl) ? dEl.GetString() : null;
                                string mime = inlineEl.TryGetProperty("mimeType", out JsonElement mEl)
                                    ? (mEl.GetString() ?? "image/png")
                                    : (inlineEl.TryGetProperty("mime_type", out JsonElement m2El) ? (m2El.GetString() ?? "image/png") : "image/png");
                                if (!string.IsNullOrWhiteSpace(b64))
                                {
                                    return (Convert.FromBase64String(b64), MimeToExtension(mime));
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Malformed image payload -> fall back cleanly
            }

            return (null, "png");
        }

        private static string MimeToExtension(string mime)
        {
            if (mime.Contains("jpeg", StringComparison.OrdinalIgnoreCase) || mime.Contains("jpg", StringComparison.OrdinalIgnoreCase)) return "jpg";
            if (mime.Contains("webp", StringComparison.OrdinalIgnoreCase)) return "webp";
            return "png";
        }

        private async Task<string> SaveGeneratedImageToDiskAsync(byte[] bytes, string ext, CancellationToken ct)
        {
            Directory.CreateDirectory(_generatedImagesDir!);
            string fileName = $"bg-{Guid.NewGuid():N}.{ext}";
            string fullPath = Path.Combine(_generatedImagesDir!, fileName);
            await File.WriteAllBytesAsync(fullPath, bytes, ct);

            // Keep disk tidy: auto-prune oldest generated backgrounds beyond latest 12
            try
            {
                var files = new DirectoryInfo(_generatedImagesDir!)
                    .GetFiles("bg-*.*")
                    .OrderByDescending(f => f.CreationTimeUtc)
                    .Skip(12)
                    .ToList();
                foreach (FileInfo oldFile in files)
                {
                    oldFile.Delete();
                }
            }
            catch
            {
                // Ignore cleanup lock errors
            }

            return $"/generated-bg/{fileName}";
        }

        public async Task<string?> SearchRealPhotoAsync(
            string query,
            string? excludeUrl = null,
            CancellationToken ct = default)
        {
            List<string> urls = await SearchRealPhotoCandidatesAsync(query, ct);
            return urls.Count > 0 ? PickBestCandidateUrl(urls, excludeUrl) : null;
        }

        public async Task<List<string>> SearchRealPhotoCandidatesAsync(
            string query,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(query)) return new List<string>();

            string normalizedKey = query.Trim();
            if (PhotoQueryCache.TryGetValue(normalizedKey, out var cachedPhotos)
                && (DateTime.UtcNow - cachedPhotos.CachedAtUtc).TotalMinutes < 30
                && cachedPhotos.Urls.Count > 0)
            {
                return cachedPhotos.Urls;
            }

            string[] queryTokens = normalizedKey
                .Split(new[] { ' ', ',', '-', '_' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length >= 3)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            List<string> curatedMatches = GetCuratedHdPhotos(normalizedKey);
            var scoredLive = new List<(string Url, double Score)>();

            // 1. Try Openverse (skip when in 429 rate-limit backoff)
            if (DateTime.UtcNow >= _openverseBlockedUntilUtc)
            {
                string[] queriesToTry = { normalizedKey, string.Join(" ", normalizedKey.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2)) };
                foreach (string q in queriesToTry.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(q)) continue;
                    try
                    {
                        using (var photoCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        {
                            photoCts.CancelAfter(TimeSpan.FromSeconds(7));
                            string url = $"https://api.openverse.org/v1/images/?q={Uri.EscapeDataString(q)}&page_size=20&aspect_ratio=wide&category=photograph&extension=jpg&mature=false";
                            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                            {
                                req.Headers.UserAgent.ParseAdd("AtelierSmartHome/1.0");
                                using (HttpResponseMessage res = await _http.SendAsync(req, photoCts.Token))
                                {
                                    if ((int)res.StatusCode == 429)
                                    {
                                        _openverseBlockedUntilUtc = DateTime.UtcNow.AddMinutes(30);
                                        break;
                                    }
                                    if (!res.IsSuccessStatusCode) continue;

                                    string raw = await res.Content.ReadAsStringAsync(photoCts.Token);
                                    using (JsonDocument doc = JsonDocument.Parse(raw))
                                    {
                                        if (!doc.RootElement.TryGetProperty("results", out JsonElement results)) continue;

                                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                        int idx = 0;

                                        foreach (JsonElement item in results.EnumerateArray())
                                        {
                                            idx++;
                                            string? imgUrl = item.TryGetProperty("url", out JsonElement u) ? u.GetString() : null;
                                            string safeUrl = CleanImageUrl(imgUrl);
                                            if (string.IsNullOrEmpty(safeUrl) || !seen.Add(safeUrl)) continue;

                                            long w = item.TryGetProperty("width", out JsonElement we) && we.ValueKind == JsonValueKind.Number ? we.GetInt64() : 1024;
                                            long h = item.TryGetProperty("height", out JsonElement he) && he.ValueKind == JsonValueKind.Number ? he.GetInt64() : 576;
                                            if (w < 700 || h < 360) continue;

                                            double ratio = (double)w / Math.Max(1, h);
                                            if (ratio < 1.35 || ratio > 2.25) continue;

                                            string title = item.TryGetProperty("title", out JsonElement te) && te.ValueKind == JsonValueKind.String
                                                ? te.GetString() ?? string.Empty
                                                : string.Empty;

                                            string tagText = string.Empty;
                                            if (item.TryGetProperty("tags", out JsonElement tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
                                            {
                                                var tagNames = new List<string>();
                                                foreach (JsonElement tag in tagsEl.EnumerateArray())
                                                {
                                                    if (tag.TryGetProperty("name", out JsonElement tn) && tn.ValueKind == JsonValueKind.String)
                                                    {
                                                        string? val = tn.GetString();
                                                        if (!string.IsNullOrWhiteSpace(val)) tagNames.Add(val);
                                                    }
                                                }
                                                tagText = string.Join(" ", tagNames);
                                            }

                                            double score = 0;
                                            foreach (string token in queryTokens)
                                            {
                                                if (title.Contains(token, StringComparison.OrdinalIgnoreCase)) score += 32;
                                                else if (tagText.Contains(token, StringComparison.OrdinalIgnoreCase)) score += 16;
                                            }

                                            double ratioDiff = Math.Abs(ratio - 1.778);
                                            score += Math.Max(0, 28.0 - (ratioDiff * 40.0));
                                            score += Math.Min(w, 1920) / 120.0;
                                            score += Math.Max(0, 20 - idx) * 1.2;

                                            scoredLive.Add((safeUrl, score));
                                        }

                                        if (scoredLive.Count > 0) break;
                                    }
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Fall through to Wikimedia / Curated HD gallery
                    }
                }
            }

            // 2. If Openverse had no strong matches (or was 429 throttled), try Wikimedia Commons live search
            double bestLiveScore = scoredLive.Count > 0 ? scoredLive.Max(x => x.Score) : 0;
            if (bestLiveScore < 95 && curatedMatches.Count == 0)
            {
                List<string> wikiUrls = await SearchWikimediaCommonsAsync(normalizedKey, ct);
                foreach (string wUrl in wikiUrls)
                {
                    scoredLive.Add((wUrl, 80));
                }
                bestLiveScore = scoredLive.Count > 0 ? scoredLive.Max(x => x.Score) : 0;
            }

            // 3. Merge live matches + Verified Curated Architectural HD Gallery
            // Curated HD photos take priority over weak/noisy stock matches (< 105) or throttled Openverse,
            // while high-confidence live matches (>= 105, e.g. 2+ keyword matches in title + 16:9) stay on top!
            var finalUrls = new List<string>();
            if (bestLiveScore >= 105)
            {
                finalUrls.AddRange(scoredLive.OrderByDescending(x => x.Score).Select(x => x.Url));
                finalUrls.AddRange(curatedMatches);
            }
            else
            {
                finalUrls.AddRange(curatedMatches);
                finalUrls.AddRange(scoredLive.OrderByDescending(x => x.Score).Select(x => x.Url));
            }

            // Last-resort live Wikimedia search if both curated & Openverse came up empty
            if (finalUrls.Count == 0)
            {
                finalUrls.AddRange(await SearchWikimediaCommonsAsync(normalizedKey, ct));
            }

            List<string> deduped = finalUrls
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(8)
                .ToList();

            if (deduped.Count > 0)
            {
                PhotoQueryCache[normalizedKey] = (deduped, DateTime.UtcNow);
            }

            return deduped;
        }

        private async Task<List<string>> SearchWikimediaCommonsAsync(string query, CancellationToken ct)
        {
            var results = new List<string>();
            try
            {
                using (var wikiCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    wikiCts.CancelAfter(TimeSpan.FromSeconds(6));
                    string url = $"https://commons.wikimedia.org/w/api.php?action=query&generator=search&gsrsearch=filetype:bitmap%20{Uri.EscapeDataString(query)}&gsrnamespace=6&gsrlimit=10&prop=imageinfo&iiprop=url|size|mime&iiurlwidth=1600&format=json";
                    using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        req.Headers.UserAgent.ParseAdd("AtelierSmartHome/1.0 (https://github.com/dev-fatih/SmartHome-Project)");
                        using (HttpResponseMessage res = await _http.SendAsync(req, wikiCts.Token))
                        {
                            if (!res.IsSuccessStatusCode) return results;
                            string raw = await res.Content.ReadAsStringAsync(wikiCts.Token);
                            using (JsonDocument doc = JsonDocument.Parse(raw))
                            {
                                if (!doc.RootElement.TryGetProperty("query", out JsonElement qEl)
                                    || !qEl.TryGetProperty("pages", out JsonElement pagesEl))
                                {
                                    return results;
                                }

                                foreach (JsonProperty prop in pagesEl.EnumerateObject())
                                {
                                    if (!prop.Value.TryGetProperty("imageinfo", out JsonElement iiArr) || iiArr.GetArrayLength() == 0) continue;
                                    JsonElement info = iiArr[0];
                                    string mime = info.TryGetProperty("mime", out JsonElement mEl) ? (mEl.GetString() ?? string.Empty) : string.Empty;
                                    if (!mime.Contains("jpeg", StringComparison.OrdinalIgnoreCase) && !mime.Contains("png", StringComparison.OrdinalIgnoreCase)) continue;

                                    long w = info.TryGetProperty("width", out JsonElement we) && we.ValueKind == JsonValueKind.Number ? we.GetInt64() : 0;
                                    long h = info.TryGetProperty("height", out JsonElement he) && he.ValueKind == JsonValueKind.Number ? he.GetInt64() : 0;
                                    if (w < 900 || h < 500) continue;

                                    double ratio = (double)w / Math.Max(1, h);
                                    if (ratio < 1.35 || ratio > 2.25) continue;

                                    string? thumbUrl = info.TryGetProperty("thumburl", out JsonElement tu) ? tu.GetString() : null;
                                    string? origUrl = info.TryGetProperty("url", out JsonElement ou) ? ou.GetString() : null;
                                    string safe = CleanImageUrl(thumbUrl ?? origUrl);
                                    if (!string.IsNullOrEmpty(safe)) results.Add(safe);
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore network errors
            }

            return results;
        }

        private static List<string> GetCuratedHdPhotos(string query)
        {
            string q = query.ToLowerInvariant();
            var list = new List<string>();

            if (ContainsAny(q, "villa", "mansion", "house", "residence", "home", "ev", "garden", "bahçe", "bahce", "pool", "havuz", "estate"))
            {
                list.AddRange(new[]
                {
                    "https://images.unsplash.com/photo-1613490493576-7fde63acd811?auto=format&fit=crop&w=1600&q=85",
                    "https://images.unsplash.com/photo-1600596542815-ffad4c1539a9?auto=format&fit=crop&w=1600&q=85",
                    "https://images.unsplash.com/photo-1600585154340-be6161a56a0c?auto=format&fit=crop&w=1600&q=85",
                    "https://images.unsplash.com/photo-1512917774080-9991f1c4c750?auto=format&fit=crop&w=1600&q=85",
                    "https://images.unsplash.com/photo-1564013799919-ab600027ffc6?auto=format&fit=crop&w=1600&q=85",
                    "https://images.unsplash.com/photo-1580587771525-78b9dba3b914?auto=format&fit=crop&w=1600&q=85"
                });
            }
            else if (ContainsAny(q, "cyberpunk", "tokyo", "neon", "shibuya", "futuristic", "night city", "skyline"))
            {
                list.AddRange(new[]
                {
                    "https://images.unsplash.com/photo-1542051841857-5f90071e7989?auto=format&fit=crop&w=1600&q=85",
                    "https://images.unsplash.com/photo-1477959858617-67f85cf4f1df?auto=format&fit=crop&w=1600&q=85"
                });
            }
            else if (ContainsAny(q, "forest", "orman", "trees", "nature", "doğa", "doga", "zen", "woods"))
            {
                list.AddRange(new[]
                {
                    "https://images.unsplash.com/photo-1448375240586-882707db888b?auto=format&fit=crop&w=1600&q=85",
                    "https://images.unsplash.com/photo-1506744038136-46273834b3fb?auto=format&fit=crop&w=1600&q=85"
                });
            }
            else if (ContainsAny(q, "mountain", "dağ", "dag", "snow", "cabin", "alpine", "winter"))
            {
                list.AddRange(new[]
                {
                    "https://images.unsplash.com/photo-1519681393784-d120267933ba?auto=format&fit=crop&w=1600&q=85",
                    "https://images.unsplash.com/photo-1506744038136-46273834b3fb?auto=format&fit=crop&w=1600&q=85"
                });
            }
            else if (ContainsAny(q, "ocean", "sea", "beach", "deniz", "sahil", "sunset", "tropical"))
            {
                list.AddRange(new[]
                {
                    "https://images.unsplash.com/photo-1507525428034-b723cf961d3e?auto=format&fit=crop&w=1600&q=85"
                });
            }

            return list;
        }

        private static string PickBestCandidateUrl(List<string> rankedUrls, string? excludeUrl)
        {
            if (!string.IsNullOrWhiteSpace(excludeUrl))
            {
                string? next = rankedUrls.FirstOrDefault(u => !string.Equals(u, excludeUrl, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(next))
                {
                    return next;
                }
            }
            return rankedUrls[0];
        }

        private static string CleanImageUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return string.Empty;
            string trimmed = url.Trim();
            if (trimmed.Length > 600) return string.Empty;
            if (LocalGeneratedBgRegex.IsMatch(trimmed)) return trimmed;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)) return string.Empty;
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return string.Empty;
            return uri.AbsoluteUri;
        }

        private static ThemeHistoryItem ToHistoryItem(UiThemeHistoryEntity e) => new ThemeHistoryItem
        {
            Id = e.Id,
            ThemeName = e.ThemeName,
            Prompt = e.Prompt,
            Provider = e.Provider,
            IsActive = e.IsActive,
            CreatedAtUtc = e.CreatedAtUtc,
            Config = Sanitize(UiThemeConfig.FromJson(e.ConfigJson))
        };

        private static bool ContainsAny(string text, params string[] terms)
            => terms.Any(t => text.Contains(t, StringComparison.OrdinalIgnoreCase));

        private static bool ContainsWord(string text, params string[] terms)
            => terms.Any(t => Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(t)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase));

        private static string CleanHex(string? hex, string fallback)
            => !string.IsNullOrWhiteSpace(hex) && HexRegex.IsMatch(hex.Trim()) ? hex.Trim().ToUpperInvariant() : fallback;

        private static string CleanEnum(string? val, HashSet<string> allowed, string fallback)
        {
            if (string.IsNullOrWhiteSpace(val)) return fallback;
            string trimmed = val.Trim();
            string? match = allowed.FirstOrDefault(a => string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase));
            return match ?? fallback;
        }

        private static string CleanText(string? val, string fallback, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(val)) return fallback;
            string cleaned = val.Trim().Replace("<", string.Empty).Replace(">", string.Empty);
            if (cleaned.Length > maxLen) cleaned = cleaned.Substring(0, maxLen).Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
        }
    }
}
