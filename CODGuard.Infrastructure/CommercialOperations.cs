using System.Security.Cryptography;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    public CommercialSettings CommercialPreferences()
    {
        using var db=Open();
        return db.Set<CommercialSettings>().AsNoTracking().Single();
    }
    public void SaveCommercialPreferences(CommercialSettings input)
    {
        Require(input.ReceiptWidth is 58 or 80 && input.DateFormat is "yyyy-MM-dd" or "dd/MM/yyyy" or "dd MMM yyyy" &&
            input.CurrencyFormat is "N2" or "F2","Choose valid paper, date and currency formats.");
        Require(input.BackupHours is 0 or 24 or 168 && input.BackupKeep is >=1 and <=50,"Choose a valid backup schedule and retention.");
        Require(input.Logo is null || input.Logo.Length<=2_000_000,"Logo must be at most 2 MB.");
        using var db=Open();
        var row=db.Set<CommercialSettings>().Single();
        row.Logo=input.Logo;row.ReceiptWidth=input.ReceiptWidth;row.DateFormat=input.DateFormat;row.CurrencyFormat=input.CurrencyFormat;
        row.DefaultCourierId=input.DefaultCourierId;row.BackupHours=input.BackupHours;row.BackupKeep=input.BackupKeep;row.IncludeReportLogo=input.IncludeReportLogo;
        Audit(db,"Settings",1,"CommercialSettingsSaved");db.SaveChanges();
    }
    public bool CheckLock(string password)
    {
        var row=CommercialPreferences();
        return row.LockHash is null || row.LockSalt is not null &&
            CryptographicOperations.FixedTimeEquals(row.LockHash,DerivePassword(password,row.LockSalt));
    }
    public void ChangeLock(string currentPassword,string newPassword)
    {
        Require(newPassword.Length==0 || newPassword.Length is >=10 and <=256,"Use a password of 10 to 256 characters, or leave it blank to remove the lock.");
        using var db=Open();
        var row=db.Set<CommercialSettings>().Single();
        Require(row.LockHash is null||row.LockSalt is not null&&
            CryptographicOperations.FixedTimeEquals(row.LockHash,DerivePassword(currentPassword,row.LockSalt)),"Current password is incorrect.");
        row.LockSalt=newPassword.Length==0?null:RandomNumberGenerator.GetBytes(16);
        row.LockHash=row.LockSalt is null?null:DerivePassword(newPassword,row.LockSalt);
        Audit(db,"Settings",1,"ApplicationLockChanged");db.SaveChanges();
    }
    internal static byte[] DerivePassword(string password,byte[] salt)=>
        Rfc2898DeriveBytes.Pbkdf2(password,salt,600_000,HashAlgorithmName.SHA256,32);
}
