using System;
using System.Text.Json;

namespace SmartHome.Core.Data
{
    public sealed class UiThemeConfig
    {
        public string Name { get; set; } = "Atelier Warm Day";
        public string BrandTitle { get; set; } = "Atelier Home";
        public string BaseMode { get; set; } = "light"; // "light" | "dark"

        // Palette (strictly validated #RRGGBB)
        public string BgCanvas { get; set; } = "#F3EFE7";
        public string BgCard { get; set; } = "#FFFFFF";
        public string BgRecessed { get; set; } = "#F6F1E9";
        public string InkPrimary { get; set; } = "#1B1815";
        public string InkSecondary { get; set; } = "#6C635A";
        public string BrandPrimary { get; set; } = "#D95338";
        public string BrandSage { get; set; } = "#237A65";
        public string Sunbeam1 { get; set; } = "#FFD9B8";
        public string Sunbeam2 { get; set; } = "#CBE8DD";
        public string Sunbeam3 { get; set; } = "#F8D4CA";

        // Typography & Geometry (strictly whitelisted)
        public string FontDisplay { get; set; } = "Space Grotesk";
        public string FontBody { get; set; } = "Plus Jakarta Sans";
        public string CardStyle { get; set; } = "ceramic";      // ceramic | glass | minimal | brutalist | clay
        public string RadiusStyle { get; set; } = "balanced";   // sharp | balanced | pill
        public string Density { get; set; } = "comfortable";    // compact | comfortable | spacious
        public string AnimationLevel { get; set; } = "lively";  // calm | lively | none
        public string AmbientStyle { get; set; } = "sunbeams";  // sunbeams | aurora | dots | grid | solid
        public string BackgroundScene { get; set; } = "none";   // none | villa-nature | ocean-villa | mountain-cabin | tokyo-night | desert-modern
        public string BackgroundImageQuery { get; set; } = string.Empty;
        public string BackgroundImageUrl { get; set; } = string.Empty;

        // Layout & Component Placement (strictly whitelisted — never breaks core functionality)
        public string NavLayout { get; set; } = "top";                         // top | sidebar-left | dock-bottom
        public string AddDevicePosition { get; set; } = "topbar";              // topbar | floating-right | floating-left | above-grid
        public string GridLayout { get; set; } = "auto";                       // auto | 2-col | 3-col | list
        public string SectionOrder { get; set; } = "hero,scenes,filters,devices";
        public string HeroOrder { get; set; } = "activity,energy,kpis";
        public string KpiOrder { get; set; } = "devices,active,rooms,clock";
        public bool SwapClockActivity { get; set; } = false;
        public bool ShowHero { get; set; } = true;
        public bool ShowScenes { get; set; } = true;
        public bool ShowEnergy { get; set; } = true;

        // Safe sandboxed CSS (strictly sanitized — no JS, no @import, no url(), no HTML tags)
        public string CustomCss { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;

        public static UiThemeConfig CreateDefault() => new UiThemeConfig();

        public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        public static UiThemeConfig FromJson(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return CreateDefault();
            }

            try
            {
                return JsonSerializer.Deserialize<UiThemeConfig>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                }) ?? CreateDefault();
            }
            catch
            {
                return CreateDefault();
            }
        }
    }

    public sealed class UiThemeHistoryEntity
    {
        public int Id { get; set; }
        public string ThemeName { get; set; } = "Atelier Warm Day";
        public string Prompt { get; set; } = string.Empty;
        public string Provider { get; set; } = "builtin"; // builtin | gemini | openai | reset
        public string ConfigJson { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
