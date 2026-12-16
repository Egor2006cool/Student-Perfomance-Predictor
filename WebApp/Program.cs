using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.Data.Sqlite;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Security;
using StudentPerformance.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// MonsterASP.NET keeps a writable private folder next to the website's wwwroot.
// Set SPP_HOSTED=true in the hosting control panel to use that folder while
// preserving the existing per-user AppData database for local Windows runs.
var isMonsterAspHosted = string.Equals(
    builder.Configuration["SPP_HOSTED"],
    "true",
    StringComparison.OrdinalIgnoreCase);

if (isMonsterAspHosted)
{
    var privateRoot = Path.GetFullPath(
        Path.Combine(builder.Environment.ContentRootPath, "..", "private"));

    var databaseDirectory = Path.Combine(privateRoot, "data");
    Directory.CreateDirectory(databaseDirectory);

    var databasePath = Path.Combine(databaseDirectory, "students.db");
    builder.Configuration["ConnectionStrings:Workspace"] = new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Shared,
        ForeignKeys = true,
        DefaultTimeout = 10
    }.ToString();

    // Persist cookie and antiforgery keys outside wwwroot so logins survive
    // app-pool recycles and deployments on MonsterASP.NET.
    var keysPath = Path.Combine(privateRoot, "keys");
    Directory.CreateDirectory(keysPath);

    builder.Services.AddDataProtection()
        .SetApplicationName("StudentPerformancePredictor")
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
        .SetDefaultKeyLifetime(TimeSpan.FromDays(90));

    // Do not retain the localhost-only AllowedHosts value from appsettings.json.
    // The value can be overridden in the hosting panel when the domain changes.
    var allowedHosts = builder.Configuration["SPP_ALLOWED_HOSTS"];
    builder.Configuration["AllowedHosts"] = string.IsNullOrWhiteSpace(allowedHosts)
        ? "math.flyasp.net"
        : allowedHosts;
}

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AuthorizePage("/Users", "AdministratorOnly");
    options.Conventions.AuthorizePage("/AuditLog", "AdministratorOnly");
    options.Conventions.AllowAnonymousToPage("/Login");
    options.Conventions.AllowAnonymousToPage("/Setup");
    options.Conventions.AllowAnonymousToPage("/AccessDenied");
    options.Conventions.AllowAnonymousToPage("/Error");
    options.Conventions.ConfigureFilter(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdministratorOnly", policy => policy.RequireRole("Administrator"));
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Trust only explicitly configured reverse proxies. Do not accept arbitrary
    // X-Forwarded-* headers from the public internet.
    var configuredProxies = builder.Configuration["SPP_KNOWN_PROXIES"];
    if (!string.IsNullOrWhiteSpace(configuredProxies))
    {
        foreach (var value in configuredProxies.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IPAddress.TryParse(value, out var address))
                options.KnownProxies.Add(address);
        }
    }
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        if (HttpMethods.IsPost(context.Request.Method)
            && string.Equals(context.Request.Path.Value, "/Login", StringComparison.OrdinalIgnoreCase))
        {
            var key = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
        }

        return RateLimitPartition.GetNoLimiter("non-login");
    });
});

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = ".StudentPerformance.Teacher.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        // On the public host, cookies must only travel over HTTPS.
        options.Cookie.SecurePolicy = isMonsterAspHosted
            ? CookieSecurePolicy.Always
            : CookieSecurePolicy.SameAsRequest;
        options.LoginPath = "/Login";
        options.AccessDeniedPath = "/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = false;
        options.EventsType = typeof(WorkspaceCookieEvents);
    });

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<WorkspaceCookieEvents>();
builder.Services.AddScoped<WorkspaceAuditService>();
builder.Services.AddSingleton<WorkspaceDb>();
builder.Services.AddSingleton<WorkspaceSecurityStore>();
builder.Services.AddSingleton<LocalAuthenticationService>();
builder.Services.AddSingleton<AcademicPredictionService>();
builder.Services.AddSingleton<AcademicRecommendationRuleEngine>();
builder.Services.AddSingleton<AcademicRecommendationService>();
builder.Services.AddSingleton<ModelLabRunManager>();
builder.Services.AddSingleton<ModelLabMonitoringService>();
builder.Services.AddSingleton<ModelLabExportService>();
builder.Services.AddSingleton<ModelLabChartService>();
builder.Services.AddSingleton<JournalReportService>();
builder.Services.AddSingleton<LegacyForecastHistoryService>();

var app = builder.Build();

// Process proxy headers before security, rate-limit and authentication middleware.
app.UseForwardedHeaders();

// A per-response nonce allows the one progress-polling inline script while blocking
// arbitrary inline scripts. Inline CSS remains allowed for the existing layout styles.
app.Use(async (context, next) =>
{
    var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
    context.Items["CspNonce"] = nonce;
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; base-uri 'self'; object-src 'none'; frame-ancestors 'none'; " +
        "form-action 'self'; img-src 'self' data:; font-src 'self' data:; " +
        "style-src 'self' 'unsafe-inline'; script-src 'self' 'nonce-" + nonce + "'; " +
        "script-src-attr 'none'; connect-src 'self'";
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error");
}

if (isMonsterAspHosted)
{
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    await next();
});

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", application = "Student Performance Predictor" }));
app.MapRazorPages();

// Local desktop launches keep the existing loopback address. Under IIS on
// MonsterASP.NET, let the ASP.NET Core Module supply its assigned endpoint.
if (!isMonsterAspHosted)
{
    app.Urls.Clear();
    app.Urls.Add("http://127.0.0.1:5080");
}

app.Run();
