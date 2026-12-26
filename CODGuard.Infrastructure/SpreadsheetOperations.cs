using System.Globalization;
using System.IO.Compression;
using ClosedXML.Excel;
using CODGuard.Application;
using CODGuard.Core;
using Microsoft.VisualBasic.FileIO;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public static class Spreadsheets
{
    public static string[] Fields(string kind) => kind switch
    {
        "Customers" => ["Name", "Phone", "AlternatePhone", "Address", "District", "City", "Notes"],
        "Products" => ["SKU", "Name", "Category", "Variant", "Supplier", "Cost", "Price", "ReorderLevel", "OpeningStock"],
        "Orders" => ["Reference", "Date", "Phone", "Name", "Address", "District", "City", "Channel", "PaymentMethod", "SKU", "Quantity", "Price", "Discount", "Delivery", "CourierCharge", "Advance", "Notes"],
        _ => throw new ArgumentException("Unknown import type.")
    };

    public static ImportTable Read(string path, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (new FileInfo(path).Length > 25 * 1024 * 1024) throw new ArgumentException("Import files must be smaller than 25 MB.");
        var rows = new List<ImportRow>();
        string[] headers;
        if (Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            // Own the stream so a malformed package cannot leave the source file locked if workbook construction fails.
            using var input = File.OpenRead(path);
            using (var package = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true))
            {
                if (package.Entries.Count > 4096 || package.Entries.Sum(entry => (decimal)entry.Length) > 128 * 1024 * 1024)
                    throw new ArgumentException("Excel package expands beyond the import limits.");
            }
            input.Position = 0;
            cancellation.ThrowIfCancellationRequested();
            using var workbook = new XLWorkbook(input);
            var sheet = workbook.Worksheets.First();
            int end = sheet.LastRowUsed()?.RowNumber() ?? 0, width = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            if (end < 1 || width < 1 || end > 10001 || width > 100) throw new ArgumentException("Use 1–10,000 data rows and at most 100 columns.");
            if (sheet.Row(1).Cells(1, width).Any(c => c.HasFormula)) throw new ArgumentException("Formula headers are not allowed.");
            headers = sheet.Row(1).Cells(1, width).Select(Value).ToArray();
            for (var index = 2; index <= end; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                var cells = sheet.Row(index).Cells(1, width).ToArray();
                if (cells.All(c => c.IsEmpty())) continue;
                var error = cells.Any(c => c.HasFormula) ? "Spreadsheet formula rejected." : "";
                rows.Add(new(index, cells.Select(c => c.HasFormula ? "" : Value(c)).ToArray(), error));
            }
        }
        else if (Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            using var parser = new TextFieldParser(path);
            parser.SetDelimiters(","); parser.HasFieldsEnclosedInQuotes = true; parser.TrimWhiteSpace = false;
            headers = parser.ReadFields() ?? throw new ArgumentException("Missing CSV header.");
            while (!parser.EndOfData)
            {
                cancellation.ThrowIfCancellationRequested();
                if (rows.Count >= 10000) throw new ArgumentException("Import limit is 10,000 data rows.");
                var number = checked((int)parser.LineNumber);
                try
                {
                    var values = parser.ReadFields() ?? [];
                    rows.Add(new(number, values, values.Length == headers.Length ? "" : "Column count does not match the header."));
                }
                catch (MalformedLineException) { rows.Add(new(number, [], "Malformed CSV row.")); }
            }
        }
        else throw new ArgumentException("Use CSV or XLSX files.");
        if (headers.Length == 0 || headers.Length > 100) throw new ArgumentException("Invalid number of columns.");
        if (headers.Any(IsFormula)) throw new ArgumentException("Formula-like headers are not allowed.");
        cancellation.ThrowIfCancellationRequested();
        return new(headers, rows);
    }

    private static string Value(IXLCell cell) => cell.DataType switch
    {
        XLDataType.DateTime => cell.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        XLDataType.Number => cell.GetDouble().ToString("G", CultureInfo.InvariantCulture),
        _ => cell.GetString()
    };
    public static bool IsFormula(string value)
    {
        var trimmed = value.TrimStart();
        if (trimmed.Length == 0) return false;
        if (trimmed[0] == '+' && trimmed.Skip(1).All(char.IsAsciiDigit)) return false;
        return trimmed[0] is '=' or '+' or '-' or '@' || value.StartsWith('\t') || value.StartsWith('\r');
    }
    public static string SafeText(string value)
    {
        var trimmed = value.TrimStart();
        return trimmed.Length > 0 && (trimmed[0] is '=' or '+' or '-' or '@' || value.StartsWith('\t') || value.StartsWith('\r'))
            ? "'" + value : value;
    }
    public static void Export(string path, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        if (Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.AddWorksheet("CODGuard");
            var row = 1;
            foreach (var values in new[] { headers }.Concat(rows))
            {
                for (var i = 0; i < values.Count; i++) sheet.Cell(row, i + 1).Value = SafeText(values[i]);
                row++;
            }
            sheet.Row(1).Style.Font.Bold = true;
            workbook.SaveAs(path);
        }
        else if (Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            using var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(true));
            foreach (var values in new[] { headers }.Concat(rows))
                writer.WriteLine(string.Join(",", values.Select(v => "\"" + SafeText(v).Replace("\"", "\"\"") + "\"")));
        }
        else throw new ArgumentException("Use CSV or XLSX files.");
    }
}

