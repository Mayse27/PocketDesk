// PocketDesk · 重命名与添加桌面图标对话框
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace PocketDesk
{
    public class RenameDialog : Form
    {
        private TextBox txt;
        public string Result = "";

        public RenameDialog(string initial)
        {
            Text = "重命名分区";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ClientSize = new Size(420, 150);
            BackColor = Color.White;
            Font = Ui.Font(15f);

            Label lbl = new Label();
            lbl.Text = "给这个分区起个名字（留空或只打空格 = 不要标题）：";
            lbl.AutoSize = true;
            lbl.Location = new Point(18, 16);
            lbl.ForeColor = Ui.Ink;

            txt = new TextBox();
            txt.Text = initial ?? "";
            txt.Location = new Point(18, 46);
            txt.Size = new Size(384, 34);
            txt.Font = Ui.Font(16f);
            txt.BorderStyle = BorderStyle.FixedSingle;

            Button ok = new Button();
            ok.Text = "确定";
            ok.DialogResult = DialogResult.OK;
            ok.Location = new Point(222, 98);
            ok.Size = new Size(84, 36);
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderSize = 0;
            ok.BackColor = Ui.Accent;
            ok.ForeColor = Color.White;
            ok.Font = Ui.Font(15f, FontStyle.Bold);
            ok.Cursor = Cursors.Hand;

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Location = new Point(318, 98);
            cancel.Size = new Size(84, 36);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(196, 206, 216);
            cancel.BackColor = Color.White;
            cancel.ForeColor = Ui.Ink;
            cancel.Font = Ui.Font(15f);
            cancel.Cursor = Cursors.Hand;

            Controls.Add(lbl);
            Controls.Add(txt);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            ok.Click += delegate { Result = txt.Text; };
            Shown += delegate { txt.SelectAll(); txt.Focus(); };
        }
    }

    public class AddDesktopDialog : Form
    {
        private CheckedListBox list;
        private readonly List<string> candidates;
        public readonly List<string> SelectedPaths = new List<string>();

        public AddDesktopDialog(List<string> cands)
        {
            candidates = cands;
            Text = "添加桌面图标到分区";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ClientSize = new Size(560, 540);
            BackColor = Color.White;
            Font = Ui.Font(15f);

            Label lbl = new Label();
            lbl.AutoSize = false;
            lbl.Location = new Point(20, 16);
            lbl.Size = new Size(520, 46);
            lbl.ForeColor = Ui.SubInk;
            lbl.Font = Ui.Font(14f);
            lbl.Text = "勾选要收进这个分区的桌面图标。确定后，这些文件和快捷方式会从桌面移进分区里，随时可以右键还原到桌面。";

            list = new CheckedListBox();
            list.Location = new Point(20, 70);
            list.Size = new Size(520, 400);
            list.Font = Ui.Font(15f);
            list.CheckOnClick = true;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.IntegralHeight = false;
            foreach (string p in cands) list.Items.Add(LabelOf(p), false);

            Button all = new Button();
            all.Text = "全选 / 清空";
            all.Location = new Point(20, 486);
            all.Size = new Size(118, 38);
            all.FlatStyle = FlatStyle.Flat;
            all.FlatAppearance.BorderColor = Color.FromArgb(196, 206, 216);
            all.BackColor = Color.White;
            all.ForeColor = Ui.Ink;
            all.Cursor = Cursors.Hand;
            all.Click += delegate
            {
                bool anyUnchecked = list.CheckedIndices.Count < list.Items.Count;
                for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, anyUnchecked);
            };

            Button ok = new Button();
            ok.Text = "收进来";
            ok.Location = new Point(342, 486);
            ok.Size = new Size(102, 38);
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderSize = 0;
            ok.BackColor = Ui.Accent;
            ok.ForeColor = Color.White;
            ok.Font = Ui.Font(15f, FontStyle.Bold);
            ok.Cursor = Cursors.Hand;
            ok.Click += delegate
            {
                SelectedPaths.Clear();
                for (int i = 0; i < list.Items.Count; i++)
                    if (list.GetItemChecked(i)) SelectedPaths.Add(candidates[i]);
                if (SelectedPaths.Count == 0)
                {
                    MessageBox.Show(this, "还没勾选任何图标。", "PocketDesk", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    DialogResult = DialogResult.None;
                }
                else
                {
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Location = new Point(452, 486);
            cancel.Size = new Size(88, 38);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(196, 206, 216);
            cancel.BackColor = Color.White;
            cancel.ForeColor = Ui.Ink;
            cancel.Cursor = Cursors.Hand;
            cancel.DialogResult = DialogResult.Cancel;

            Controls.Add(lbl);
            Controls.Add(list);
            Controls.Add(all);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static string LabelOf(string p)
        {
            bool isDir = Directory.Exists(p);
            return (isDir ? "[文件夹] " : "") + Path.GetFileName(p);
        }
    }
}
