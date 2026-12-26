using CODGuard.Application;
using CODGuard.Core;
using CODGuard.Infrastructure;
using Microsoft.Win32;
using System.Data;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

namespace CODGuard.Desktop;

public partial class StatementImportWindow : Window
{
    private readonly BusinessOperations service;
    private readonly ILocalLog log;
    private StatementSource? source;
    private StatementPreview? preview;
    private ColumnMapping[] mappings=[];
    private bool initialized,busy;
    private CancellationTokenSource? pending;
    public long? ImportedBatchId { get; private set; }

    public StatementImportWindow(BusinessOperations service,ILocalLog log,long? initialCourier)
    {
        this.service=service;this.log=log;InitializeComponent();
        var companies=service.Couriers();Couriers.ItemsSource=companies;
        Couriers.SelectedItem=companies.FirstOrDefault(x=>x.Id==initialCourier);
        if(Couriers.SelectedIndex<0)Couriers.SelectedIndex=0;
        Types.ItemsSource=ReconciliationRules.StatementTypes;Types.SelectedIndex=0;
        DateFormats.ItemsSource=StatementFiles.DateFormats;DateFormats.SelectedIndex=0;
        Closing+=(_,e)=>{if(busy){Cancel();e.Cancel=true;}};
        initialized=true;RefreshProfiles();
    }
    private long CourierId=> (Couriers.SelectedItem as CourierCompany)?.Id??throw new ArgumentException("Select a courier profile first.");
    private string Type=>Types.SelectedItem as string??ReconciliationRules.Remittance;
    private string DateFormat=>DateFormats.SelectedItem as string??"yyyy-MM-dd";
    private Dictionary<string,int> Mapping()=>mappings.ToDictionary(x=>x.Field,x=>x.Index-1);

