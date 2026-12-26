using System.Security.Cryptography;
using System.Text.Json;
using CODGuard.Core;
using CODGuard.Application;

namespace CODGuard.Infrastructure;

public sealed record LicenseStatus(Guid Installation, DateOnly TrialEnds, LicensePayload? License, bool Writable, string Message);
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class LicenseAccess(string root, string publicKey, Func<DateOnly>? today = null, Guid? deviceId = null, string? portalPublicKey=null) : IBusinessWriteAccess
{
    private sealed record Trial(Guid Installation, DateOnly Start, DateOnly LastSeen);
    private readonly object gate = new();
    private string TrialPath => Path.Combine(root, "trial.dat");
    private string LicensePath => Path.Combine(root, "license.codguard");
    private DateOnly Today => today?.Invoke() ?? DateOnly.FromDateTime(BusinessRules.BusinessDate);
    public bool HasPublicKey => !string.IsNullOrWhiteSpace(publicKey)||!string.IsNullOrWhiteSpace(portalPublicKey);
    public bool RequiresDeviceApproval => deviceId.HasValue;

    public LicenseStatus Status()
    {
        lock (gate)
        {
            try
            {
                var date = Today;
                if(deviceId is Guid device)
                {
                    if(device==Guid.Empty)return new(device,default,null,false,"Device identification is unavailable. Existing records remain readable.");
                    if(!File.Exists(LicensePath))return new(device,default,null,false,"Activation required. Send your Device ID to the issuer for approval.");
                    try
                    {
                        var signed=Verify(ReadLicense(LicensePath),device,date,true);
                        bool allowed=signed.Entitlements.Contains(CommercialLicense.BusinessWrite);
                        if(signed.ExpiresOn is DateOnly expires)
                        {
                            var lastSeen=UpdateTrialClock(date);
                            allowed=allowed&&date>=lastSeen&&date<expires;
                            return new(device,expires,signed,allowed,allowed?$"Trial active through {expires.AddDays(-1):yyyy-MM-dd}.":"Trial expired or local date needs correction. Records, exports and backups remain available.");
                        }
                        return new(device,default,signed,allowed,allowed?"Device activated · Version 1 license":"This license grants read-only access.");
                    }
                    catch(ArgumentException){return new(device,default,null,false,"License is invalid for this device. Existing records remain readable.");}
                }
                var trial = ReadTrial(date);
                var end = trial.Start.AddDays(30);
                if (date > trial.LastSeen) WriteTrial(trial with { LastSeen = date });
                if (File.Exists(LicensePath))
                {
                    try
                    {
                        var license = Verify(ReadLicense(LicensePath),trial.Installation,date,false);
                        if(license.ExpiresOn.HasValue)throw new ArgumentException("Owner-approved trials require device activation mode.");
                        return new(trial.Installation, end, license, license.Entitlements.Contains(CommercialLicense.BusinessWrite),
                            license.Entitlements.Contains(CommercialLicense.BusinessWrite) ? "Perpetual version 1 license active." : "This license grants read-only access.");
                    }
                    catch (ArgumentException) { return new(trial.Installation, end, null, false, "Stored license is invalid. Records, exports and backups remain available."); }
                }
                var active = date >= trial.LastSeen && date < end;
                return new(trial.Installation, end, null, active, active ? $"Trial active through {end.AddDays(-1):yyyy-MM-dd}." :
                    "Trial expired or local date needs correction. Records, exports and backups remain available.");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or ArgumentException)
            {
                return new(deviceId??Guid.Empty, default, null, false, "Local activation state could not be read. Existing records remain available.");
            }
        }
    }

    public void Import(string path)
    {
        lock (gate)
        {
            Directory.CreateDirectory(root);
            var identity = deviceId ?? ReadTrial(Today).Installation;
            if(identity==Guid.Empty)throw new ArgumentException("Device identification is unavailable.");
            var text = ReadLicense(path);
            var incoming=Verify(text,identity,Today,deviceId.HasValue);
            if(incoming.ExpiresOn is DateOnly expires)
            {
                if(!deviceId.HasValue||Today>=expires||Today<UpdateTrialClock(Today))throw new ArgumentException("Trial is expired or the device date needs correction.");
                if(Status() is { Writable:true, License:{ExpiresOn:null} })throw new ArgumentException("This device already has a paid license.");
            }
            AtomicWrite(LicensePath, System.Text.Encoding.UTF8.GetBytes(text));
        }
    }

    private LicensePayload Verify(string text,Guid identity,DateOnly date,bool bound)
    {
        try{return CommercialLicense.Verify(text,publicKey,identity,date,bound);}
        catch(ArgumentException) when(!string.IsNullOrWhiteSpace(portalPublicKey))
        {return CommercialLicense.Verify(text,portalPublicKey,identity,date,bound);}
    }

    private DateOnly UpdateTrialClock(DateOnly today)
    {
        var path=Path.Combine(root,"approved-trial.dat");
        DateOnly last=today;
        if(File.Exists(path))
        {
            if(new FileInfo(path).Length>8192)throw new CryptographicException("Invalid trial state.");
            last=JsonSerializer.Deserialize<DateOnly>(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser));
            if(last==default)throw new CryptographicException("Invalid trial state.");
        }
        if(!File.Exists(path)||today>last)
            AtomicWrite(path,ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(today),null,DataProtectionScope.CurrentUser));
        return last;
    }

    public void RequireWrite()
    {
        var status = Status();
        if (!status.Writable) throw new InvalidOperationException(status.Message);
    }

    private Trial ReadTrial(DateOnly date)
    {
        Directory.CreateDirectory(root);
        if (!File.Exists(TrialPath))
        {
            var trial = new Trial(Guid.NewGuid(), date, date);
            WriteTrial(trial);
            return trial;
        }
        if (new FileInfo(TrialPath).Length > 8192) throw new CryptographicException("Invalid trial state.");
        var clear = ProtectedData.Unprotect(File.ReadAllBytes(TrialPath), null, DataProtectionScope.CurrentUser);
        var result = JsonSerializer.Deserialize<Trial>(clear) ?? throw new CryptographicException("Invalid trial state.");
        if(result.Installation==Guid.Empty || result.Start==default || result.LastSeen<result.Start)
            throw new CryptographicException("Invalid trial state.");
        return result;
    }
    private void WriteTrial(Trial state) => AtomicWrite(TrialPath,
        ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(state), null, DataProtectionScope.CurrentUser));

    private static string ReadLicense(string path)
    {
        if (new FileInfo(path).Length > 16_384) throw new ArgumentException("License file is too large.");
        return File.ReadAllText(path);
    }
    internal static void AtomicWrite(string path, byte[] data)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, data); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
