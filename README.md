# UserManagementAPI

A minimal ASP.NET Core API for managing users with CRUD operations, request logging, standardized error handling, and token-based authentication.

## Features
- Create, read, update, and delete users (in-memory store)
- Swagger/OpenAPI documentation
- Request/response logging middleware
- Global error-handling middleware (consistent JSON errors)
- Token-based authentication middleware (Bearer token)

## Tech Stack
- .NET (ASP.NET Core Minimal API)
- Swagger (Swashbuckle)

## Getting Started

### Prerequisites
- .NET SDK installed

### Run the Project
```bash
dotnet restore
dotnet run

