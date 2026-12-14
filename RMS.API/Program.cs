using Microsoft.EntityFrameworkCore;
using RMS.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using RMS.Application.Interfaces;
using RMS.Application.Services;
using System.Text;
using RMS.API.Hubs;
using RMS.API.Printing;
using RMS.Application.Printing;
using Scalar.AspNetCore;
using QuestPDF.Infrastructure;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using RMS.API;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.JsonWebTokens;

// QuestPDF Community license — free for revenue under $1M/year.
// Must be set before any PDF generation call.
QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Outside Development, refuse to start with missing / weak / known-compromised configuration.
// Development is unchanged (user-secrets or the local appsettings.Development.json).
StartupConfigValidator.EnsureValid(builder.Configuration, builder.Environment);

// Request body limit (default 1 MB; no endpoint accepts file uploads). Override with Limits:MaxRequestBodyBytes.
builder.WebHost.ConfigureKestrel(kestrel =>
    kestrel.Limits.MaxRequestBodySize =
        builder.Configuration.GetValue<long?>("Limits:MaxRequestBodyBytes") ?? 1_048_576);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddDbContext<RMSDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Allowed origins come from Cors:AllowedOrigins (env var Cors__AllowedOrigins__0, __1, ...).
// localhost:3000 is added in Development only. An empty list means no cross-origin access.
// Credentials are only ever allowed for the named origins (never AllowAnyOrigin).
var corsOrigins = StartupConfigValidator.GetAllowedOrigins(builder.Configuration, builder.Environment);
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        if (corsOrigins.Length == 0)
        {
            policy.SetIsOriginAllowed(_ => false);
            return;
        }

        policy.WithOrigins(corsOrigins)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

// Optional reverse-proxy support (IIS / nginx). Off by default: trusting X-Forwarded-* from
// anyone would let a client fake its IP and defeat the login rate limit.
var forwardedHeadersEnabled = builder.Configuration.GetValue("ForwardedHeaders:Enabled", false);
if (forwardedHeadersEnabled)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;

        // Loopback stays trusted by default (a proxy on the same machine); add the configured ones.
        foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>()
                              ?? Array.Empty<string>())
            if (IPAddress.TryParse(proxy, out var ip)) options.KnownProxies.Add(ip);

        foreach (var network in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>()
                                ?? Array.Empty<string>())
        {
            var parts = network.Split('/');
            if (parts.Length == 2 && IPAddress.TryParse(parts[0], out var prefix) && int.TryParse(parts[1], out var length))
                options.KnownIPNetworks.Add(new System.Net.IPNetwork(prefix, length));
        }
    });
}

builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

builder.Services.AddSingleton<IBusinessClock, BusinessClock>();

// Audit log: IAuditContext supplies the actor/IP, IAuditService records events (see AuditService).
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuditContext, HttpAuditContext>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();

// Per-username failed-sign-in lockout. Settings were validated at startup (StartupConfigValidator).
builder.Services.AddSingleton(TimeProvider.System);
// One instance shared by every print screen. Created here, not on first use, because it records
// when the API started.
builder.Services.AddSingleton<IPrintClaimService>(new PrintClaimService(TimeProvider.System));
builder.Services.AddSingleton(LoginLockoutOptions.Load(builder.Configuration, out _));
builder.Services.AddScoped<ILoginLockoutService, LoginLockoutService>();
builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddScoped<IStaffService, StaffService>();
builder.Services.AddSingleton<IStaffAccessCache, StaffAccessCache>();
// One registry instance serves both the hubs (HubConnectionRegistry) and StaffService
// (IStaffSessionRevoker).
builder.Services.AddSingleton<HubConnectionRegistry>();
builder.Services.AddSingleton<IStaffSessionRevoker>(sp => sp.GetRequiredService<HubConnectionRegistry>());

builder.Services.AddScoped<ITaxService, TaxService>();

builder.Services.AddScoped<IReceiptService, ReceiptService>();

builder.Services.AddScoped<IMenuService, MenuService>();

builder.Services.AddScoped<IReservationService, ReservationService>();

builder.Services.AddScoped<IOrderService, OrderService>();

builder.Services.AddScoped<IKitchenService, KitchenService>();

builder.Services.AddScoped<IDailyOrderNumberService, DailyOrderNumberService>();

builder.Services.AddScoped<IBillingCalculator, BillingCalculator>();

builder.Services.AddScoped<IPaymentService, PaymentService>();