public sealed partial class BusinessOperations
{
    public ImportSummary Import(string kind, ImportTable table, IReadOnlyDictionary<string, int> mapping, bool preview, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!preview) access?.RequireWrite();
        Require(mapping.Values.All(i => i >= -1 && i < table.Headers.Count), "Invalid column mapping.");
        using var db = Open();
        using var transaction = db.Database.BeginTransaction();
        string Read(ImportRow row, string field) => mapping.TryGetValue(field, out var i) && i >= 0 && i < row.Values.Count ? row.Values[i].Trim() : "";
        var groups = kind == "Orders"
            ? table.Rows.GroupBy(r => string.IsNullOrWhiteSpace(Read(r, "Reference")) ? $"#row-{r.Number}" : Read(r, "Reference")).Select(g => g.ToArray()).ToList()
            : table.Rows.Select(r => new[] { r }).ToList();
        var results = new List<ImportResult>();
        foreach (var group in groups)
        {
            cancellation.ThrowIfCancellationRequested();
            var row = group[0]; string reference = kind switch { "Orders" => Read(row, "Reference"), "Products" => Read(row, "SKU"), _ => Read(row, "Phone") };
            transaction.CreateSavepoint("import_record");
            try
            {
                foreach (var source in group)
                {
                    Require(source.Error.Length == 0, source.Error);
                    Require(!source.Values.Any(Spreadsheets.IsFormula), "Formula-like text rejected.");
                }
                string Get(string field) => Read(row, field);
                decimal Amount(string field) => ParseMoney(Get(field), field, field is not ("Cost" or "Price"));
                int Integer(string field, int fallback = 0) => string.IsNullOrEmpty(Get(field)) ? fallback : ParseInteger(Get(field), field);
                switch (kind)
                {
                    case "Customers":
                        SaveCustomer(db, new(0, Get("Name"), Get("Phone"), Get("AlternatePhone"), Get("Address"), Get("District"), Get("City"), Get("Notes")));
                        break;
                    case "Products":
                        var id = SaveProduct(db, new(0, Get("SKU"), Get("Name"), Get("Category"), Get("Variant"), Get("Supplier"),
                            Amount("Cost"), Amount("Price"), Integer("ReorderLevel"), true, null));
                        var stock = Integer("OpeningStock");
                        Require(stock >= 0, "Opening stock cannot be negative.");
                        if (stock > 0) Move(db, id, stock, stock, 0, "Opening Stock");
                        break;
                    case "Orders":
                        Required(reference, "Import reference");
                        Require(DateTime.TryParseExact(Get("Date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date), "Use order date yyyy-MM-dd.");
                        var customerPhone = BusinessRules.NormalizePhone(Get("Phone"));
                        var customer = FindCustomer(db, customerPhone);
                        var customerId = customer?.Id ?? SaveCustomer(db, new(0, Get("Name"), Get("Phone"), "", Get("Address"), Get("District"), Get("City"), ""));
                        var headerFields = Spreadsheets.Fields(kind).Where(f => f is not ("SKU" or "Quantity" or "Price")).ToArray();
                        var lines = group.Select(source =>
                        {
                            Require(headerFields.All(f => Read(source, f) == Get(f)), "Rows for the same order reference must have identical order details.");
                            var sku = Read(source, "SKU");
                            var product = db.Products.SingleOrDefault(x => x.Sku.ToUpper() == sku.ToUpperInvariant()) ?? throw new ArgumentException("Unknown SKU: " + sku);
                            return new DraftLine(product.Id, ParseInteger(Read(source, "Quantity"), "Quantity"), ParseMoney(Read(source, "Price"), "Price"));
                        }).ToList();
                        SaveDraft(db, new(0, date, customerId, Get("Name"), Get("Phone"), Get("Address"), Get("District"), Get("City"),
                            Get("Channel"), Get("PaymentMethod"), Amount("Discount"), Amount("Delivery"), Amount("CourierCharge"), Amount("Advance"), Get("Notes"), lines, reference));
                        break;
                    default: throw new ArgumentException("Unknown import type.");
                }
                db.SaveChanges();
                transaction.ReleaseSavepoint("import_record");
                results.AddRange(group.Select(r => new ImportResult(r.Number, reference, true, preview ? "Ready to import" : "Imported")));
            }
            catch (Exception ex) when (ex is ArgumentException or OverflowException or InvalidOperationException or DbUpdateException)
            {
                transaction.RollbackToSavepoint("import_record");
                transaction.ReleaseSavepoint("import_record");
                results.AddRange(group.Select(r => new ImportResult(r.Number, reference, false,
                    ex is DbUpdateException ? "Database constraint rejected this record." : ex.Message)));
            }
            finally { db.ChangeTracker.Clear(); }
        }
        cancellation.ThrowIfCancellationRequested();
        if (preview) transaction.Rollback(); else transaction.Commit();
        return new(results.OrderBy(x => x.Row).ToList());
    }
    private static decimal ParseMoney(string text, string field, bool optional = false)
    {
        if (text.Length == 0 && optional) return 0;
        Require(decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value), $"Invalid {field} amount.");
        return value;
    }
    private static int ParseInteger(string text, string field)
    {
        Require(int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value), $"Invalid {field} quantity.");
        return value;
    }
}

