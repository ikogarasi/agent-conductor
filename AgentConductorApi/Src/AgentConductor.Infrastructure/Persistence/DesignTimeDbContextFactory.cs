using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AgentConductor.Infrastructure.Persistence;

/// <summary>
/// Lets `dotnet ef migrations add` build the model without starting the API or having a live database.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AgentConductorDbContext>
{
    public AgentConductorDbContext CreateDbContext(string[] args)
    {
        string connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__AgentConductor")
            ?? "Server=localhost,1433;Database=AgentConductor;User Id=sa;Password=design-time-only;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<AgentConductorDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new AgentConductorDbContext(options);
    }
}
