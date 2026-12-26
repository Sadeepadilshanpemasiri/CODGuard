using CODGuard.Core;
using Microsoft.Data.Sqlite;

namespace CODGuard.OwnerPortal;

public sealed record Approval(Guid Id,string Customer,Guid Device,bool Trial,DateOnly Issued,DateOnly? ExpiresOn);
public interface IApprovalSigner { Task<string> SignAsync(LicensePayload payload,CancellationToken token); }
public interface IApprovalStore
{
    Task<Approval> IssueAsync(string customer,Guid device,bool trial,IApprovalSigner signer,CancellationToken token);
    IReadOnlyList<Approval> Recent(Guid? device=null);
    string? Download(Guid id);
}
public sealed class ApprovalStore : IApprovalStore
{
    private readonly string connection;
    public ApprovalStore(string path)
    {
        SQLitePCL.Batteries_V2.Init();
        if(!Path.IsPathFullyQualified(path))throw new ArgumentException("Approval database path must be absolute.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        connection=new SqliteConnectionStringBuilder{DataSource=path,DefaultTimeout=10}.ToString();
        using var db=Open();using var cmd=db.CreateCommand();
        cmd.CommandText="""
            CREATE TABLE IF NOT EXISTS Approvals (
                Id TEXT PRIMARY KEY, Customer TEXT NOT NULL, Device TEXT NOT NULL, Trial INTEGER NOT NULL,
                Issued TEXT NOT NULL, ExpiresOn TEXT, Envelope TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS OneTrialPerDevice ON Approvals(Device) WHERE Trial=1;
            CREATE INDEX IF NOT EXISTS ApprovalsByDevice ON Approvals(Device);
            """;
        cmd.ExecuteNonQuery();
    }
    private SqliteConnection Open(){var db=new SqliteConnection(connection);db.Open();return db;}
    public async Task<Approval> IssueAsync(string customer,Guid device,bool trial,IApprovalSigner signer,CancellationToken token)
    {
        var payload=CommercialLicense.Issue(customer,device,DateOnly.FromDateTime(BusinessRules.BusinessDate),trial);
        using var db=Open();using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;
        if(trial)
        {
            cmd.CommandText="SELECT EXISTS(SELECT 1 FROM Approvals WHERE Device=$device AND Trial=1)";
            cmd.Parameters.AddWithValue("$device",device.ToString("D"));
            if((long)cmd.ExecuteScalar()!!=0)throw new ArgumentException("This device already has a trial. Download the existing license from History.");
            cmd.Parameters.Clear();
        }
        var envelope=await signer.SignAsync(payload,token);
        cmd.CommandText="INSERT INTO Approvals VALUES($id,$customer,$device,$trial,$issued,$expires,$envelope)";
        cmd.Parameters.AddWithValue("$id",payload.LicenseId.ToString("D"));cmd.Parameters.AddWithValue("$customer",payload.Customer);
        cmd.Parameters.AddWithValue("$device",device.ToString("D"));cmd.Parameters.AddWithValue("$trial",trial);
        cmd.Parameters.AddWithValue("$issued",payload.Issued.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$expires",payload.ExpiresOn is DateOnly end?end.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture):DBNull.Value);
        cmd.Parameters.AddWithValue("$envelope",envelope);cmd.ExecuteNonQuery();token.ThrowIfCancellationRequested();transaction.Commit();
        return new(payload.LicenseId,payload.Customer,device,trial,payload.Issued,payload.ExpiresOn);
    }
    public IReadOnlyList<Approval> Recent(Guid? device=null)
    {
        using var db=Open();using var cmd=db.CreateCommand();
        const string columns="SELECT Id,Customer,Device,Trial,Issued,ExpiresOn FROM Approvals";
        if(device is Guid id)
        {
            cmd.CommandText=columns+" WHERE Device=$device ORDER BY rowid DESC";
            cmd.Parameters.AddWithValue("$device",id.ToString("D"));
        }
        else cmd.CommandText=columns+" ORDER BY rowid DESC LIMIT 100";
        using var rows=cmd.ExecuteReader();var result=new List<Approval>();
        while(rows.Read())result.Add(new(Guid.Parse(rows.GetString(0)),rows.GetString(1),Guid.Parse(rows.GetString(2)),rows.GetBoolean(3),
            DateOnly.ParseExact(rows.GetString(4),"yyyy-MM-dd"),rows.IsDBNull(5)?null:DateOnly.ParseExact(rows.GetString(5),"yyyy-MM-dd")));
        return result;
    }
    public string? Download(Guid id)
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT Envelope FROM Approvals WHERE Id=$id";
        cmd.Parameters.AddWithValue("$id",id.ToString("D"));return cmd.ExecuteScalar() as string;
    }
}
