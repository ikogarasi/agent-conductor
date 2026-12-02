using AgentConductor.Application.Extensions;
using AgentConductor.Infrastructure.Extensions;
using AgentConductor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        o.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
        o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    });

builder.Services.AddOpenApi();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddCQRS();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    if (AgentConductor.Infrastructure.Extensions.ServicesExtensions.UsesDatabase(app.Configuration))
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AgentConductorDbContext>();

        // The migrations are generated for SQL Server; a SQLite file is created straight from the model.
        if (AgentConductor.Infrastructure.Extensions.ServicesExtensions.UsesSqlite(app.Configuration))
            await db.Database.EnsureCreatedAsync();
        else
            await db.Database.MigrateAsync();
    }
}
else if (!AgentConductor.Infrastructure.Extensions.ServicesExtensions.UsesDatabase(app.Configuration))
{
    app.Logger.LogWarning("ConnectionStrings:AgentConductor is not set; orchestration data is kept in memory only.");
}

if (!AgentConductor.Infrastructure.Extensions.ServicesExtensions.HasEmbeddingProvider(app.Configuration))
{
    app.Logger.LogWarning("Embeddings:Vendor has no credentials; capability matching uses the offline hashing embedding.");
}

app.UseCors();
// The dev UI reaches the API through the Vite proxy over plain http; redirecting to https would send the browser
// to another origin and make every call fail with a CORS error.
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.MapControllers();
app.Run();
