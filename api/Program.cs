using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using IlawAtbp.Api;
using IlawAtbp.Api.Data;
using IlawAtbp.Api.Endpoints;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true);
builder.Configuration.AddEnvironmentVariables();
var connectionString = builder.Configuration.GetConnectionString("GasPos")
    ?? throw new InvalidOperationException("Connection string 'GasPos' is not configured.");
var databaseName = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString).InitialCatalog;
if (!databaseName.Equals("GasPos", StringComparison.OrdinalIgnoreCase)
    && !databaseName.StartsWith("GasPos_", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Gas POS requires a dedicated GasPos or GasPos_* database.");

// One AppDb per request, connected to the business the host name chose (multi mode) or the configured database (single mode).
builder.Services.AddSingleton<TenantRegistry>();
builder.Services.AddScoped<TenantContext>();
builder.Services.AddHostedService<TenantUpgradeService>();
builder.Services.AddDbContext<AppDb>((sp, options) =>
    TenantRegistry.Configure(options, sp.GetRequiredService<TenantContext>().ConnectionString ?? connectionString));

// Keys on disk so an app-pool recycle does not sign every tablet out.
builder.Services.AddDataProtection().SetApplicationName("GasPos").PersistKeysToFileSystem(new DirectoryInfo(
    builder.Configuration["DataProtectionKeysPath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")));

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<Licenses>();
builder.Services.AddHostedService<LicenseSync>();
builder.Services.AddHttpClient("licensing", c => c.Timeout = TimeSpan.FromSeconds(8))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
// Nominatim (OpenStreetMap address search) wants an identifying User-Agent.
builder.Services.AddHttpClient("nominatim", c =>
{
    c.BaseAddress = new Uri("https://nominatim.openstreetmap.org/");
    c.DefaultRequestHeaders.UserAgent.ParseAdd("POINT7VEN-POS/1.0 (branch sign-in area set-up)");
    c.Timeout = TimeSpan.FromSeconds(8);
});
builder.Services.AddSingleton<PinAttempts>();

// One list of open counter streams, shared by the endpoints that change the queue.
builder.Services.AddSingleton<QueueSignals>();
builder.Services.AddHostedService<WishlistCleanup>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "gaspos.session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;

        // A session made at one business's address is not valid at another's.
        options.Events.OnValidatePrincipal = async context =>
        {
            if ((context.Principal?.FindFirstValue("tenant") ?? "") != Tenant.Current)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync();
            }
            else if (context.Principal is { } principal && principal.AssociateId() is { } employee)
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDb>();
                var ct = context.HttpContext.RequestAborted;
                if (!Guid.TryParse(principal.FindFirst(Sessions.Claim)?.Value, out var sessionId)
                    || !await db.UserSessions.AnyAsync(x => x.Id == sessionId && x.AssociateId == employee && x.SignedOutAt == null, ct)
                    || !await db.Associates.AnyAsync(x => x.Id == employee && x.IsActive && x.Branch!.IsActive, ct)
                    || !await Licenses.AllowsAsync(db, employee, ct))
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync();
                }
            }
        };

        // Browser-facing endpoints answer 401/403; a redirect to a login page would
        // be indistinguishable from a successful call to fetch().
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

// Default deny. New endpoints are authenticated unless they explicitly opt out.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
        .RequireAssertion(c => Session.IsStaff(c.User)).Build())
    .AddPolicy(Session.ShowroomPolicy, p => p.RequireAuthenticatedUser());

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // A 4-digit PIN is 10,000 guesses; throttle per terminal/IP as well as per try.
    // Configurable only so integration tests (one TestServer address) can raise it.
    var pinPerMinute = builder.Configuration.GetValue("RateLimits:PinPerMinute", 12);
    options.AddPolicy("pin-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "local",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                Window = TimeSpan.FromMinutes(1),
                PermitLimit = pinPerMinute,
                QueueLimit = 0,
            }));
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.Converters.Add(new UtcDateTimeConverter());
});

builder.Services.AddProblemDetails();
builder.Services.AddResponseCompression();

