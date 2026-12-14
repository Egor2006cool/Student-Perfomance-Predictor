using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Security;
using StudentPerformance.Web.Services;

var builder = WebApplication.CreateBuilder(args);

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

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = ".StudentPerformance.Teacher.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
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
builder.Services.AddSingleton<AcademicRecommendationService>();
builder.Services.AddSingleton<ModelLabRunManager>();
builder.Services.AddSingleton<ModelLabMonitoringService>();
builder.Services.AddSingleton<ModelLabExportService>();
builder.Services.AddSingleton<ModelLabChartService>();
builder.Services.AddSingleton<JournalReportService>();
builder.Services.AddSingleton<LegacyForecastHistoryService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error");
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
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok", application = "Student Performance Predictor" }));
app.MapRazorPages();

// Bind only to localhost. Authentication and authorization are enabled, but this
// HTTP loopback build is still not intended for LAN or Internet exposure.
// Configure and validate HTTPS before changing this binding.
app.Urls.Clear();
app.Urls.Add("http://127.0.0.1:5080");

app.Run();
