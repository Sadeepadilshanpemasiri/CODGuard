using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using ClosedXML.Excel;
using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CODGuard.Tests;

[SupportedOSPlatform("windows")]
public sealed class CommercialTests : IDisposable
{
    private readonly string root=Path.Combine(Path.GetTempPath(),"CODGuardTests",Guid.NewGuid().ToString("N"));
    private LocalWorkspace? workspace;
    private LocalWorkspace Open()
    {
        workspace=new LocalWorkspace(Path.Combine(root,"workspace"));
        workspace.Setup(new("සිංහල தமிழ்","Owner","","","en","Light",Path.Combine(root,"backup")),"Courier",false);
        return workspace;
    }

    [Fact]
    public void BackupRestoresWalAndAttachmentsAndPreservesCurrentCopy()
    {
        var ws=Open();
        var ops=new BusinessOperations(ws);var backup=new WorkspaceBackup(ws);
        using var wal=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=ws.DataPath,Pooling=false}.ToString());
        wal.Open();using var cmd=wal.CreateCommand();cmd.CommandText="PRAGMA journal_mode=WAL;";Assert.Equal("wal",cmd.ExecuteScalar());
        var today=BusinessRules.BusinessDate;
        var expense=ops.SaveExpense(new(0,today,"Rent","Evidence included",12345,"TEST",null,null,true,false,"receipt.pdf",[1,2,3],"Recorded"));
        var directory=Path.Combine(root,"backup");
        var file=backup.Create(directory,"test-passphrase-2026");
        Assert.Throws<ArgumentException>(()=>backup.Preview(file,"wrong password"));
        var preview=backup.Preview(file,"test-passphrase-2026");Assert.True(preview.Encrypted);
        Assert.Equal("සිංහල தமிழ்",preview.Business);
        ops.ReverseExpense(expense,"Changed after backup");
        Assert.Throws<ArgumentException>(()=>backup.Restore(file,"test-passphrase-2026",directory,"changed-preview"));
        var safety=backup.Restore(file,"test-passphrase-2026",directory,preview.Fingerprint);
        Assert.True(File.Exists(safety));Assert.False(ops.ExpenseRows(new(today,today)).Single().Voided);
        Assert.Equal(new byte[]{1,2,3},ops.ExpenseAttachment(expense).Data);
        var reopened=new LocalWorkspace(Path.GetDirectoryName(ws.DataPath)!);
        Assert.Equal("සිංහල தமிழ்",reopened.Load()!.Name);
        var safetyPreview=new WorkspaceBackup(reopened).Preview(safety,"test-passphrase-2026");
        Assert.Equal(Database.CurrentVersion,safetyPreview.Schema);
        var tampered=File.ReadAllBytes(file);tampered[^1]^=1;File.WriteAllBytes(file,tampered);
        Assert.Throws<ArgumentException>(()=>backup.Preview(file,"test-passphrase-2026"));
    }

    [Fact]
    public void InvalidAndAlteredSqliteBackupsAreRejected()
    {
        var ws=Open();var backup=new WorkspaceBackup(ws);var directory=Path.Combine(root,"backup");
        var file=backup.Create(directory);
        using(var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=file,Pooling=false}.ToString()))
        {
            db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE ForeignTable(id INTEGER);";cmd.ExecuteNonQuery();
        }
        Assert.Throws<ArgumentException>(()=>backup.Preview(file,""));
        File.WriteAllBytes(file,[1,2,3]);
        Assert.Throws<SqliteException>(()=>backup.Preview(file,""));
        Assert.Equal("සිංහල தமிழ்",ws.Load()!.Name);
    }

    [Fact]
    public void AutomaticBackupRotationKeepsManualCopies()
    {
        var ws=Open();var backup=new WorkspaceBackup(ws);var directory=Path.Combine(root,"backup");
        var manual=backup.Create(directory);var first=backup.AutoBackup(directory,24,1);
        Assert.NotNull(first);Assert.Null(backup.AutoBackup(directory,24,1));
        File.SetCreationTimeUtc(first!,DateTime.UtcNow.AddDays(-2));
        Assert.NotNull(backup.AutoBackup(directory,24,1));Assert.False(File.Exists(first));
        Assert.True(File.Exists(manual));Assert.Single(Directory.GetFiles(directory,"*-auto-*.sqlite"));
    }

    [Fact]
    public void TrialExpiryKeepsViewingAndBackupAndValidSignedLicenseRestoresWriteAccess()
    {
        var ws=Open();
        using var signer=RSA.Create(2048);
        var date=new DateOnly(2026,1,1);
        var stateRoot=Path.Combine(root,"license");
        var access=new LicenseAccess(stateRoot,signer.ExportSubjectPublicKeyInfoPem(),()=>date);
        var ops=new BusinessOperations(ws,access);
        var input=new CustomerInput(0,"First","0711234567","","Road","Colombo","Colombo","");
        ops.SaveCustomer(input);
        var installation=access.Status().Installation;
        date=date.AddDays(30);
        Assert.False(access.Status().Writable);
        Assert.Throws<InvalidOperationException>(()=>ops.SaveCustomer(input with {Phone="0721234567"}));
        Assert.Throws<InvalidOperationException>(()=>ops.Import("Customers",new([],[]),new Dictionary<string,int>(),false,TestContext.Current.CancellationToken));
        Assert.Single(ops.Customers());
        Assert.True(File.Exists(new WorkspaceBackup(ws).Create(Path.Combine(root,"backup"))));
        var payload=new LicensePayload(Guid.NewGuid(),CommercialLicense.Product,"Test business","Business",date,installation,[CommercialLicense.BusinessWrite]);
        var signed=JsonSerializer.SerializeToUtf8Bytes(payload);
        var signature=signer.SignData(signed,HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
        var envelope=new SignedLicense(Convert.ToBase64String(signed),Convert.ToBase64String(signature));
        var changed=JsonSerializer.SerializeToUtf8Bytes(payload with {Customer="Changed"});
        var file=Path.Combine(root,"test.codguard");
        File.WriteAllText(file,JsonSerializer.Serialize(envelope with {Payload=Convert.ToBase64String(changed)}));
        Assert.Throws<ArgumentException>(()=>access.Import(file));
        File.WriteAllText(file,JsonSerializer.Serialize(envelope));access.Import(file);
        Assert.True(access.Status().Writable);Assert.Equal(payload.LicenseId,access.Status().License!.LicenseId);
        Assert.Throws<ArgumentException>(()=>CommercialLicense.Verify(File.ReadAllText(file),signer.ExportSubjectPublicKeyInfoPem(),Guid.NewGuid(),date));
        var restarted=new LicenseAccess(stateRoot,signer.ExportSubjectPublicKeyInfoPem(),()=>date);
        Assert.Equal(installation,restarted.Status().Installation);Assert.True(restarted.Status().Writable);
        ops.SaveCustomer(input with {Phone="0721234567"});Assert.Equal(2,ops.Customers().Count);
    }

    [Fact]
    public void ReportWorkbookPreservesUnicodeNumericTotalsAndLiteralText()
    {
        var ws=Open();var ops=new BusinessOperations(ws);
        var today=BusinessRules.BusinessDate;
        ops.SaveExpense(new(0,today,"Rent","=1+1 සිංහල தமிழ்",12345,"TEST",null,null,true,false,"",null,"Recorded"));
        var report=ops.Report(new(ReportKind.Expenses,new(today,today)));
        Assert.Single(report.Rows);Assert.Equal(123.45m,report.Total(7));
        var file=Path.Combine(root,"report.xlsx");
        ExcelReports.Save(file,report,new("සිංහල தமிழ்","Expenses",today,"yyyy-MM-dd","N2",null));
        using var book=new XLWorkbook(file);
        var sheet=book.Worksheet(1);
        Assert.Equal("සිංහල தமிழ்",sheet.Cell("A1").GetString());
        Assert.False(sheet.Cell("C6").HasFormula);Assert.Contains("සිංහල தமிழ்",sheet.Cell("C6").GetString());
        Assert.Equal(123.45,sheet.Cell("H6").GetDouble(),2);Assert.Equal(123.45,sheet.Cell("H7").GetDouble(),2);
        foreach(var kind in Enum.GetValues<ReportKind>().Where(k=>k!=ReportKind.CustomerHistory))
        {
            var result=ops.Report(new(kind,new(today,today),ops.Couriers().Single().Id));
            Assert.NotEmpty(result.Columns);
        }
    }

    [Fact]
    public void LocalLockUsesPasswordAndAllowsDeliberateRemoval()
    {
        var ws=Open();var ops=new BusinessOperations(ws);
        ops.ChangeLock("","test-password-123");
        Assert.False(ops.CheckLock("bad password"));Assert.True(ops.CheckLock("test-password-123"));
        Assert.Throws<ArgumentException>(()=>ops.ChangeLock("bad password",""));
        ops.ChangeLock("test-password-123","");Assert.True(ops.CheckLock(""));
    }
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if(Directory.Exists(root))Directory.Delete(root,true);
    }
}
