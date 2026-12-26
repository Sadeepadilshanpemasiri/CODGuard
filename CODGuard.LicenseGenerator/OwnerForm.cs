using CODGuard.Core;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal sealed class OwnerForm : Form
{
    private readonly TextBox business=new(){Width=440};
    private readonly TextBox device=new(){Width=440};
    private readonly CheckBox trial=new(){Text="Free 14-day trial (on request)",AutoSize=true};
    private readonly Label status=new(){AutoSize=true,MaximumSize=new Size(440,0)};
    private readonly ListBox history=new(){Width=440,Height=160,HorizontalScrollbar=true};
    public OwnerForm()
    {
        Text="CODGuard LK · Owner activation";Width=540;Height=540;StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",11);BackColor=Color.White;
        var content=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20),AutoScroll=true};
        content.Controls.Add(new Label{Text="Approve a customer device",AutoSize=true,Font=new Font("Segoe UI",19,FontStyle.Bold),ForeColor=Color.FromArgb(20,36,56)});
        content.Controls.Add(new Label{Text="Business / customer name",AutoSize=true,Margin=new Padding(3,15,3,3)});content.Controls.Add(business);
        content.Controls.Add(new Label{Text="Device ID sent by customer",AutoSize=true,Margin=new Padding(3,10,3,3)});content.Controls.Add(device);
        content.Controls.Add(trial);
        var approve=new Button{Text="Generate signed license",AutoSize=true,BackColor=Color.FromArgb(8,127,116),ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Padding=new Padding(8),Margin=new Padding(3,14,3,10)};
        approve.Click+=(_,_)=>Approve();content.Controls.Add(approve);content.Controls.Add(status);
        content.Controls.Add(new Label{Text="Approved devices",AutoSize=true,Margin=new Padding(3,14,3,4)});content.Controls.Add(history);Controls.Add(content);
        try{OwnerKeys.Initialize();RefreshHistory();status.Text="Owner key ready. Send only the generated license file.";}
        catch(Exception ex){status.Text=ex.Message;approve.Enabled=false;}
    }
    private void Approve()
    {
        try
        {
            if(string.IsNullOrWhiteSpace(business.Text)||business.Text.Length>200||!Guid.TryParse(device.Text.Trim(),out var id)||id==Guid.Empty)
                throw new ArgumentException("Enter a business name and valid Device ID.");
            var edition=trial.Checked?"Trial":"Paid";
            using var picker=new SaveFileDialog{Filter="CODGuard license (*.codguard)|*.codguard",FileName=$"CODGuard-{edition}-{DateTime.Now:yyyyMMdd-HHmmss}.codguard"};
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            OwnerKeys.IssueToFile(business.Text,id,trial.Checked,picker.FileName);RefreshHistory();
            status.Text=$"Approved {id:D}. Send the .codguard file to this customer.";
        }
        catch(Exception ex){status.Text=ex.Message;}
    }
    private void RefreshHistory()
    {
        history.Items.Clear();
        foreach(var approval in OwnerKeys.Approvals())history.Items.Add($"{approval.Issued:yyyy-MM-dd}  {approval.Edition}  {approval.Customer}  {approval.Installation:D}");
    }
    public static void Open()
    {
        var thread=new Thread(()=>{System.Windows.Forms.Application.EnableVisualStyles();System.Windows.Forms.Application.Run(new OwnerForm());});
        thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
    }
}