// The web app is its own IIS site on another port, so the browser calls this API cross-origin.
// Only the origins listed under Cors:Origins are allowed, with credentials for the session cookie.
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (corsOrigins.Length > 0)
        policy.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
}));

var swaggerEnabled = builder.Configuration.GetValue("Swagger:Enabled", false);
if (swaggerEnabled)
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options => options.SwaggerDoc("v1", new() { Title = "Gas Station POS API", Version = "v1" }));
}

var app = builder.Build();

// Empty = site root; "/showroom" when IIS hosts it as a sub-application.
var pathBase = app.Configuration["PathBase"];
if (!string.IsNullOrEmpty(pathBase)) app.UsePathBase(pathBase);

app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseCors();
app.UseTenants();

if (swaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("v1/swagger.json", "Gas Station POS API v1"));
}

app.UseResponseCompression();
app.UseDefaultFiles();
// Photos are named by product and change rarely; the service worker revalidates the shell, so a day is safe.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        if (ctx.Context.Request.Path.StartsWithSegments("/img"))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=86400";
    },
});

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

app.MapAuthEndpoints();
app.MapSessionEndpoints();
app.MapCatalogEndpoints();
app.MapOrderEndpoints();
app.MapPosEndpoints();
app.MapTillEndpoints();
app.MapStationShiftEndpoints();
app.MapFuelEndpoints();
app.MapFuelOperationsEndpoints();
app.MapStaffEndpoints();
app.MapLicenseEndpoints();
app.MapSettingsEndpoints();
app.MapProductEndpoints();
app.MapRoleEndpoints();
app.MapCategoryEndpoints();
app.MapPromotionEndpoints();
app.MapTaxEndpoints();
app.MapAuditEndpoints();
app.MapSessionLogEndpoints();
app.MapReportEndpoints();
app.MapBirReportEndpoints();
app.MapSpecialDiscountEndpoints();
app.MapAnalysisReportEndpoints();
app.MapInvoiceEndpoints();
app.MapStockroomEndpoints();
app.MapFloorPlanEndpoints();
app.MapAdvanceOrderEndpoints();
app.MapDashboardEndpoints();
app.MapTodayOrdersEndpoints();
app.MapDeliveryReceiptEndpoints();
app.MapTransferEndpoints();
app.MapAdminEndpoints();
app.MapGeocodeEndpoints();
app.MapHqEndpoints();
app.MapDocumentReportEndpoints();
app.MapCustomerEndpoints();
app.MapCustomerGroupEndpoints();
app.MapPriceRuleEndpoints();
app.MapPointsEndpoints();
app.MapReturnEndpoints();
app.MapWishlistEndpoints();
app.MapDayEndpoints();
app.MapImportEndpoints();

// Unknown API paths must 404, not fall through to the SPA's index.html.
app.Map("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
app.MapFallbackToFile("index.html").AllowAnonymous();

await using (var scope = app.Services.CreateAsyncScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");

    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        // The first start on an empty database creates every table; on SQL Server 2014 Express that can
        // outrun the 30 s default. Only this scope's context gets the longer limit, not request handling.
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        var adminName = Passwords.NormaliseUsername(app.Configuration["Bootstrap:Username"] ?? "admin");
        var password = app.Configuration["Bootstrap:Password"];
        var pin = app.Configuration["Bootstrap:Pin"];
        TenantSeed? seed = adminName.Length > 0 && password is not null && pin is not null
            && Passwords.PasswordProblem(password) is null && pin.Length == 4 && pin.All(char.IsAsciiDigit)
            ? new("STATION01", "Station 01", "Gas Station POS", "", false, "00000", adminName, password, pin)
            : null;
        await Seed.EnsureSeededAsync(db, Seed.TenantProfile, seed);
        await FuelEndpoints.SeedUnitsAsync(db);
        logger.LogInformation("Database ready");

        var registry = scope.ServiceProvider.GetRequiredService<TenantRegistry>();
        if (registry.Multi) await registry.EnsureHqRowAsync();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Could not reach or prepare the database. Check the GasPos connection string and first-admin settings.");
        throw;
    }
}

app.Run();

public partial class Program { }
