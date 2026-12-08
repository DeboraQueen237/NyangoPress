using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using NyangoPress.Infrastructure.Persistence;
using NyangoPress.Infrastructure.Seed;

namespace NyangoPress.Api.Startup;

public static class DatabaseInitializer
{
    /// <summary>
    /// Crée automatiquement la base MySQL partagée si nécessaire, applique les migrations EF Core
    /// et charge les données initiales lorsque <c>Database:AutoMigrate</c> est activé.
    /// </summary>
    public static async Task InitializeAsync(WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("Database:AutoMigrate"))
        {
            return;
        }

        var connStr = app.Configuration.GetConnectionString("Default");
        if (!string.IsNullOrWhiteSpace(connStr))
        {
            try
            {
                var csb = new MySqlConnectionStringBuilder(connStr);
                var dbName = csb.Database;
                if (!string.IsNullOrWhiteSpace(dbName))
                {
                    csb.Database = string.Empty;
                    await using var adminConn = new MySqlConnection(csb.ConnectionString);
                    await adminConn.OpenAsync();
                    await using var cmd = adminConn.CreateCommand();
                    var safeDb = dbName.Replace("`", string.Empty);
                    cmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{safeDb}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            catch
            {
                // Si la base existe déjà ou si l'utilisateur n'a pas CREATE DATABASE, MigrateAsync poursuit directement.
            }
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
    }
}