builder.Services.AddScoped<IInvoiceNumberService, InvoiceNumberService>();

builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<IStockAlertNotifier, StockAlertNotifier>();
builder.Services.AddScoped<ISupplierService, SupplierService>();

builder.Services.AddScoped<IReportService, ReportService>();

builder.Services.AddScoped<IDailyKOTNumberService, DailyKOTNumberService>();

builder.Services.AddScoped<IExpenseService, ExpenseService>();

builder.Services.AddScoped<IShiftService, ShiftService>();
builder.Services.AddScoped<IWorkSessionService, WorkSessionService>();

builder.Services.AddScoped<ICustomerService, CustomerService>();

builder.Services.AddScoped<IDiscountService, DiscountService>();

builder.Services.AddScoped<ISettingsService, SettingsService>();

// QZ Tray message signing (optional). Singleton: the key files are read once. TimeProvider is
// registered above.
builder.Services.AddSingleton(QzSigningOptions.Load(builder.Configuration));
builder.Services.AddSingleton<IQzSigningService>(sp => new QzSigningService(
    sp.GetRequiredService<QzSigningOptions>(),
    new[] { builder.Environment.ContentRootPath, AppContext.BaseDirectory },
    sp.GetRequiredService<TimeProvider>()));

// Server-side printing. Only the local Windows spooler is implemented; elsewhere jobs fail with a
// clear message. The worker does nothing while "Print from server" is off.
if (OperatingSystem.IsWindows())
    builder.Services.AddSingleton<IPrintDispatcher, WindowsSpoolerPrintDispatcher>();
else
    builder.Services.AddSingleton<IPrintDispatcher, UnsupportedPrintDispatcher>();
// Cash received and change for the receipt printed at payment time. Memory only.
builder.Services.AddSingleton<ICashTenderMemory, CashTenderMemory>();
builder.Services.AddScoped<IPrintJobService, PrintJobService>();
builder.Services.AddScoped<IPrinterConfigService, PrinterConfigService>();
builder.Services.AddScoped<PrintJobProcessor>();
builder.Services.AddHostedService<PrintWorker>();
builder.Services.AddHostedService<RMS.API.Reservations.ReservationExpiryWorker>();

builder.Services.AddSignalR();

// Global exception handling. AddProblemDetails is required by the parameterless
// UseExceptionHandler(); GlobalExceptionHandler always handles the exception itself.
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// Rate limiting: 5 login attempts per minute per IP.
// Override via env: ConnectionStrings__DefaultConnection and Jwt__Key.
// In development, set these values with: dotnet user-secrets set "Jwt:Key" "<value>"
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("LoginRateLimit", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
    // change-password: guessing the current password must stay expensive. The limiter runs
    // before authentication, so this is per IP rather than per user.
    options.AddPolicy("PasswordChangeRateLimit", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
    // /health is public: a modest limit keeps it from being used to hammer the database.
    options.AddPolicy("HealthRateLimit", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
    // QZ signing: about two signatures per print job, so the limit is generous. Per IP because the
    // limiter runs before authentication.
    options.AddPolicy("QzSignRateLimit", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 300,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
    // Cart price preview: the cart waits between changes, so this is generous. Per IP because the
    // limiter runs before authentication.
    options.AddPolicy("PricePreviewRateLimit", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 240,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/json";

        // The login message and code stay exactly as before; other limited endpoints get a generic one.
        var isLogin = context.HttpContext.Request.Path.StartsWithSegments("/api/auth/login");
        await context.HttpContext.Response.WriteAsync(
            isLogin
                ? """{"message":"Too many login attempts. Please try again later.","code":"TOO_MANY_ATTEMPTS"}"""
                : """{"message":"Too many requests. Please try again later.","code":"TOO_MANY_REQUESTS"}""",
            cancellationToken);
    };
});

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Jwt:Key is missing from configuration.");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;

                if (!string.IsNullOrEmpty(accessToken) &&
                    path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            // Runs for every valid token: the user must still be active, hold the same role,
            // and the token must not predate the last password change. Facts come from a
            // 20-second cache that StaffService evicts on every change.
            OnTokenValidated = async context =>
            {
                static void EndSession(TokenValidatedContext c)
                {
                    c.HttpContext.Items[AuthItems.FailureCode] = "SESSION_EXPIRED";
                    c.Fail("Session ended.");
                }

                var principal = context.Principal;
                if (!int.TryParse(principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var staffId))
                {
                    EndSession(context);
                    return;
                }

                var info = await context.HttpContext.RequestServices
                    .GetRequiredService<IStaffAccessCache>().GetAsync(staffId);

                var issuedAt = context.SecurityToken switch
                {
                    JsonWebToken jwt when jwt.IssuedAt != DateTime.MinValue =>
                        (long?)new DateTimeOffset(DateTime.SpecifyKind(jwt.IssuedAt, DateTimeKind.Utc)).ToUnixTimeSeconds(),
                    JwtSecurityToken jst when jst.IssuedAt != DateTime.MinValue =>
                        new DateTimeOffset(DateTime.SpecifyKind(jst.IssuedAt, DateTimeKind.Utc)).ToUnixTimeSeconds(),
                    _ => null
                };

                var roleInToken = principal!.FindFirst(ClaimTypes.Role)?.Value;

                if (info == null
                    || !info.IsActive
                    || !string.Equals(roleInToken, info.RoleName, StringComparison.Ordinal)
                    || TokenFreshness.IsStale(issuedAt, info.PasswordChangedAt))
                {
                    EndSession(context);
                    return;
                }

                context.HttpContext.Items[AuthItems.AccessInfo] = info;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";

                if (context.HttpContext.Items[AuthItems.FailureCode] is string code)
                {
                    await context.Response.WriteAsync(
                        $$"""{"message":"Your session ended. Please sign in again.","code":"{{code}}"}""");
                    return;
                }

                await context.Response.WriteAsync(
                    """{"message":"Authentication required. Please provide a valid token.","code":"UNAUTHORIZED"}""");
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(
                    """{"message":"You do not have permission to perform this action.","code":"FORBIDDEN"}""");
            }
        };

    });

