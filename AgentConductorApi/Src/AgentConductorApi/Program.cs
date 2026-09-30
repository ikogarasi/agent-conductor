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
        policy.WithOrigins("http://localhost:5173", "http://localhost:3000")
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

    if (AgentConductor.Infrastructure.Extensions.ServicesExtensions.UsesSqlServer(app.Configuration))
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AgentConductorDbContext>().Database.MigrateAsync();
    }
}
else if (!AgentConductor.Infrastructure.Extensions.ServicesExtensions.UsesSqlServer(app.Configuration))
{
    app.Logger.LogWarning("ConnectionStrings:AgentConductor is not set; orchestration data is kept in memory only.");
}

if (!AgentConductor.Infrastructure.Extensions.ServicesExtensions.HasEmbeddingProvider(app.Configuration))
{
    app.Logger.LogWarning("Embeddings:Vendor has no credentials; capability matching uses the offline hashing embedding.");
}

app.UseCors();
app.UseHttpsRedirection();
app.MapControllers();
app.Run();
