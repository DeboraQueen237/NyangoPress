using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NyangoPress.Infrastructure.Persistence;

/// <summary>
/// Design-time factory enabling EF Core CLI migrations for local shared MySQL 8.0.
/// </summary>
public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        var conn = Environment.GetEnvironmentVariable("NYANGOPRESS_MYSQL_CONN")
                   ?? "Server=localhost;Port=3306;Database=nyangopress;Uid=nyango;Pwd=NyangoPress2026!;AllowUserVariables=True;";
        optionsBuilder.UseMySQL(conn);
        return new AppDbContext(optionsBuilder.Options);
    }
}
