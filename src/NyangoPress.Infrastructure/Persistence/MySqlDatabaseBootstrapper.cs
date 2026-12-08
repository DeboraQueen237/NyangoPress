using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using NyangoPress.Domain.Knowledge;
using NyangoPress.Infrastructure.Knowledge;
using NyangoPress.Infrastructure.Seed;

namespace NyangoPress.Infrastructure.Persistence;

/// <summary>
/// Initialise la base de données MySQL 8.0 locale partagée directement depuis l'application Desktop :
/// crée la base si absente, applique les migrations EF Core et charge les données de démonstration.
/// </summary>
public static class MySqlDatabaseBootstrapper
{
    public static async Task InitializeAsync(IServiceProvider services, string connectionString, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            await EnsureDatabaseExistsAsync(connectionString, ct);
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(ct);

        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync(ct);

        if (!await db.Set<StainGuideEntry>().AnyAsync(ct))
        {
            db.Set<StainGuideEntry>().AddRange(StainGuideSeed.All());
            await db.SaveChangesAsync(ct);
        }
    }

    public static async Task<(bool Ok, string Message)> TestConnectionAsync(string connectionString, CancellationToken ct = default)
    {
        try
        {
            var csb = new MySqlConnectionStringBuilder(connectionString);
            var targetDb = csb.Database;
            csb.Database = string.Empty;

            await using var conn = new MySqlConnection(csb.ConnectionString);
            await conn.OpenAsync(ct);

            if (!string.IsNullOrWhiteSpace(targetDb))
            {
                await using var createCmd = conn.CreateCommand();
                var safeDb = targetDb.Replace("`", string.Empty);
                createCmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{safeDb}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
                await createCmd.ExecuteNonQueryAsync(ct);
            }

            await using var versionCmd = conn.CreateCommand();
            versionCmd.CommandText = "SELECT VERSION();";
            var ver = (await versionCmd.ExecuteScalarAsync(ct))?.ToString() ?? "8.0";
            return (true, $"MySQL {ver} connecté (base `{targetDb}` prête)");
        }
        catch (MySqlException ex)
        {
            return (false, $"Erreur MySQL ({ex.Number}) : {ex.Message}");
        }
        catch (ArgumentException ex)
        {
            return (false, $"Chaîne de connexion invalide : {ex.Message}");
        }
    }

    private static async Task EnsureDatabaseExistsAsync(string connectionString, CancellationToken ct)
    {
        try
        {
            var csb = new MySqlConnectionStringBuilder(connectionString);
            var dbName = csb.Database;
            if (string.IsNullOrWhiteSpace(dbName)) return;

            csb.Database = string.Empty;
            await using var adminConn = new MySqlConnection(csb.ConnectionString);
            await adminConn.OpenAsync(ct);
            await using var cmd = adminConn.CreateCommand();
            var safeDb = dbName.Replace("`", string.Empty);
            cmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{safeDb}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (MySqlException)
        {
            // Si la base existe déjà ou si l'utilisateur n'a pas le privilège CREATE DATABASE, MigrateAsync poursuit.
        }
    }
}
