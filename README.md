# Atelier Home - SmartHome Control Hub

A full-stack smart home platform built with **C# / .NET 10**, **SQLite + EF Core**, **ASP.NET Core REST API**, **SignalR + SSE real-time sync**, and an **animated warm-architectural web dashboard**.

## Features

- **Animated Web Dashboard (Day & Evening Modes)** - Warm architectural UI with 3D hover-tilt cards, tactile controls, power ripple effects, and live SVG animations (spinning AC turbine + thermal waves, TV OLED ignition + equalizer, sliding balcony doors, volumetric smart light cone, 3D tilting window, and animated radial gauges for custom devices).
- **Custom Device Types** - Create your own smart device categories right from the UI (custom setting name, min/max range, unit, wattage, icon, and accent color), persisted directly in SQLite.
- **Rooms & Zones** - Organize devices into rooms (`Living Room`, `Bedroom`, `Kitchen`, `Balcony`, `Office`, or custom rooms) with one-click room power controls.
- **One-Click Scenes & State Snapshots** - Trigger built-in scenes (`Movie Night`, `Good Night`, `Morning Refresh`, `Leave Home`) or snapshot your current home state into a custom replayable scene.
- **Live Energy Telemetry** - Dynamic wattage calculation based on active devices and load, hourly cost & daily kWh estimates, and a live SVG power sparkline.
- **Real-Time Multi-Client Sync** - Built on ASP.NET Core SignalR (`/hubs/smarthome`) and Server-Sent Events (`/api/events`) so changes update instantly across all open tabs.
- **Automations & Timers** - Background worker (`BackgroundService`) supporting daily schedules (`HH:mm`) and countdown timers.
- **Activity Timeline, Search & Backup** - Live audit log drawer, instant search, keyboard shortcuts (`/` search, `N` add device, `T` new type, `A` activity drawer, `D` day/evening theme), and one-click JSON backup export.
- **Automated Test Suite** - xUnit unit and integration tests covering domain validation, rooms, custom types, scenes, energy calculations, and automations.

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
  SmartHome.Core/    # Domain models, custom devices, EF Core SQLite layer, and SmartHomeService
  SmartHome.Api/     # ASP.NET Core REST API, SignalR/SSE realtime hub, AutomationWorker, and Web UI
  SmartHome/         # Companion console application sharing the same SQLite database
  SmartHome.Tests/   # xUnit unit & integration test suite
  SmartHome.sln      # Solution file
```

## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)

### Run the Web UI & API

```bash
dotnet run --project SmartHome.Api
```

Your browser will open automatically at `http://localhost:5000`.
*(In VS Code, you can also just press **F5**.)*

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
| `GET / POST / DELETE` | `/api/devices`, `/api/devices/{name}` | Manage smart devices |
| `PATCH / POST` | `/api/devices/{name}/setting`, `/toggle`, `/power`, `/room` | Control power, settings, and room assignment |
| `GET / POST / DELETE` | `/api/device-types`, `/api/device-types/{typeName}` | Manage built-in and custom device types |
| `GET / POST / DELETE` | `/api/rooms`, `/api/rooms/{id}/power` | Manage rooms and room-level power |
| `GET / POST / DELETE` | `/api/scenes`, `/api/scenes/snapshot`, `/api/scenes/{id}/execute` | Manage and run one-click scenes |
| `GET / POST / DELETE` | `/api/automations`, `/api/automations/{id}/toggle` | Schedule daily rules & countdown timers |
| `GET` | `/api/energy` | Live wattage, cost estimate, and room breakdown |
| `GET / DELETE` | `/api/activity` | Recent home event timeline |
| `GET` | `/api/events` & `/hubs/smarthome` | Real-time SSE stream & SignalR hub |
| `GET` | `/api/export` | Download full JSON configuration backup |

## Tech Stack

- **Backend:** C#, .NET 10, ASP.NET Core Minimal API, SignalR, BackgroundService
- **Database:** SQLite + Entity Framework Core
- **Frontend:** HTML5, CSS3, Vanilla JavaScript, Animated SVGs, Server-Sent Events
- **Testing:** xUnit + In-Memory SQLite

## Development Note

This project started as a hand-written C# console app to practice OOP fundamentals and evolved into a full-stack application with SQLite, a REST API, real-time sync, automations, tests, and an animated web UI through an AI-assisted workflow - focusing on clean architecture, code review, and iterative learning rather than writing boilerplate manually.