    private async void Choose(object sender,RoutedEventArgs e)
    {
        var dialog=new OpenFileDialog{Filter="Excel statement (*.xlsx)|*.xlsx|CSV statement (*.csv)|*.csv"};
        if(dialog.ShowDialog()!=true)return;
        await RunAsync("Reading statement…",async token=>
        {
            Invalidate();source=null;SourceGrid.ItemsSource=null;PreviewGrid.ItemsSource=null;Mappings.ItemsSource=null;
            source=await Task.Run(()=>StatementFiles.Read(dialog.FileName,token),token);FileText.Text=$"{source.FileName} · SHA-256 {source.Fingerprint}";
            var choices=new[]{"Ignore"}.Concat(source.Table.Headers.Select((h,i)=>$"{i+1}. {h}")).ToArray();
            mappings=StatementFiles.Fields.Select(f=>new ColumnMapping(f,choices,AutoIndex(f)+1)).ToArray();Mappings.ItemsSource=mappings;
            var table=new DataTable();
            for(var i=0;i<source.Table.Headers.Count;i++)table.Columns.Add($"{i+1}. {source.Table.Headers[i]}");
            foreach(var row in source.Table.Rows.Take(100))
            {
                var data=table.NewRow();for(var i=0;i<Math.Min(table.Columns.Count,row.Values.Count);i++)data[i]=row.Values[i];table.Rows.Add(data);
            }
            SourceGrid.ItemsSource=table.DefaultView;StatusText.Text=$"{source.Table.Rows.Count} source rows. Map the columns, then preview.";
        });
    }
    private int AutoIndex(string field)
    {
        var matches=source!.Table.Headers.Select((h,i)=>(h,i)).Where(x=>string.Equals(x.h.Trim(),field.Trim(),StringComparison.OrdinalIgnoreCase)).Select(x=>x.i).ToArray();
        return matches.Length==1?matches[0]:-1;
    }
    private void DownloadTemplate(object sender,RoutedEventArgs e)=>Run(()=>
    {
        var dialog=new SaveFileDialog{Filter="Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv",FileName="GENERIC-statement-template.xlsx"};
        if(dialog.ShowDialog()==true)Spreadsheets.Export(dialog.FileName,StatementFiles.Fields,[]);
    });
    private void Synthetic(object sender,RoutedEventArgs e)=>Run(()=>
    {
        var dialog=new SaveFileDialog{Filter="Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv",FileName="SYNTHETIC-statement-test-only.xlsx"};
        if(dialog.ShowDialog()==true){StatementFiles.Synthetic(dialog.FileName,Type);StatusText.Text="Synthetic test-only statement saved. Use the isolated demo workspace.";}
    });
    private async void Preview(object sender,RoutedEventArgs e)=>await RunAsync("Validating and matching statement rows…",async token=>
    {
        var selected=source??throw new ArgumentException("Choose a statement file.");
        var courier=CourierId;var type=Type;var mapping=Mapping();var format=DateFormat;
        preview=await Task.Run(()=>service.Preview(selected,courier,type,mapping,format,token),token);
        PreviewGrid.ItemsSource=preview.Records;
        CommitButton.IsEnabled=!preview.DuplicateFile&&preview.Records.Count>0;
        StatusText.Text=preview.DuplicateFile?"This exact file has already been imported. Open the original batch.":
            $"{preview.AutoMatched} review-free proposed matches · {preview.Exceptions} exceptions · {preview.UnmatchedDelivered} delivered shipments without a proposed match in this file (not proof of missing payment).";
    });
    private async void Commit(object sender,RoutedEventArgs e)
    {
        var selected=preview;
        if(selected is null||selected.DuplicateFile){StatusText.Text="Preview a new file before importing.";return;}
        if(MessageBox.Show("Store this statement and its proposed matches for review? No bank receipt will be confirmed.","CODGuard LK",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        await RunAsync("Importing statement in one transaction…",async token=>ImportedBatchId=await Task.Run(()=>service.ImportStatement(selected,token),token));
        await Dispatcher.InvokeAsync(()=>{if(ImportedBatchId.HasValue)DialogResult=true;});
    }
    private void SaveProfile(object sender,RoutedEventArgs e)=>Run(()=>
    {
        service.SaveMapping(CourierId,Type,ProfileName.Text,source??throw new ArgumentException("Choose a file first."),Mapping(),DateFormat);
        RefreshProfiles();StatusText.Text="Mapping profile saved.";
    });
    private void ApplyProfile(object sender,RoutedEventArgs e)=>Run(()=>
    {
        if(source is null)throw new ArgumentException("Choose a statement before applying its mapping.");
        var profile=Profiles.SelectedItem as StatementMapping??throw new ArgumentException("Select a saved mapping profile.");
        var data=BusinessOperations.ReadMapping(profile);
        foreach(var map in mappings)map.Index=data.Headers.TryGetValue(map.Field,out var header)?AutoIndex(header)+1:0;
        Mappings.ItemsSource=null;Mappings.ItemsSource=mappings;DateFormats.SelectedItem=data.DateFormat;ProfileName.Text=profile.Name;
        Invalidate();StatusText.Text="Profile applied. Review mapped headers before previewing.";
    });
    private void ProfileContextChanged(object sender,SelectionChangedEventArgs e){if(initialized){Invalidate();RefreshProfiles();}}
    private void RefreshProfiles(){Profiles.ItemsSource=Couriers.SelectedItem is CourierCompany c?service.Mappings(c.Id,Type):[];}
    private void MappingChanged(object sender,SelectionChangedEventArgs e){Invalidate();}
    private void Invalidate(){preview=null;if(CommitButton is not null)CommitButton.IsEnabled=false;}
    private void Run(Action action)
    {
        try{action();}
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or IOException or OverflowException or FormatException)
        {Invalidate();StatusText.Text=ex.Message;}
        catch(Exception ex){Invalidate();log.Error("StatementImportFailed",ex);StatusText.Text="Statement operation failed. No incomplete import was committed.";}
    }
    private void CancelClick(object sender,RoutedEventArgs e)=>Cancel();
    private void Cancel()
    {
        pending?.Cancel();CancelButton.IsEnabled=false;StatusText.Text="Cancelling…";
    }
    private Task RunAsync(string progress,Func<CancellationToken,Task> action)
    {
        if(busy)return Task.CompletedTask;
        var source=new CancellationTokenSource();pending=source;
        busy=true;ImportContent.IsEnabled=false;CancelButton.IsEnabled=true;StatusText.Text=progress;
        // Run the UI continuation on the owning dispatcher even when invoked by an automation host.
        return Dispatcher.InvokeAsync(async () =>
        {
            try{await action(source.Token);}
            catch(OperationCanceledException){Invalidate();StatusText.Text="Cancelled. No incomplete import was saved.";}
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or IOException or OverflowException or FormatException)
            {Invalidate();StatusText.Text=ex.Message;}
            catch(Exception ex){Invalidate();log.Error("StatementImportFailed",ex);StatusText.Text="Statement operation failed. No incomplete import was committed.";}
            finally{busy=false;pending=null;source.Dispose();ImportContent.IsEnabled=true;CancelButton.IsEnabled=false;}
        }).Task.Unwrap();
    }
}

