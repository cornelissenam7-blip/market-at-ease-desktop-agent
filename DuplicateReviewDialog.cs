using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MarketAtEase.Desktop
{
    internal sealed class DuplicateReviewDialog : Form
    {
        private readonly ListView list = new ListView();
        private readonly Label summary = new Label();
        public List<DuplicateFile> SelectedFiles { get; private set; }

        public DuplicateReviewDialog(DuplicateScan scan)
        {
            Text = "Dubbele bestanden controleren"; Width = 1000; Height = 620; MinimumSize = new Size(680, 400);
            StartPosition = FormStartPosition.CenterParent; Font = new Font("Segoe UI", 10);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48)); Controls.Add(layout);
            layout.Controls.Add(new Label { Text = scan.Root + Environment.NewLine + scan.Scanned + " bestanden bekeken | " + scan.Matches.Count + " identieke kopieën | " + scan.Skipped + " overgeslagen", Dock = DockStyle.Fill });
            list.Dock = DockStyle.Fill; list.View = View.Details; list.CheckBoxes = true; list.FullRowSelect = true; list.ShowItemToolTips = true;
            list.Columns.Add("Te verplaatsen kopie", 405); list.Columns.Add("Te behouden origineel", 405); list.Columns.Add("Bytes", 110);
            foreach (var match in scan.Matches)
            {
                var item = new ListViewItem(match.DuplicatePath) { Tag = match, ToolTipText = "Kopie: " + match.DuplicatePath + Environment.NewLine + "Behouden: " + match.KeepPath };
                item.SubItems.Add(match.KeepPath); item.SubItems.Add(match.Bytes.ToString("N0")); list.Items.Add(item);
            }
            layout.Controls.Add(list); summary.Dock = DockStyle.Fill; layout.Controls.Add(summary);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            var move = new Button { Text = "Verplaats geselecteerde", AutoSize = true, Enabled = false };
            var cancel = new Button { Text = "Annuleren", AutoSize = true, DialogResult = DialogResult.Cancel };
            var all = new Button { Text = "Alles selecteren", AutoSize = true };
            var none = new Button { Text = "Selectie wissen", AutoSize = true };
            actions.Controls.Add(move); actions.Controls.Add(cancel); actions.Controls.Add(all); actions.Controls.Add(none); layout.Controls.Add(actions);
            Action refresh = delegate { int count = list.CheckedItems.Count; summary.Text = count + " geselecteerd | Verplaats naar quarantaine met behoud van de oorspronkelijke mapstructuur."; move.Enabled = count > 0; };
            list.ItemChecked += delegate { refresh(); };
            all.Click += delegate { foreach (ListViewItem item in list.Items) item.Checked = true; refresh(); };
            none.Click += delegate { foreach (ListViewItem item in list.Items) item.Checked = false; refresh(); };
            move.Click += delegate {
                var selected = list.CheckedItems.Cast<ListViewItem>().Select(item => (DuplicateFile)item.Tag).ToList();
                if (selected.Count == 0) return;
                if (MessageBox.Show(this, selected.Count + " kopieën verplaatsen naar MarketAtEase-Quarantaine? De behouden bestanden blijven op hun plek. Je kunt de kopieën terugzetten vanuit de quarantaine.", "Verplaatsen bevestigen", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                SelectedFiles = selected; DialogResult = DialogResult.OK; Close();
            };
            CancelButton = cancel; refresh();
        }
    }
}
