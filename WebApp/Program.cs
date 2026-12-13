using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();
builder.Services.AddSingleton<WorkspaceDb>();
builder.Services.AddSingleton<AcademicPredictionService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error");
}

app.UseStaticFiles();
app.UseRouting();

app.MapGet("/health", () => Results.Ok(new { status = "ok", application = "Student Performance Predictor" }));
app.MapRazorPages();

// Bind only to localhost. Add authentication and an explicit hosting configuration
// before exposing this application to another computer or network.
app.Urls.Clear();
app.Urls.Add("http://127.0.0.1:5080");

app.Run();