builder.Services.AddAuthorization();

var app = builder.Build();

StartupConfigValidator.LogWarnings(
    app.Configuration, app.Environment, app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup"));
StartupConfigValidator.LogQzSigningWarning(
    app.Services.GetRequiredService<IQzSigningService>(),
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup"));

// Must run first so the real client IP / scheme are known to everything below.
if (forwardedHeadersEnabled)
    app.UseForwardedHeaders();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// Security headers on every response (error responses included). No CSP: the API returns JSON.
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    headers["X-Frame-Options"] = "DENY";

    // API and health responses can carry personal / financial data: never cache them.
    var path = context.Request.Path;
    if (path.StartsWithSegments("/api") || path.StartsWithSegments("/health"))
        context.Response.OnStarting(() =>
        {
            if (!headers.ContainsKey("Cache-Control")) headers["Cache-Control"] = "no-store";
            return Task.CompletedTask;
        });

    await next();
});

if (!app.Environment.IsDevelopment())
    app.UseHsts();

app.UseCors("Frontend");

app.UseExceptionHandler();

app.UseHttpsRedirection();

app.UseRateLimiter();

app.UseAuthentication();

// While the password is a temporary one, nothing except change-password may be called
// (hub connections included), so the frontend can redirect to the change-password screen.
app.Use(async (context, next) =>
{
    if (context.Items[AuthItems.AccessInfo] is StaffAccessInfo { MustChangePassword: true }
        && !context.Request.Path.Equals("/api/auth/change-password", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(
            """{"message":"You must change your password before continuing.","code":"MUST_CHANGE_PASSWORD"}""");
        return;
    }

    await next();
});

app.UseAuthorization();

app.MapControllers();

// Public liveness check: only a status and whether the database answers. No versions, names,
// connection details or exception text. Rate limited.
app.MapGet("/health", async (RMSDbContext db, CancellationToken requestAborted) =>
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        var databaseUp = false;
        try { databaseUp = await db.Database.CanConnectAsync(timeout.Token); }
        catch { /* reported as "down"; the reason is deliberately not exposed */ }

        return Results.Json(
            new { status = databaseUp ? "ok" : "degraded", database = databaseUp ? "up" : "down" },
            statusCode: databaseUp ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
    })
    .AllowAnonymous()
    .RequireRateLimiting("HealthRateLimit");

app.MapHub<KitchenHub>("/hubs/kitchen");
app.MapHub<StockAlertHub>("/hubs/stock-alerts");
app.MapHub<OrderHub>("/hubs/orders");

await StaffBootstrapper.RunAsync(
    app.Services, app.Environment, app.Configuration,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("StaffBootstrapper"));



app.Run();
