using System.Security.Cryptography;
using CODGuard.Application;
using Microsoft.Data.Sqlite;

namespace CODGuard.Infrastructure;

public sealed record BackupPreview(int Schema, string Business, int Orders, int Shipments, bool Encrypted, string Fingerprint);
public sealed class WorkspaceBackup(IWorkspace workspace)
{
    private const long MaxEncryptedBytes = 256L * 1024 * 1024;
    private static readonly byte[] Header = "CODGUARD-BACKUP-1"u8.ToArray();
    private readonly object gate = new();
    private string WorkspaceDirectory => Path.GetDirectoryName(workspace.DataPath)!;
    private string Prefix => workspace.IsDemo ? "codguard-demo" : "codguard-business";
    private string Temporary() => Path.Combine(WorkspaceDirectory, ".snapshot-" + Guid.NewGuid().ToString("N") + ".sqlite");

    public string Create(string directory, string password = "", string kind = "manual")
    {
        lock (gate)
        {
            if (!Path.IsPathFullyQualified(directory)) throw new ArgumentException("Choose an absolute backup directory.");
            if (kind is not ("manual" or "auto" or "safety" or "export")) throw new ArgumentException("Unknown backup kind.");
            if (password.Length != 0 && password.Length is < 10 or > 256) throw new ArgumentException("Use a backup password of 10 to 256 characters.");
            Directory.CreateDirectory(directory);
            var temp = Temporary();
            var target = Path.Combine(directory, $"{Prefix}-{kind}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}" +
                (password.Length == 0 ? ".sqlite" : ".cgbackup"));
            var pending = target + ".tmp";
            try
            {
                Copy(workspace.DataPath, temp);
                Inspect(temp, false, "");
                if (password.Length == 0) File.Copy(temp,pending);
                else Encrypt(temp,pending,password);
                File.Move(pending,target);
                return target;
            }
            finally { DeleteTemp(temp); if(File.Exists(pending)) File.Delete(pending); }
        }
    }

    public string? AutoBackup(string directory, int hours, int keep)
    {
        lock(gate)
        {
            if(hours==0) return null;
            if(hours is not (24 or 168) || keep is <1 or >50) throw new ArgumentException("Invalid backup schedule.");
            Directory.CreateDirectory(directory);
            var files=Directory.EnumerateFiles(directory,Prefix+"-auto-*.sqlite").OrderByDescending(Path.GetFileName,StringComparer.Ordinal).ToArray();
            if(files.Length>0 && DateTime.UtcNow-File.GetCreationTimeUtc(files[0])<TimeSpan.FromHours(hours)) return null;
            var created=Create(directory,"","auto");
            foreach(var f in files.Skip(keep-1)) File.Delete(f);
            return created;
        }
    }

    public BackupPreview Preview(string source, string password)
    {
        lock(gate)
        {
            var temp=Temporary();
            try { return Stage(source,password,temp); }
            finally { DeleteTemp(temp); }
        }
    }

    public string Restore(string source,string password,string safetyDirectory,string previewFingerprint)
    {
        lock(gate)
        {
            var temp=Temporary();
            try
            {
                var preview=Stage(source,password,temp);
                if(!string.Equals(preview.Fingerprint,previewFingerprint,StringComparison.Ordinal))
                    throw new ArgumentException("Backup changed after preview. Preview it again.");
                Database.Initialize(temp);
                var safety=Create(safetyDirectory,password,"safety");
                Copy(temp,workspace.DataPath);
                return safety;
            }
            finally { DeleteTemp(temp); }
        }
    }

    public void ClearWorkspace(string confirmation)
    {
        if(confirmation!="DELETE WORKSPACE") throw new ArgumentException("Type DELETE WORKSPACE to confirm deletion.");
        lock(gate)
        {
            var temp=Temporary();
            try { Database.Initialize(temp); Copy(temp,workspace.DataPath); }
            finally { DeleteTemp(temp); }
        }
    }

