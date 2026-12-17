using System;
using System.Drawing;
using System.Windows.Forms;
internal static class TestWindow
{
    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        var form=new Form{Text="MAE Testvenster", Size=new Size(690,520),StartPosition=FormStartPosition.CenterScreen};
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
        var input=new TextBox{Width=600,AccessibleName="Testtekst"};var status=new Label{Text="Nog niet geklikt",Width=600,Height=40,AccessibleName="Teststatus"};
        var button=new Button{Text="Testknop",Width=150};button.Click+=delegate{status.Text="KLIK GELUKT";input.Focus();};
        panel.Controls.Add(button);panel.Controls.Add(input);panel.Controls.Add(status);
        for(int i=0;i<35;i++)panel.Controls.Add(new Label{Text="Testregel "+(i+1),Width=600,Height=35});
        form.Controls.Add(panel);Application.Run(form);
    }
}
