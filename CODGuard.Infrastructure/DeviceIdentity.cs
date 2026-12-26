using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace CODGuard.Infrastructure;

[SupportedOSPlatform("windows")]
public static class DeviceIdentity
{
    public static Guid Current()
    {
        using var hive=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
        using var key=hive.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
        if(!Guid.TryParse(key?.GetValue("MachineGuid") as string,out var machine)||machine==Guid.Empty)
            return Guid.Empty;
        return Derive(machine, FirmwareUuid());
    }

    public static Guid Derive(Guid machine,Guid firmware)
    {
        if(machine==Guid.Empty)return Guid.Empty;
        var digest=SHA256.HashData(Encoding.UTF8.GetBytes($"CODGuardLK-device-v1|{machine:D}|{firmware:D}"));
        return new Guid(digest.AsSpan(0,16));
    }

    private static Guid FirmwareUuid()
    {
        const uint rsmb=0x52534D42;
        var length=GetSystemFirmwareTable(rsmb,0,null,0);
        if(length<8||length>1024*1024)return Guid.Empty;
        var data=new byte[length];
        if(GetSystemFirmwareTable(rsmb,0,data,length)!=length)return Guid.Empty;
        return ReadFirmwareUuid(data);
    }

    internal static Guid ReadFirmwareUuid(byte[] data)
    {
        if(data.Length<8)return Guid.Empty;
        uint length=BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4,4));
        if(length>data.Length-8)return Guid.Empty;
        int end=8+(int)length;
        for(int index=8;index+4<=end;)
        {
            int type=data[index],size=data[index+1];
            if(size<4||index+size>end)break;
            if(type==1&&size>=24)
            {
                var uuid=data.AsSpan(index+8,16);
                if(uuid.ToArray().All(b=>b==0)||uuid.ToArray().All(b=>b==255))return Guid.Empty;
                return new Guid(uuid);
            }
            if(type==127)break;
            index+=size;
            while(index+1<end&&(data[index]!=0||data[index+1]!=0))index++;
            index+=2;
        }
        return Guid.Empty;
    }

    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern uint GetSystemFirmwareTable(uint provider,uint table,[Out] byte[]? buffer,uint size);
}
