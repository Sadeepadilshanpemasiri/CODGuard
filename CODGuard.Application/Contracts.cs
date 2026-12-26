using System.IO;

namespace CODGuard.Application;

public sealed record BusinessSettings(string Name, string Owner, string Phone, string Email,
    string Language, string Theme, string BackupPath)
{
    public static BusinessSettings Empty(string backupPath) => new("", "", "", "", "en", "Light", backupPath);
    public void ValidateProfile()
    {
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Owner))
            throw new ValidationException("RequiredNames");
        if (Name.Length > 200 || Owner.Length > 200 || Phone.Length > 50 || Email.Length > 254)
            throw new ValidationException("FieldTooLong");
    }
    public void Validate()
    {
        ValidateProfile();
        if (Language is not ("en" or "si" or "ta") || Theme is not ("Light" or "Dark"))
            throw new ValidationException("InvalidPreferences");
        if (string.IsNullOrWhiteSpace(BackupPath) || !Path.IsPathFullyQualified(BackupPath))
            throw new ValidationException("InvalidBackup");
    }
}
public sealed class ValidationException(string key) : Exception(key);
public sealed record DashboardSummary(int Orders, int Shipments, int Couriers, int Customers);
public interface IWorkspace
{
    bool IsDemo { get; }
    string DataPath { get; }
    BusinessSettings? Load();
    void Setup(BusinessSettings settings, string courier, bool demo);
    void Save(BusinessSettings settings);
    DashboardSummary Summary();
    void ExitDemo();
}
public interface ILocalLog
{
    void Info(string eventName);
    void Error(string eventName, Exception exception);
}
public interface IBusinessWriteAccess
{
    void RequireWrite();
}
