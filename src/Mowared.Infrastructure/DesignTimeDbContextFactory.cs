using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Mowared.Infrastructure;

/// <summary>Used only by the "dotnet ef" command line.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MowaredDbContext>
{
    public MowaredDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("MOWARED_DB")
            ?? "Host=localhost;Port=5432;Database=mowared;Username=mowared;Password=mowared_dev";
        var options = new DbContextOptionsBuilder<MowaredDbContext>()
            .UseNpgsql(connection).UseSnakeCaseNamingConvention().Options;
        return new MowaredDbContext(options, new NoTenant());
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? ContractorId => null;
    }
}
