using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace MarketAtEase.Desktop
{
    internal static class FolderIndexSettings
    {
        private static string DataDirectory { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MarketAtEase","DesktopAgent"); } }
        private static string RootsFile { get { return Path.Combine(DataDirectory,"folder-roots.txt"); } }

        public static string[] Load()
        {
            if(!File.Exists(RootsFile))return new string[0];
            return File.ReadAllLines(RootsFile).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static string CachePath(string[] roots)
        {
            Directory.CreateDirectory(DataDirectory);
            using(var hash=SHA256.Create())
            {
                string id=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(String.Join("\n",roots.OrderBy(p=>p,StringComparer.OrdinalIgnoreCase))))).Replace("-","").Substring(0,16);
                return Path.Combine(DataDirectory,"folder-index-"+id+".txt");
            }
        }

        public static string[] Choose(IWin32Window owner,string[] existing)
        {
            using(var form=new Form { Text="Mappen voor jouw index",Width=800,Height=430,StartPosition=FormStartPosition.CenterParent })
            {
                var explanation=new Label {Text="Voeg de mappen toe die je met je stem wilt openen. De index blijft lokaal op deze Windows-account.",Dock=DockStyle.Top,Height=50};
                var list=new ListBox {Dock=DockStyle.Fill,HorizontalScrollbar=true};
                var pathRow=new TableLayoutPanel {Dock=DockStyle.Top,Height=38,ColumnCount=2};
                pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,140));
                var pathInput=new TextBox {Dock=DockStyle.Fill,AccessibleName="Volledig mappad"};
                var addPath=new Button {Text="Pad toevoegen",Dock=DockStyle.Fill};
                pathRow.Controls.Add(pathInput);pathRow.Controls.Add(addPath);
                addPath.Click+=delegate{string candidate=pathInput.Text.Trim().Trim('"');if(Directory.Exists(candidate)){if(!list.Items.Contains(candidate))list.Items.Add(candidate);pathInput.Clear();}else MessageBox.Show(form,"Map niet gevonden.");};
                foreach(string path in existing)list.Items.Add(path);
                var buttons=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=45};
                var add=new Button {Text="Map toevoegen",AutoSize=true};
                var remove=new Button {Text="Verwijderen uit index",AutoSize=true};
                var all=new Button {Text="Alle lokale mappen",AutoSize=true};
                var save=new Button {Text="Opslaan",AutoSize=true,DialogResult=DialogResult.OK};
                var cancel=new Button {Text="Annuleren",AutoSize=true,DialogResult=DialogResult.Cancel};
                add.Click+=delegate{using(var picker=new FolderBrowserDialog{Description="Kies een map voor de lokale index",ShowNewFolderButton=false})if(picker.ShowDialog(form)==DialogResult.OK&&!list.Items.Contains(picker.SelectedPath))list.Items.Add(picker.SelectedPath);};
                remove.Click+=delegate{if(list.SelectedItem!=null)list.Items.Remove(list.SelectedItem);};
                all.Click+=delegate{list.Items.Clear();foreach(string path in FolderCommands.IndexRoots())list.Items.Add(path);};
                buttons.Controls.AddRange(new Control[]{add,remove,all,save,cancel});
                form.Controls.Add(list);form.Controls.Add(pathRow);form.Controls.Add(explanation);form.Controls.Add(buttons);form.AcceptButton=save;form.CancelButton=cancel;
                if(form.ShowDialog(owner)!=DialogResult.OK)return null;
                string[] chosen=list.Items.Cast<string>().Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                Directory.CreateDirectory(DataDirectory);
                File.WriteAllLines(RootsFile,chosen);
                return chosen;
            }
        }
    }
}
