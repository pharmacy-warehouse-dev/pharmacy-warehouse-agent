# Pharmacy & Warehouse Sync Agent

A local agent that keeps a warehouse's own systems in sync with the pharmacy & warehouse platform.

## What it does

- Runs as a background service on the warehouse machine.
- Connects to the warehouse's own system (Microsoft Access, SQL Server or MySQL) and exchanges data with the platform.
- Keeps the sync running through connection drops, with automatic retries.

## Status

Work in progress.

## Tech stack

- C# / .NET 8
- .NET Worker Services
- PostgreSQL
