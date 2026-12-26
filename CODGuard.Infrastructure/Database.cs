using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public static class Database
{
    public const int CurrentVersion = 7;
    private static readonly (int Version, string Resource)[] Migrations =
    [
        (1, "CODGuard.Infrastructure.Migrations.001_Initial.sql"),
        (2, "CODGuard.Infrastructure.Migrations.002_BusinessOperations.sql"),
        (3, "CODGuard.Infrastructure.Migrations.003_CustomerAddresses.sql"),
        (4, "CODGuard.Infrastructure.Migrations.004_Reconciliation.sql"),
        (5, "CODGuard.Infrastructure.Migrations.005_Finance.sql"),
        (6, "CODGuard.Infrastructure.Migrations.006_Commercial.sql"),
        (7, "CODGuard.Infrastructure.Migrations.007_ReleaseIndexes.sql")
    ];

    public static GuardDbContext Open(string path)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path, ForeignKeys = true, DefaultTimeout = 10
        }.ToString();
        return new GuardDbContext(new DbContextOptionsBuilder<GuardDbContext>()
            .UseSqlite(connectionString).Options);
    }

    public static void Initialize(string path) => Initialize(path,CurrentVersion);
    internal static void Initialize(string path,int targetVersion)
    {
        using var db = Open(path);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='SchemaVersions'";
        var exists = Convert.ToInt64(command.ExecuteScalar()) != 0;
        var version = 0;
        if (exists)
        {
            command.CommandText = "SELECT coalesce(max(Version), 0) FROM SchemaVersions";
            version = Convert.ToInt32(command.ExecuteScalar());
        }
        if (version > targetVersion)
            throw new InvalidOperationException("Database was created by a newer version of CODGuard LK.");
        foreach (var migration in Migrations.Where(m => m.Version > version && m.Version <= targetVersion))
        {
            using var stream = typeof(Database).Assembly.GetManifestResourceStream(migration.Resource)
                ?? throw new InvalidOperationException("Missing database migration.");
            using var reader = new StreamReader(stream);
            command.CommandText = reader.ReadToEnd();
            command.Parameters.Clear();
            command.ExecuteNonQuery();
            command.CommandText = "INSERT INTO SchemaVersions (Version, CreatedUtc, UpdatedUtc) VALUES ($version, $utc, $utc)";
            command.Parameters.AddWithValue("$version", migration.Version);
            command.Parameters.AddWithValue("$utc", DateTime.UtcNow);
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }
}
