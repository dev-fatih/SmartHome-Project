# Atelier Home - SmartHome Control Hub

A full-stack smart home platform built with **C# / .NET 10**, **SQLite + EF Core**, **ASP.NET Core Minimal API**, **SignalR + SSE real-time sync**, an **AI-customizable web dashboard**, and an **installable Mobile PWA**.

## Features

- **Animated Web Dashboard (Day & Evening Modes)** - Warm architectural UI with 3D hover-tilt cards, tactile controls, power ripple effects, and live SVG animations (spinning AC turbine + thermal waves, TV OLED ignition + equalizer, sliding balcony doors, volumetric smart light cone, 3D tilting window, and animated radial gauges for custom devices).
- **AI UI Studio (BYOK + Built-In Engine)** - Redesign colors, fonts, card surfaces, navigation layout (top bar, left sidebar, bottom dock), button placement, and 1-to-1 hero slots (`Clock <-> Home Activity`) using natural language without breaking core features. Supports Google Gemini (with automatic multi-tier failover), OpenAI GPT-4o-mini, or the zero-key Built-in Smart Engine, plus a 5-snapshot theme history with Restore & Reset, WCAG AA contrast guard, layout-safe CSS sanitization, and a hybrid HD background engine with instant 6-photo picker. API keys stay strictly in browser `localStorage`.
- **Installable Mobile PWA + QR Connect** - Dedicated mobile interface at `/mobile/` with offline asset caching (`sw.js`), bottom tab navigation, AI Studio sync, and a scannable LAN QR code modal for phone access on the same Wi-Fi.
- **Custom Device Types** - Create your own smart device categories right from the UI (custom setting name, min/max range, unit, wattage, icon, and accent color), persisted directly in SQLite.
- **Rooms & Zones** - Organize devices into rooms (`Living Room`, `Bedroom`, `Kitchen`, `Balcony`, `Office`, or custom rooms) with one-click room power controls and per-card room switching.
- **One-Click Scenes & State Snapshots** - Trigger built-in scenes (`Movie Night`, `Good Night`, `Morning Refresh`, `Leave Home`) or snapshot your current home state into a custom replayable scene.
- **Live Energy Telemetry** - Dynamic wattage calculation based on active devices and load, hourly cost & daily kWh estimates, and a live SVG power sparkline.
- **Real-Time Multi-Client Sync** - Built on ASP.NET Core SignalR (`/hubs/smarthome`) and Server-Sent Events (`/api/events`) so desktop and mobile stay synchronized instantly.
- **Automations, Voice Control & Backup** - Background worker (`BackgroundService`) supporting daily schedules (`HH:mm`) and countdown timers, Web Speech API voice commands, JSON Export & Import backup, keyboard shortcuts (`/` search, `N` add device, `T` new type, `A` activity, `I` AI Studio, `D` day/evening), and an interactive OpenAPI playground at `/docs`.
- **Docker & Automated Test Suite** - Multi-stage `Dockerfile` + `docker-compose.yml`, `/health` probe, Brotli/Gzip response compression, rate limiting on AI endpoints, and **32 xUnit unit & HTTP integration tests**.

## Built-In Devices

| Device | Setting | Valid Range | Rated Power |
| :--- | :--- | :--- | :--- |
| **AC** | Temperature | `16` - `30 C` | `1200 W` |
| **TV** | Volume | `0` - `100%` | `120 W` |
| **BalconyDoor** | Opening | `0` - `100%` | `65 W` |
| **SmartLight** | Brightness | `0` - `100%` | `15 W` |
| **SmartWindow** | Tilt Angle | `0` - `90 deg` | `45 W` |

*Plus unlimited user-defined custom device types.*

## Project Structure

```text
SmartHome-Project/
  SmartHome.Core/       # Domain models, custom devices, EF Core SQLite layer, SmartHomeService, and AiThemeService
  SmartHome.Api/        # ASP.NET Core REST API, SignalR/SSE hub, AutomationWorker, Desktop UI, and Mobile PWA
  SmartHome/            # Companion console application sharing the same SQLite database
  SmartHome.Tests/      # 32 xUnit unit & WebApplicationFactory HTTP integration tests
  Dockerfile            # Multi-stage .NET 10 container image
  docker-compose.yml    # One-command container startup with persistent SQLite volume
  SmartHome.sln         # Solution file
```

## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (or Docker)

### Run the Web UI, Mobile PWA & API

```bash
dotnet run --project SmartHome.Api
```

- Desktop UI: `http://localhost:5000`
- Mobile PWA: `http://localhost:5000/mobile/`
- Interactive API Docs (Scalar OpenAPI): `http://localhost:5000/docs`
- Health Check: `http://localhost:5000/health`

*(In VS Code, you can also just press **F5**.)*

### Run with Docker

```bash
docker compose up --build
```

### Run the Test Suite

```bash
dotnet test
```

### Run the Console App (Optional)

```bash
dotnet run --project SmartHome
```

## API Overview

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `GET` | `/api/bootstrap`, `/health`, `/docs` | Single-roundtrip initial load, health probe, OpenAPI playground |
| `GET / POST / DELETE` | `/api/devices`, `/api/devices/{name}` | Manage smart devices |
| `PATCH / POST` | `/api/devices/{name}/setting`, `/toggle`, `/power`, `/room` | Control power, settings, and room assignment |
| `GET / POST / DELETE` | `/api/device-types`, `/api/device-types/{typeName}` | Manage built-in and custom device types |
| `GET / POST / DELETE` | `/api/rooms`, `/api/rooms/{id}/power` | Manage rooms and room-level power |
| `GET / POST / DELETE` | `/api/scenes`, `/api/scenes/snapshot`, `/api/scenes/{id}/execute` | Manage and run one-click scenes |
| `GET / POST / DELETE` | `/api/automations`, `/api/automations/{id}/toggle` | Schedule daily rules & countdown timers |
| `GET / POST` | `/api/theme`, `/api/theme/ai`, `/background`, `/restore/{id}`, `/reset` | AI UI Studio, hybrid backgrounds, 5-item history & reset |
| `GET` | `/api/energy`, `/api/activity`, `/api/events`, `/hubs/smarthome` | Telemetry, activity timeline, SSE & SignalR realtime sync |
| `GET / POST` | `/api/export`, `/api/import` | Download or restore full JSON configuration backup |

## Tech Stack

- **Backend:** C#, .NET 10, ASP.NET Core Minimal API, SignalR, BackgroundService, OpenAPI / Scalar
- **Database:** SQLite (WAL mode) + Entity Framework Core 10
- **Frontend:** HTML5, CSS3, Vanilla JavaScript, Animated SVGs, PWA Service Worker, Server-Sent Events
- **AI Integration:** Google Gemini API (dynamic discovery + failover), OpenAI API, Built-in NLP Engine, Hybrid Photo Resolver
- **Testing & DevOps:** xUnit, `WebApplicationFactory`, In-Memory SQLite, Docker

## Development Note

This project started as a hand-written C# console app to practice OOP fundamentals and evolved into a full-stack application with SQLite, a REST API, real-time sync, automations, an AI UI customizer, a Mobile PWA, Docker support, and automated tests through an AI-assisted workflow - focusing on clean architecture, code review, and iterative learning rather than writing boilerplate manually.
