# Pharmacy & Warehouse Sync Agent

The local agent that connects a warehouse's own system to the pharmacy & warehouse platform. This repository holds the agent and the backend projects that go with it.

## What the agent does

- Runs on the warehouse machine as a Windows service, with a desktop app for setup and configuration.
- Signs in to the platform with a username and password.
- Connects to the warehouse's own system: Microsoft Access, SQL Server or MySQL.
- Runs read-only, or read-write where the warehouse allows it (read-write can write invoices back into the warehouse system).
- Sends a heartbeat every minute so the platform knows the warehouse is connected.
- Keeps retrying when the connection drops, and alerts on WhatsApp when it stays down.

## Solution layout

| Project | Type | What goes here |
| --- | --- | --- |
| `PharmacyWarehouse.Agent.BackgroundService` | .NET Worker Service (`net8.0`) | The service that runs on the warehouse machine |
| `PharmacyWarehouse.Agent.WinForms` | WinForms app (`net8.0-windows`) | Setup wizard and configuration window |
| `PharmacyWarehouse.Agent.Contracts` | Class library | Contracts shared between the agent projects |
| `PharmacyWarehouse.Backend.Api` | ASP.NET Core Web API (`net8.0`), Swagger in Development | API endpoints |
| `PharmacyWarehouse.Backend.Core` | Class library | Business logic, referenced by the API |
| `PharmacyWarehouse.Shared` | Class library | Code shared across the solution |
| `Tests` / `Docs` | Solution folders | Test projects and design notes |

Solution file: `PharmacyWarehouseIntegration.sln`.

## Requirements

- .NET 8 SDK
- Windows to build and run the WinForms project
- PostgreSQL for the platform database

## Build and run

```
dotnet restore
dotnet build PharmacyWarehouseIntegration.sln
dotnet run --project PharmacyWarehouse.Agent.BackgroundService
dotnet run --project PharmacyWarehouse.Backend.Api
```

Swagger runs at `/swagger` in Development.

## Current state

The skeleton is in place: projects, references and solution folders. The template files each project shipped with are placeholders and get replaced as work starts: `WeatherForecastController` and `WeatherForecast` in the API, the `Class1.cs` files, `Form1` in WinForms, and the sample `Worker` loop.

## Working on this repo

- Create a branch for each task, open a pull request, and keep `main` buildable.
- Requirements, the task list and meeting notes are in the team's Notion workspace. Ask Mina for access.
- The platform itself (patient app, pharmacy app, warehouse portal, admin dashboard) is a separate repository: https://github.com/pharmacy-warehouse-dev/pharmacy-warehouse-platform
