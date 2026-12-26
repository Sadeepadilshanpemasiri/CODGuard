using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CODGuard.Application;
using CODGuard.Core;

namespace CODGuard.Infrastructure;

public static partial class StatementFiles
{
    public static readonly string[] Fields = ["Tracking number","Waybill number","External order reference","Delivery date","Delivery status",
        "COD collected","Delivery charge","Return charge","COD fee","Other deductions","Net settlement amount","Settlement date","Settlement transaction reference"];
    public static readonly string[] DateFormats = ["yyyy-MM-dd","dd/MM/yyyy","MM/dd/yyyy","dd-MM-yyyy"];
    private static readonly HashSet<string> MoneyFields = new(Fields.Skip(5).Take(6),StringComparer.Ordinal);
    [GeneratedRegex(@"^[+-]?(?:[0-9]+|[0-9]{1,3}(?:,[0-9]{3})+)(?:\.[0-9]{1,2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();

    public static StatementSource Read(string path, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        var info = new FileInfo(path);
        if (info.Length > 25*1024*1024) throw new ArgumentException("Statement files must be smaller than 25 MB.");
        var before = Fingerprint(path);
        ImportTable table;
        try { table=Spreadsheets.Read(path,cancellation); }
        catch(Exception ex) when(ex is IOException or FormatException or InvalidDataException or InvalidOperationException or System.Xml.XmlException or Microsoft.VisualBasic.FileIO.MalformedLineException)
        { throw new ArgumentException("Could not read the statement. Check that it is a valid CSV or XLSX file.",ex); }
        cancellation.ThrowIfCancellationRequested();
        var after = Fingerprint(path);
        if(before!=after)throw new ArgumentException("Statement changed while it was being read. Choose the file again.");
        return new(info.Name,info.Length,before,table);
    }

    private static string Fingerprint(string path)
    {
        using var source=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source));
    }
    internal static string Hash(params object?[] values) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(values))));

    public static void ValidateMapping(StatementSource source,string type,IReadOnlyDictionary<string,int> mapping,string dateFormat)
    {
        if(!ReconciliationRules.StatementTypes.Contains(type))throw new ArgumentException("Choose a statement type.");
        if(!DateFormats.Contains(dateFormat))throw new ArgumentException("Choose the CSV date format used in the file.");
        if(mapping.Any(p=>!Fields.Contains(p.Key)||p.Value< -1||p.Value>=source.Table.Headers.Count))
            throw new ArgumentException("Invalid statement column mapping.");
        var mapped=mapping.Values.Where(i=>i>=0).ToArray();
        if(mapped.Distinct().Count()!=mapped.Length)throw new ArgumentException("Map each source column to only one field.");
        bool Has(string key)=>mapping.TryGetValue(key,out var index)&&index>=0;
        if(!Has("Tracking number")&&!Has("Waybill number")&&!Has("External order reference"))
            throw new ArgumentException("Map at least one shipment identifier.");
        if(type!=ReconciliationRules.Collection&&(!Has("Net settlement amount")||!Has("Settlement transaction reference")))
            throw new ArgumentException("Remittance and adjustment statements require net amount and transaction reference columns.");
    }

    internal static StatementRecord Parse(ImportRow row,long courier,string type,IReadOnlyDictionary<string,int> mapping,string dateFormat)
    {
        var entry=new StatementRecord { CourierCompanyId=courier,StatementType=type,SourceRow=row.Number,SourceJson=JsonSerializer.Serialize(row.Values) };
        string Get(string field)=>mapping.TryGetValue(field,out var i)&&i>=0&&i<row.Values.Count?row.Values[i].Trim():"";
        try
        {
            if(row.Error.Length>0)throw new ArgumentException(row.Error);
            var reverse=mapping.Where(p=>p.Value>=0).ToDictionary(p=>p.Value,p=>p.Key);
            for(var i=0;i<row.Values.Count;i++)
            {
                if(!Spreadsheets.IsFormula(row.Values[i]))continue;
                if(reverse.TryGetValue(i,out var field)&&MoneyFields.Contains(field)&&AmountPattern().IsMatch(row.Values[i].Trim()))continue;
                throw new ArgumentException("Formula-like spreadsheet value rejected.");
            }
            entry.Tracking=Get("Tracking number");entry.Waybill=Get("Waybill number");entry.ExternalReference=Get("External order reference");
            entry.DeliveryDate=Date(Get("Delivery date"),dateFormat,"delivery date");
            entry.DeliveryStatus=ReconciliationRules.NormalizeDeliveryStatus(Get("Delivery status"));
            entry.CodMinor=Amount(Get("COD collected"),"COD collected");
            entry.DeliveryFeeMinor=Amount(Get("Delivery charge"),"delivery charge");
            entry.ReturnFeeMinor=Amount(Get("Return charge"),"return charge");
            entry.CodFeeMinor=Amount(Get("COD fee"),"COD fee");
            entry.OtherDeductionMinor=Amount(Get("Other deductions"),"other deductions");
            entry.NetMinor=Amount(Get("Net settlement amount"),"net settlement amount",type!=ReconciliationRules.Collection);
            entry.SettlementDate=Date(Get("Settlement date"),dateFormat,"settlement date");
            entry.TransactionReference=Get("Settlement transaction reference");
            entry.NormalizedTransactionReference=ReconciliationRules.Reference(entry.TransactionReference);
            if(string.IsNullOrEmpty(ReconciliationRules.Tracking(entry.Tracking))&&string.IsNullOrEmpty(ReconciliationRules.Tracking(entry.Waybill))&&string.IsNullOrEmpty(entry.ExternalReference))
                throw new ArgumentException("Shipment identifier is required.");
            if(type!=ReconciliationRules.Collection)
            {
                if(entry.NetMinor is null||entry.NormalizedTransactionReference.Length==0)
                    throw new ArgumentException("Net amount and settlement transaction reference are required.");
                if(type==ReconciliationRules.Adjustment&&entry.NetMinor==0)throw new ArgumentException("Adjustment amount must be nonzero.");
                // A negative row in a remittance statement is an explicit adjustment requiring review.
                if(type==ReconciliationRules.Remittance&&entry.NetMinor<0)entry.StatementType=ReconciliationRules.Adjustment;
            }
        }
        catch(Exception ex) when(ex is ArgumentException or OverflowException)
        {
            entry.ValidationError=ex.Message;entry.State="Invalid";entry.MatchKind="Invalid";entry.MatchReason=ex.Message;entry.RequiresReview=true;
        }
        entry.Fingerprint=Hash(entry.StatementType,ReconciliationRules.Tracking(entry.Tracking),ReconciliationRules.Tracking(entry.Waybill),
            ReconciliationRules.Reference(entry.ExternalReference),entry.DeliveryDate,ReconciliationRules.Reference(entry.DeliveryStatus),
            entry.CodMinor,entry.DeliveryFeeMinor,entry.ReturnFeeMinor,entry.CodFeeMinor,entry.OtherDeductionMinor,entry.NetMinor,
            entry.SettlementDate,entry.NormalizedTransactionReference,entry.ValidationError.Length>0?entry.SourceJson:"");
        return entry;
    }
    private static long? Amount(string value,string field,bool signed=false)
    {
        if(value.Length==0)return null;
        if(!AmountPattern().IsMatch(value)||!decimal.TryParse(value,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint|NumberStyles.AllowThousands,
            CultureInfo.InvariantCulture,out var parsed)||(!signed&&parsed<0))
            throw new ArgumentException($"Invalid {field}. Use an exact LKR amount with up to two decimal places.");
        var minor=Money.ToMinorUnits(parsed);
        if(minor==long.MinValue)throw new ArgumentException($"Invalid {field}: amount is outside the supported range.");
        return minor;
    }
    private static DateTime? Date(string value,string format,string field)
    {
        if(value.Length==0)return null;
        // Excel date cells are already normalized by the shared reader.
        if(DateTime.TryParseExact(value, new[]{"yyyy-MM-dd",format},CultureInfo.InvariantCulture,DateTimeStyles.None,out var date))return date.Date;
        throw new ArgumentException($"Invalid {field}. Choose the statement's date format.");
    }

    public static void Synthetic(string path,string type)
    {
        if(!ReconciliationRules.StatementTypes.Contains(type))throw new ArgumentException("Choose a statement type.");
        // Clearly fictitious input; the same tracking identifiers are used in the optional demo fixture.
        string[] Row(string tracking,string reference,string cod,string fee,string net,string status) =>
            [tracking,"","","2026-01-01",status,cod,fee,"0","0","0",net,"2026-01-05",reference];
        IReadOnlyList<string>[] rows=type switch
        {
            ReconciliationRules.Collection => [Row("SYNTH-A","SYNTH-COL-1","5000","300","","Delivered"),Row("SYNTH-B","SYNTH-COL-2","3000","150","","Delivered")],
            ReconciliationRules.Adjustment => [Row("SYNTH-B","SYNTH-ADJ-1","","","-350.00","Delivered")],
            _ => [Row("SYNTH-A","SYNTH-PAY-1","5000","300","4700","Delivered"),Row("SYNTH-B","SYNTH-PAY-2","3000","150","2500","Delivered")]
        };
        // Signed adjustment is a numeric cell, so avoid the text export escape by writing the actual signed value.
        if(type==ReconciliationRules.Adjustment && Path.GetExtension(path).Equals(".csv",StringComparison.OrdinalIgnoreCase))
        {
            using var writer=new StreamWriter(path,false,new UTF8Encoding(true));
            writer.WriteLine(string.Join(",",Fields));
            foreach(var row in rows)writer.WriteLine(string.Join(",",row));
        }
        else if(type==ReconciliationRules.Adjustment && Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))
        {
            using var workbook=new ClosedXML.Excel.XLWorkbook();var sheet=workbook.AddWorksheet("SYNTHETIC");
            for(var i=0;i<Fields.Length;i++){sheet.Cell(1,i+1).Value=Fields[i];if(i==10)sheet.Cell(2,i+1).Value=-350;else sheet.Cell(2,i+1).Value=rows[0][i];}
            workbook.SaveAs(path);
        }
        else Spreadsheets.Export(path,Fields,rows);
    }
}

