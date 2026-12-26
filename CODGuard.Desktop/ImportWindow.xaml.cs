using CODGuard.Application;
using CODGuard.Infrastructure;
using Microsoft.Win32;
using System.Data;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace CODGuard.Desktop;

public sealed class ColumnMapping(string field, string[] choices, int index)
{
    public string Field { get; } = field;
    public string[] Choices { get; } = choices;
    public int Index { get; set; } = index;
}
public partial class ImportWindow : Window
{
    private readonly BusinessOperations service;
    private readonly string kind;
    private readonly ILocalLog log;
    private ImportTable? table;
    private ColumnMapping[] mappings = [];
    private bool validated;
    private CancellationTokenSource? pending;
    public ImportWindow(BusinessOperations service,string kind,ILocalLog log)
    {
        this.service=service;this.kind=kind;this.log=log;InitializeComponent();TitleText.Text="Import "+kind.ToLowerInvariant();
        Closing+=(_,e)=>{if(pending is not null){Cancel();e.Cancel=true;}};
    }
    private async void Choose(object sender,RoutedEventArgs e) => await RunAsync("Reading spreadsheet…",async token =>
    {
        var dialog=new OpenFileDialog{Filter="Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv"};
        if(dialog.ShowDialog()!=true)return;
        Invalidate();table=null;Mappings.ItemsSource=null;SourceGrid.ItemsSource=null;ResultGrid.ItemsSource=null;
        table=await Task.Run(()=>Spreadsheets.Read(dialog.FileName,token),token);FileText.Text=dialog.FileName;
        string[] choices=["Ignore",..table.Headers.Select((h,i)=>$"{i+1}. {h}")];
        mappings=Spreadsheets.Fields(kind).Select(f=>new ColumnMapping(f,choices,
            Array.FindIndex(table.Headers.ToArray(),h=>string.Equals(h.Trim(),f,StringComparison.OrdinalIgnoreCase))+1)).ToArray();
        Mappings.ItemsSource=mappings;
        var preview=new DataTable();
        for(var i=0;i<table.Headers.Count;i++)preview.Columns.Add($"{i+1}. {table.Headers[i]}");
        foreach(var row in table.Rows.Take(100))
        {
            var data=preview.NewRow();for(var i=0;i<Math.Min(preview.Columns.Count,row.Values.Count);i++)data[i]=row.Values[i];preview.Rows.Add(data);
        }
        SourceGrid.ItemsSource=preview.DefaultView;ResultGrid.ItemsSource=null;StatusText.Text=$"{table.Rows.Count} source rows. Map columns and validate.";
    });
    private void DownloadTemplate(object sender,RoutedEventArgs e)=>Run(()=>
    {
        var dialog=new SaveFileDialog{Filter="Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv",FileName=kind+"-template.xlsx"};
        if(dialog.ShowDialog()==true)Spreadsheets.Export(dialog.FileName,Spreadsheets.Fields(kind),[]);
    });
    private async void Preview(object sender,RoutedEventArgs e)=>await RunAsync("Validating spreadsheet…",async token =>
    {
        var result=await Execute(true,token);validated=result.Accepted>0;CommitButton.IsEnabled=validated;
    });
    private async void Commit(object sender,RoutedEventArgs e)
    {
        if(!validated)return;
        if(MessageBox.Show("Import the valid records? Validation will run again against current data.","CODGuard LK",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        await RunAsync("Importing records in one transaction…",async token=>{await Execute(false,token);Invalidate();});
    }
    private async Task<ImportSummary> Execute(bool preview,CancellationToken token)
    {
        var source=table??throw new ArgumentException("Choose a file first.");
        var mapping=mappings.ToDictionary(m=>m.Field,m=>m.Index-1);
        var result=await Task.Run(()=>service.Import(kind,source,mapping,preview,token),token);
        ResultGrid.ItemsSource=result.Results;StatusText.Text=$"{(preview?"Preview":"Imported")}: {result.Accepted} accepted, {result.Rejected} rejected (source rows).";
        return result;
    }
    private void MappingChanged(object sender,SelectionChangedEventArgs e)=>Invalidate();
    private void CancelClick(object sender,RoutedEventArgs e)=>Cancel();
    private void Cancel()
    {
        pending?.Cancel();CancelButton.IsEnabled=false;StatusText.Text="Cancelling…";
    }
    private Task RunAsync(string progress,Func<CancellationToken,Task> action)
    {
        if(pending is not null)return Task.CompletedTask;
        var source=new CancellationTokenSource();pending=source;
        ImportContent.IsEnabled=false;CancelButton.IsEnabled=true;StatusText.Text=progress;
        return Dispatcher.InvokeAsync(async ()=>
        {
            try{await action(source.Token);}
            catch(OperationCanceledException){StatusText.Text="Cancelled. No incomplete import was saved.";Invalidate();}
            catch(Exception ex) when(ex is ArgumentException or FormatException or IOException or InvalidOperationException or InvalidDataException or OverflowException)
            {StatusText.Text=UiText.Get(ex.Message);Invalidate();}
            catch(Exception ex){log.Error("SpreadsheetOperationFailed",ex);StatusText.Text="Spreadsheet operation failed. See local logs.";Invalidate();}
            finally{pending=null;source.Dispose();ImportContent.IsEnabled=true;CancelButton.IsEnabled=false;}
        }).Task.Unwrap();
    }
    private void Invalidate(){validated=false;if(CommitButton is not null)CommitButton.IsEnabled=false;}
    private void Run(Action operation)
    {
        try{operation();}
        catch(Exception ex) when(ex is ArgumentException or FormatException or IOException or InvalidOperationException){StatusText.Text=ex.Message;Invalidate();}
        catch(Exception ex){log.Error("SpreadsheetOperationFailed",ex);StatusText.Text="Spreadsheet operation failed. See local logs.";Invalidate();}
    }
}

