
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// Swagger + OpenAPI
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "UserManagementAPI",
        Version = "v1"
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "Token",
        In = ParameterLocation.Header,
        Description = "Enter the authorization token"
    });

  // New signature: AddSecurityRequirement expects a delegate
    c.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
        });
});


var app = builder.Build();

// 1) Error-handling first
// 2) Authentication next
// 3) Logging last
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseMiddleware<TokenAuthMiddleware>();
app.UseMiddleware<RequestResponseLoggingMiddleware>();

// Swagger UI
app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();
///////
// In-memory store (NO DB)///////
var users = new ConcurrentDictionary<int, User>();

users.TryAdd(1, new User { Id = 1, FullName = "Arjun Rao", Email = "arjun@techhive.com", Role = "Admin" });
users.TryAdd(2, new User { Id = 2, FullName = "Sneha Patel", Email = "sneha@techhive.com", Role = "Employee" });

var nextId = users.Keys.DefaultIfEmpty(0).Max();

// Routes
var group = app.MapGroup("/api/users");

// GET all
group.MapGet("/", () =>
{
    var result = users.Values.OrderBy(u => u.Id);
    return Results.Ok(result);
});

// GET by id
group.MapGet("/{id:int}", (int id) =>
{
    return users.TryGetValue(id, out var user)
        ? Results.Ok(user)
        : Results.NotFound(new { message = "User not found", id });
});

// POST create 
group.MapPost("/", (CreateUserRequest request) =>
{
    request.FullName = (request.FullName ?? "").Trim();
    request.Email = (request.Email ?? "").Trim();
    request.Role = (request.Role ?? "").Trim();

    var errors = ValidateModel(request);
    if (errors.Count > 0)
        return Results.BadRequest(new { message = "Validation failed", errors });

    var emailExists = users.Values.Any(u =>
        u.Email.Equals(request.Email, StringComparison.OrdinalIgnoreCase));

    if (emailExists)
        return Results.BadRequest(new { message = "Email already exists" });

    var id = Interlocked.Increment(ref nextId);

    var user = new User
    {
        Id = id,
        FullName = request.FullName,
        Email = request.Email,
        Role = request.Role
    };

    users.TryAdd(id, user);

    return Results.Created($"/api/users/{id}", user);
});

// PUT update 
group.MapPut("/{id:int}", (int id, UpdateUserRequest request) =>
{
    request.FullName = (request.FullName ?? "").Trim();
    request.Email = (request.Email ?? "").Trim();
    request.Role = (request.Role ?? "").Trim();

    var errors = ValidateModel(request);
    if (errors.Count > 0)
        return Results.BadRequest(new { message = "Validation failed", errors });

    if (!users.TryGetValue(id, out var existing))
        return Results.NotFound(new { message = "User not found", id });

    var emailExists = users.Values.Any(u =>
        u.Id != id && u.Email.Equals(request.Email, StringComparison.OrdinalIgnoreCase));

    if (emailExists)
        return Results.BadRequest(new { message = "Email already exists" });

    existing.FullName = request.FullName;
    existing.Email = request.Email;
    existing.Role = request.Role;

    users[id] = existing;

    return Results.Ok(existing);
});

// DELETE
group.MapDelete("/{id:int}", (int id) =>
{
    return users.TryRemove(id, out _)
        ? Results.Ok(new { message = "User deleted successfully", id })
        : Results.NotFound(new { message = "User not found", id });
});

// Test endpoint to force exception (to test error middleware)
app.MapGet("/api/test/throw", () =>
{
    throw new Exception("Test exception for middleware");
});

app.Run();
// Validation helper 
static Dictionary<string, string[]> ValidateModel<T>(T model)
{
    var context = new ValidationContext(model!);
    var results = new List<ValidationResult>();

    Validator.TryValidateObject(model!, context, results, validateAllProperties: true);

    return results
        .SelectMany(r =>
        {
            var members = r.MemberNames.Any() ? r.MemberNames : new[] { "General" };
            return members.Select(m => new { Member = m, Error = r.ErrorMessage ?? "Invalid value" });
        })
        .GroupBy(x => x.Member)
        .ToDictionary(g => g.Key, g => g.Select(x => x.Error).ToArray());
}

// Models
public class User
{
    public int Id { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Role { get; set; } = "";
}

public class CreateUserRequest
{
    [Required]
    [MinLength(3, ErrorMessage = "FullName must be at least 3 characters")]
    public string FullName { get; set; } = "";

    [Required]
    [EmailAddress(ErrorMessage = "Email is not valid")]
    public string Email { get; set; } = "";

    [Required]
    [MinLength(2, ErrorMessage = "Role must be at least 2 characters")]
    public string Role { get; set; } = "";
}

public class UpdateUserRequest
{
    [Required]
    [MinLength(3, ErrorMessage = "FullName must be at least 3 characters")]
    public string FullName { get; set; } = "";

    [Required]
    [EmailAddress(ErrorMessage = "Email is not valid")]
    public string Email { get; set; } = "";

    [Required]
    [MinLength(2, ErrorMessage = "Role must be at least 2 characters")]
    public string Role { get; set; } = "";
}

// Middleware 1: Error Handling (FIRST)
public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;

    public ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task Invoke(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception occurred.");

            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";

            var payload = new { error = "Internal server error." };
            await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
        }
    }
}

// Middleware 2: Token Authentication (SECOND)
public class TokenAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TokenAuthMiddleware> _logger;

    private const string ValidToken = "Dhana@123";

    public TokenAuthMiddleware(RequestDelegate next, ILogger<TokenAuthMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task Invoke(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "";

        // Allow swagger without token
        if (path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var authHeader = context.Request.Headers.Authorization.ToString();

        if (string.IsNullOrWhiteSpace(authHeader) ||
            !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Unauthorized (missing/invalid header) {Method} {Path}",
                context.Request.Method, context.Request.Path);

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = "Unauthorized" }));
            return;
        }

        var token = authHeader["Bearer ".Length..].Trim();

        if (!string.Equals(token, ValidToken, StringComparison.Ordinal))
        {
            _logger.LogWarning("Unauthorized (invalid token) {Method} {Path}",
                context.Request.Method, context.Request.Path);

            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = "Unauthorized" }));
            return;
        }

        await _next(context);
    }
}

// Middleware 3: Logging (LAST)
public class RequestResponseLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestResponseLoggingMiddleware> _logger;

    public RequestResponseLoggingMiddleware(RequestDelegate next, ILogger<RequestResponseLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task Invoke(HttpContext context)
    {
        var method = context.Request.Method;
        var path = context.Request.Path;

        await _next(context);

        var statusCode = context.Response.StatusCode;
        _logger.LogInformation("HTTP {Method} {Path} => {StatusCode}", method, path, statusCode);
    }
}