    private BackupPreview Stage(string source,string password,string target)
    {
        if (string.Equals(Path.GetFullPath(source),Path.GetFullPath(workspace.DataPath),StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select a backup file, separate from the active database.");
        var encrypted=Path.GetExtension(source).Equals(".cgbackup",StringComparison.OrdinalIgnoreCase);
        if(encrypted) Decrypt(source,target,password);
        else File.Copy(source,target);
        using var file=File.OpenRead(target);
        return Inspect(target,encrypted,Convert.ToHexString(SHA256.HashData(file)));
    }

    private BackupPreview Inspect(string path,bool encrypted,string fingerprint)
    {
        using var connection=Connect(path,SqliteOpenMode.ReadOnly);
        using var cmd=connection.CreateCommand();
        cmd.CommandText="PRAGMA trusted_schema=OFF; PRAGMA cell_size_check=ON;";
        cmd.ExecuteNonQuery();
        cmd.CommandText="PRAGMA integrity_check;";
        if(!Equals(cmd.ExecuteScalar(),"ok")) throw new ArgumentException("Backup failed SQLite integrity validation.");
        cmd.CommandText="PRAGMA foreign_key_check;";
        using(var rows=cmd.ExecuteReader()) if(rows.Read()) throw new ArgumentException("Backup has broken foreign keys.");
        cmd.CommandText="SELECT MAX(Version) FROM SchemaVersions;";
        var version=cmd.ExecuteScalar() is long value ? value : 0;
        if(version is <1 or >Database.CurrentVersion) throw new ArgumentException("Backup schema version is unsupported.");
        var reference=Temporary();
        try
        {
            Database.Initialize(reference,(int)version);
            using var expected=Connect(reference,SqliteOpenMode.ReadOnly);
            if(!Schema(expected).SequenceEqual(Schema(connection),StringComparer.Ordinal))
                throw new ArgumentException("Backup schema does not match CODGuard LK.");
        }
        finally { DeleteTemp(reference); }
        cmd.CommandText="SELECT Name FROM BusinessProfiles LIMIT 1;";
        var name=cmd.ExecuteScalar() as string??"";
        cmd.CommandText="SELECT COUNT(*) FROM Orders;";
        var orders=Convert.ToInt32(cmd.ExecuteScalar());
        cmd.CommandText="SELECT COUNT(*) FROM Shipments;";
        return new((int)version,name,orders,Convert.ToInt32(cmd.ExecuteScalar()),encrypted,fingerprint);
    }

    private static List<string> Schema(SqliteConnection connection)
    {
        using var cmd=connection.CreateCommand();
        cmd.CommandText="SELECT type,name,sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type,name;";
        using var reader=cmd.ExecuteReader();
        var result=new List<string>();
        while(reader.Read()) result.Add(reader.GetString(0)+"\n"+reader.GetString(1)+"\n"+reader.GetString(2));
        return result;
    }
    private static SqliteConnection Connect(string path,SqliteOpenMode mode)
    {
        var connection=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Mode=mode,Pooling=false,ForeignKeys=true,DefaultTimeout=10}.ToString());
        try { connection.Open(); return connection; }
        catch { connection.Dispose(); throw; }
    }
    private static void Copy(string source,string target)
    {
        using var from=Connect(source,SqliteOpenMode.ReadOnly);
        using var to=Connect(target,SqliteOpenMode.ReadWriteCreate);
        from.BackupDatabase(to);
    }
    private static void DeleteTemp(string file)
    {
        SqliteConnection.ClearPool(new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=file,ForeignKeys=true,DefaultTimeout=10}.ToString()));
        foreach(var path in new[]{file,file+"-wal",file+"-shm",file+"-journal"})
            if(File.Exists(path)) File.Delete(path);
    }
    private static void Encrypt(string source,string target,string password)
    {
        if(new FileInfo(source).Length>MaxEncryptedBytes) throw new ArgumentException("Encrypted backup supports databases up to 256 MB.");
        var bytes=File.ReadAllBytes(source);
        var salt=RandomNumberGenerator.GetBytes(16);var nonce=RandomNumberGenerator.GetBytes(12);
        var cipher=new byte[bytes.Length];var tag=new byte[16];
        var key=BusinessOperations.DerivePassword(password,salt);
        try { using var aes=new AesGcm(key,tag.Length);aes.Encrypt(nonce,bytes,cipher,tag,Header); }
        finally { CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(bytes); }
        using var output=new FileStream(target,FileMode.CreateNew);
        foreach(var section in new[]{Header,salt,nonce,tag,cipher}) output.Write(section);
    }
    private static void Decrypt(string source,string target,string password)
    {
        var offset=Header.Length+16+12+16;
        var length=new FileInfo(source).Length;
        if(length<=offset||length>MaxEncryptedBytes+offset||password.Length==0) throw new ArgumentException("Enter the backup password and select a valid encrypted backup.");
        var data=File.ReadAllBytes(source);
        if(!data.AsSpan(0,Header.Length).SequenceEqual(Header)) throw new ArgumentException("Encrypted backup header is invalid.");
        var clear=new byte[data.Length-offset];
        var key=BusinessOperations.DerivePassword(password,data.AsSpan(Header.Length,16).ToArray());
        try
        {
            using var aes=new AesGcm(key,16);
            aes.Decrypt(data.AsSpan(Header.Length+16,12),data.AsSpan(offset),data.AsSpan(Header.Length+28,16),clear,Header);
            File.WriteAllBytes(target,clear);
        }
        catch(CryptographicException e) { throw new ArgumentException("Incorrect backup password or damaged backup.",e); }
        finally { CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(clear); }
    }
}
