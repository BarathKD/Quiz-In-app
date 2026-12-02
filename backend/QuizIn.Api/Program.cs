using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using QuizIn.Api.Auth;
using QuizIn.Api.Content;
using QuizIn.Api.Admin;
using QuizIn.Api.Data;
using QuizIn.Api.Models;
using Microsoft.Extensions.FileProviders;

// Program.cs = app start-up. Order matters: 1) register services (builder), 2) build the app,
// 3) prepare the database, 4) add middleware (order = order of request handling), 5) map endpoints.
var builder = WebApplication.CreateBuilder(args);

// ---- Database: SQLite for development, SQL Server for production (Database:Provider) ----
// Settings come from appsettings.json or environment variables.
// If database errors happen at start, check "Database:Provider" and the "Default" connection string first.
var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
var connection = builder.Configuration.GetConnectionString("Default") ?? "Data Source=quizin.db";
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase)) options.UseSqlServer(connection);
    else options.UseSqlite(connection);
});

// ---- JWT auth ----
// Read the Jwt settings (Key, Issuer, Audience, ExpiryDays). The app refuses to start without a strong key.
var jwt = builder.Configuration.GetSection("Jwt");
var jwtKey = jwt["Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
    throw new InvalidOperationException("Jwt:Key must be set and at least 32 characters (use an environment variable in production).");

// TokenService creates login tokens. UploadStore saves uploaded images on disk.
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<UploadStore>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    // Scheme 1 (default): JWT bearer token, used by the mobile app API (/api/...).
    // The token is checked for issuer, audience, signature and expiry.
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt["Issuer"],
            ValidateAudience = true,
            ValidAudience = jwt["Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    })
    // The admin web panel (/admin) signs in with a cookie; the mobile API keeps using JWT.
    .AddCookie("AdminCookie", options =>
    {
        options.LoginPath = "/admin/login";
        options.AccessDeniedPath = "/admin/login";
        options.Cookie.Name = "quizin_admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        // Redirect with a relative path: behind a proxy (Codespaces, Azure) the request host can be
        // "localhost", which would send the browser to the wrong place.
        options.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.Redirect(new Uri(ctx.RedirectUri).PathAndQuery);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.Redirect(new Uri(ctx.RedirectUri).PathAndQuery);
            return Task.CompletedTask;
        };
    });
// Authorization policy "Admin": only users with the Admin role (used by /api/admin endpoints and admin pages).
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Admin", p => p.RequireRole("Admin"));
});

// MVC controllers + Razor views (the admin panel in /Views). MemoryCache is used for short-lived data.
builder.Services.AddControllersWithViews();
builder.Services.AddMemoryCache();
// Password-reset e-mails: real SMTP when Email:Host is set, otherwise just logged (development)
if (!string.IsNullOrWhiteSpace(builder.Configuration["Email:Host"]))
    builder.Services.AddSingleton<QuizIn.Api.Auth.IEmailSender, QuizIn.Api.Auth.SmtpEmailSender>();
else
    builder.Services.AddSingleton<QuizIn.Api.Auth.IEmailSender, QuizIn.Api.Auth.LogEmailSender>();
// Import preview posts one checkbox per row
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.ValueCountLimit = 20000);

// Behind a host's HTTPS proxy (Azure, Render, Codespaces) keep the real scheme so cookies are marked Secure
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// Rate limiter: policies are applied on endpoints with .RequireRateLimiting("name"). Too many requests -> 429.
// Slow down password guessing: 10 login attempts per minute per IP
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));

    // "Forgot password" and "reset": 6 per minute per IP
    options.AddPolicy("reset", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 6, Window = TimeSpan.FromMinutes(1) }));
});

// From here the services are fixed. Everything below runs once at start-up.
var app = builder.Build();

// ---- Create / update the database, then make sure the first admin exists ----
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // Production (SQL Server) uses migrations, so later schema changes update the live database safely.
    // The migrations are written for SQL Server only, so SQLite (local development) keeps using EnsureCreated:
    // after a schema change on SQLite, delete quizin.db and start again.
    if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase) && db.Database.GetMigrations().Any()) db.Database.Migrate();
    else db.Database.EnsureCreated(); // SQLite, or SQL Server before the first migration exists

    // First admin: created only if Admin:Email and Admin:Password are set and that user does not exist yet.
    // If you cannot log in to /admin, check these two settings.
    var adminEmail = builder.Configuration["Admin:Email"]?.Trim().ToLowerInvariant();
    var adminPassword = builder.Configuration["Admin:Password"];
    if (!string.IsNullOrEmpty(adminEmail) && !string.IsNullOrEmpty(adminPassword)
        && !db.Users.Any(u => u.Email == adminEmail))
    {
        db.Users.Add(new User
        {
            Email = adminEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(adminPassword),
            IsAdmin = true,
        });
        db.SaveChanges();
    }

    // Development convenience: load the app's old sample categories into an empty database
    if (builder.Configuration.GetValue<bool>("Seed:SampleContent"))
        SampleSeeder.SeedAsync(db, Path.Combine(app.Environment.ContentRootPath, "Data", "seed.json")).GetAwaiter().GetResult();
}

// ---- Middleware pipeline: each request passes these in this order ----
// 1) Forwarded headers (real client IP and https scheme from the proxy) must come first.
app.UseForwardedHeaders();
// 2) Static files: wwwroot (css, js) and then uploaded images served under /uploads.
app.UseStaticFiles();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(app.Services.GetRequiredService<UploadStore>().Root),
    RequestPath = "/uploads"
});
// 3) Rate limiter, then 4) who is the user (authentication), then 5) is the user allowed (authorization).
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// ---- Endpoints ----
// GET /health: anonymous, simple "is the server alive" check. Returns { status, time }.
app.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));
// Minimal API endpoint groups: Auth/AuthEndpoints.cs, Content/ContentEndpoints.cs,
// Auth/UserDataEndpoints.cs, and MapSettings (game settings, see Content/GameSettings.cs).
app.MapAuth();
app.MapContent();
app.MapUserData();
app.MapSettings();
// MVC controllers = the admin web pages (/admin/...).
app.MapControllers();
// Home page "/" goes to the admin panel.
app.MapGet("/", () => Results.Redirect("/admin"));

app.Run();
