# SmartHome Control Hub

A smart home management application built with **C# / .NET**, **SQLite**, a **RESTful API**, and an **animated web dashboard**. Add, control, and monitor smart devices in real time with persistent storage.

## Features

- **Animated Web Dashboard** - Control all your devices from a modern dark glassmorphism UI with smooth live SVG animations (spinning AC fan, TV equalizer bars, sliding balcony door, glowing smart light, and tilting window).
- **Persistent Database** - All devices and their states are saved automatically in a local SQLite database using Entity Framework Core.
- **RESTful API** - Clean HTTP endpoints to list, add, update, toggle, and remove devices.
- **Console App Included** - Prefer the terminal? A companion CLI app shares the exact same database and logic.
- **Type-Safe Validation** - Each device enforces its own valid range (e.g., AC temperature `16-30 C`, TV volume `0-100%`) and prevents duplicate names.

## Supported Devices

| Device | Setting | Valid Range |
| :--- | :--- | :--- |
| **AC** | Temperature | `16` - `30 C` |
| **TV** | Volume | `0` - `100%` |
| **BalconyDoor** | Opening | `0` - `100%` |
| **SmartLight** | Brightness | `0` - `100%` |
| **SmartWindow** | Tilt Angle | `0` - `90 deg` |

## Project Structure

```text
SmartHome-Project/
  SmartHome.Core/   # Shared device models, validation, and SQLite database layer
  SmartHome.Api/    # ASP.NET Core REST API + animated Web UI (wwwroot)
  SmartHome/        # Companion console application
  SmartHome.sln     # Solution file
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

### Run the Console App (Optional)

```bash
dotnet run --project SmartHome
```

Both apps share the same local `smarthome.db` database, which is created automatically on first run.

## API Overview

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `GET` | `/api/device-types` | List supported device types and ranges |
| `GET` | `/api/devices` | Get all registered devices |
| `GET` | `/api/devices/{name}` | Get a single device by name |
| `POST` | `/api/devices` | Add a new device |
| `PATCH` | `/api/devices/{name}/setting` | Update a device's setting value |
| `POST` | `/api/devices/{name}/toggle` | Toggle a device ON / OFF |
| `PATCH` | `/api/devices/{name}/power` | Explicitly set power state |
| `DELETE` | `/api/devices/{name}` | Remove a device |

## Tech Stack

- **Backend:** C#, .NET 10, ASP.NET Core Minimal API
- **Database:** SQLite + Entity Framework Core
- **Frontend:** HTML5, CSS3, Vanilla JavaScript, Animated SVGs

## Development Note

This project started as a hand-written C# console app to practice OOP fundamentals and evolved into a full-stack application with SQLite, a REST API, and an animated web UI through an AI-assisted workflow - focusing on clean architecture, code review, and iterative learning rather than writing boilerplate manually.
