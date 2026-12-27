using CODGuard.Core;
using Npgsql;

namespace CODGuard.OwnerPortal;

public sealed class PostgresApprovalStore : IApprovalStore
{
    private readonly NpgsqlDataSource dataSource;

    public PostgresApprovalStore(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentException("Configure the approval database connection.");
        dataSource = NpgsqlDataSource.Create(ToNpgsqlConnectionString(connectionString));
        using var db = dataSource.OpenConnection();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS approvals (
                id uuid PRIMARY KEY,
                customer text NOT NULL,
                device uuid NOT NULL,
                trial boolean NOT NULL,
                issued date NOT NULL,
                expires_on date NULL,
                envelope text NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS one_trial_per_device ON approvals(device) WHERE trial;
            CREATE INDEX IF NOT EXISTS approvals_by_device ON approvals(device);
            """;
        command.ExecuteNonQuery();
    }

    private static string ToNpgsqlConnectionString(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("postgres" or "postgresql"))
            return value;

        var credentials = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(credentials[0]),
            Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : string.Empty,
            SslMode = SslMode.Require
        };

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(parts[0].Replace('+', ' '));
            var queryValue = parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : string.Empty;
            if (key.Equals("sslmode", StringComparison.OrdinalIgnoreCase) && Enum.TryParse<SslMode>(queryValue, true, out var sslMode))
                builder.SslMode = sslMode;
        }

        return builder.ConnectionString;
    }

    public async Task<Approval> IssueAsync(string customer, Guid device, bool trial, IApprovalSigner signer, CancellationToken token)
    {
        var payload = CommercialLicense.Issue(customer, device, DateOnly.FromDateTime(BusinessRules.BusinessDate), trial);
        await using var db = await dataSource.OpenConnectionAsync(token);
        await using var transaction = await db.BeginTransactionAsync(token);
        if (trial)
        {
            await using var existing = new NpgsqlCommand("SELECT EXISTS(SELECT 1 FROM approvals WHERE device=$1 AND trial)", db, transaction);
            existing.Parameters.AddWithValue(device);
            if ((bool)(await existing.ExecuteScalarAsync(token) ?? false))
                throw new ArgumentException("This device already has a trial. Download the existing license from History.");
        }

        var envelope = await signer.SignAsync(payload, token);
        try
        {
            await using var insert = new NpgsqlCommand("""
                INSERT INTO approvals(id,customer,device,trial,issued,expires_on,envelope)
                VALUES($1,$2,$3,$4,$5,$6,$7)
                """, db, transaction);
            insert.Parameters.AddWithValue(payload.LicenseId);
            insert.Parameters.AddWithValue(payload.Customer);
            insert.Parameters.AddWithValue(device);
            insert.Parameters.AddWithValue(trial);
            insert.Parameters.AddWithValue(payload.Issued);
            object expiresOn = payload.ExpiresOn is DateOnly expiry ? expiry : DBNull.Value;
            insert.Parameters.AddWithValue(expiresOn);
            insert.Parameters.AddWithValue(envelope);
            await insert.ExecuteNonQueryAsync(token);
            await transaction.CommitAsync(token);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation && trial)
        {
            throw new ArgumentException("This device already has a trial. Download the existing license from History.", error);
        }
        return new(payload.LicenseId, payload.Customer, device, trial, payload.Issued, payload.ExpiresOn);
    }

    public IReadOnlyList<Approval> Recent(Guid? device = null)
    {
        using var db = dataSource.OpenConnection();
        using var command = db.CreateCommand();
        command.CommandText = device is null
            ? "SELECT id,customer,device,trial,issued,expires_on FROM approvals ORDER BY issued DESC,id DESC LIMIT 100"
            : "SELECT id,customer,device,trial,issued,expires_on FROM approvals WHERE device=$1 ORDER BY issued DESC,id DESC";
        if (device is Guid id) command.Parameters.AddWithValue(id);
        using var rows = command.ExecuteReader();
        var result = new List<Approval>();
        while (rows.Read())
            result.Add(new(rows.GetGuid(0), rows.GetString(1), rows.GetGuid(2), rows.GetBoolean(3),
                DateOnly.FromDateTime(rows.GetDateTime(4)), rows.IsDBNull(5) ? null : DateOnly.FromDateTime(rows.GetDateTime(5))));
        return result;
    }

    public string? Download(Guid id)
    {
        using var db = dataSource.OpenConnection();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT envelope FROM approvals WHERE id=$1";
        command.Parameters.AddWithValue(id);
        return command.ExecuteScalar() as string;
    }
}
