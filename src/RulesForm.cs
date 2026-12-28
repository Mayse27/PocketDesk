// PocketDesk · 规则分类编辑窗：默认空规则表，全部由主人自己配置
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace PocketDesk
{
    public class RulesForm : Form
    {
        private class FenceOption
        {
            public string Id;
            public string Title;
            public override string ToString() { return string.IsNullOrEmpty(Title) ? "(未命名分区)" : Title; }
        }

        private readonly FenceManager manager;
        private readonly ListBox lst;
        private readonly CheckBox chkEnabled, chkFolders;
        private readonly TextBox txtName, txtExt, txtWords;
        private readonly ComboBox cmbFence;
        private readonly Button btnAdd, btnDel, btnRun, btnClose;
        private readonly Label lblTip;
        private int editingIndex = -1;
        private bool loading = false;

        public RulesForm(FenceManager mgr)
        {
            manager = mgr;
            Text = "自动分类规则 · 自定义桌面归类";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(720, 560);
            BackColor = Color.FromArgb(246, 249, 252);
            Font = Ui.Font(14f);

            lblTip = new Label();
            lblTip.Text = "「自动分类」规则表默认是空的，也不会在后台定时扫描；配好规则后，点下面的「开始自动分类」才会按规则跑一轮。";
            lblTip.Location = new Point(24, 18);
            lblTip.Size = new Size(672, 34);
            lblTip.ForeColor = Ui.SubInk;
            lblTip.Font = Ui.Font(12.5f);
            Controls.Add(lblTip);

            lst = new ListBox();
            lst.Location = new Point(24, 94);
            lst.Size = new Size(330, 280);
            lst.Font = Ui.Font(13.5f);
            lst.BorderStyle = BorderStyle.FixedSingle;
            lst.SelectedIndexChanged += delegate
            {
                if (loading) return;
                CommitEdit();
                LoadSelected();
            };
            Controls.Add(lst);

            Label lName = Make("规则名称", 376, 98);
            txtName = new TextBox();
            txtName.Location = new Point(376, 122);
            txtName.Size = new Size(320, 30);
            txtName.Font = Ui.Font(13.5f);
            Controls.Add(lName); Controls.Add(txtName);

            Label lFence = Make("搬进哪个分区", 376, 164);
            cmbFence = new ComboBox();
            cmbFence.Location = new Point(376, 188);
            cmbFence.Size = new Size(320, 30);
            cmbFence.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFence.Font = Ui.Font(13.5f);
            Controls.Add(lFence); Controls.Add(cmbFence);

            Label lExt = Make("扩展名（逗号分隔，如 .docx,.pdf；留空不限）", 376, 230);
            txtExt = new TextBox();
            txtExt.Location = new Point(376, 254);
            txtExt.Size = new Size(320, 30);
            txtExt.Font = Ui.Font(13.5f);
            Controls.Add(lExt); Controls.Add(txtExt);

            Label lWords = Make("名字包含（逗号分隔，任一命中；留空不限）", 376, 296);
            txtWords = new TextBox();
            txtWords.Location = new Point(376, 320);
            txtWords.Size = new Size(320, 30);
            txtWords.Font = Ui.Font(13.5f);
            Controls.Add(lWords); Controls.Add(txtWords);

            chkEnabled = new CheckBox();
            chkEnabled.Text = "启用这条规则";
            chkEnabled.Location = new Point(376, 362);
            chkEnabled.AutoSize = true;
            chkEnabled.Font = Ui.Font(13.5f);
            Controls.Add(chkEnabled);

            chkFolders = new CheckBox();
            chkFolders.Text = "也匹配文件夹（文件夹不看扩展名）";
            chkFolders.Location = new Point(376, 392);
            chkFolders.AutoSize = true;
            chkFolders.Font = Ui.Font(13.5f);
            Controls.Add(chkFolders);

            btnAdd = MakeBtn("＋ 新增规则", 24, 390, 148, 36, false);
            btnAdd.Click += delegate { AddRule(); };
            btnDel = MakeBtn("删除选中", 184, 390, 148, 36, false);
            btnDel.Click += delegate { DeleteRule(); };
            Controls.Add(btnAdd); Controls.Add(btnDel);

            btnRun = MakeBtn("开始自动分类（跑一轮）", 24, 464, 240, 42, true);
            btnRun.Click += delegate
            {
                CommitEdit();
                manager.SaveWithNotice("保存自动分类规则");
                List<string> log = new List<string>();
                int n = Classifier.RunOnce(manager, log);
                MessageBox.Show(n == 0
                    ? "这一轮没有文件被搬动。"
                    : "搬进了 " + n + " 项：\n" + string.Join("\n", log.ToArray()),
                    "分类结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            btnClose = MakeBtn("保存并关闭", 558, 464, 138, 42, false);
            btnClose.Click += delegate { CommitEdit(); manager.SaveWithNotice("保存自动分类规则"); Close(); };
            Controls.Add(btnRun); Controls.Add(btnClose);

            LoadFenceOptions();
            RefreshList();
        }

        private static Label Make(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Location = new Point(x, y);
            l.AutoSize = true;
            l.Font = Ui.Font(12.5f);
            l.ForeColor = Ui.Ink;
            return l;
        }

        private Button MakeBtn(string text, int x, int y, int w, int h, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.Cursor = Cursors.Hand;
            b.Font = primary ? Ui.Font(14.5f, FontStyle.Bold) : Ui.Font(13.5f);
            b.UseVisualStyleBackColor = false;
            if (primary)
            {
                b.BackColor = Ui.Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderSize = 0;
            }
            else
            {
                b.BackColor = Color.White;
                b.ForeColor = Ui.Ink;
                b.FlatAppearance.BorderColor = Color.FromArgb(196, 206, 216);
            }
            return b;
        }

        private void LoadFenceOptions()
        {
            cmbFence.Items.Clear();
            foreach (FenceData d in manager.State.Fences)
                cmbFence.Items.Add(new FenceOption { Id = d.Id, Title = d.Title });
        }

        private string FenceTitle(string id)
        {
            foreach (FenceData d in manager.State.Fences)
                if (d.Id == id) return string.IsNullOrEmpty(d.Title) ? "(未命名分区)" : d.Title;
            return "(分区已删除)";
        }

        private void RefreshList()
        {
            loading = true;
            lst.Items.Clear();
            foreach (ClassifyRule r in manager.State.Rules)
                lst.Items.Add((r.Enabled ? "✓ " : "○ ") + (string.IsNullOrEmpty(r.Name) ? "未命名规则" : r.Name)
                    + " → " + FenceTitle(r.FenceId));
            editingIndex = -1;
            txtName.Text = ""; txtExt.Text = ""; txtWords.Text = "";
            chkEnabled.Checked = true; chkFolders.Checked = false;
            if (cmbFence.Items.Count > 0) cmbFence.SelectedIndex = 0;
            loading = false;
            if (lst.Items.Count > 0) lst.SelectedIndex = 0;
        }

        private void LoadSelected()
        {
            int i = lst.SelectedIndex;
            if (i < 0 || i >= manager.State.Rules.Count) { editingIndex = -1; return; }
            ClassifyRule r = manager.State.Rules[i];
            editingIndex = i;
            loading = true;
            txtName.Text = r.Name ?? "";
            txtExt.Text = r.Extensions ?? "";
            txtWords.Text = r.NameContains ?? "";
            chkEnabled.Checked = r.Enabled;
            chkFolders.Checked = r.IncludeFolders;
            bool found = false;
            for (int k = 0; k < cmbFence.Items.Count; k++)
            {
                if (((FenceOption)cmbFence.Items[k]).Id == r.FenceId)
                {
                    cmbFence.SelectedIndex = k;
                    found = true;
                    break;
                }
            }
            if (!found && cmbFence.Items.Count > 0) cmbFence.SelectedIndex = 0;
            loading = false;
        }

        private void CommitEdit()
        {
            if (loading || editingIndex < 0 || editingIndex >= manager.State.Rules.Count) return;
            ClassifyRule r = manager.State.Rules[editingIndex];
            r.Name = txtName.Text.Trim();
            r.Extensions = txtExt.Text.Trim();
            r.NameContains = txtWords.Text.Trim();
            r.Enabled = chkEnabled.Checked;
            r.IncludeFolders = chkFolders.Checked;
            if (cmbFence.SelectedItem is FenceOption)
                r.FenceId = ((FenceOption)cmbFence.SelectedItem).Id;
            int row = editingIndex;
            RefreshList();
            if (row >= 0 && row < lst.Items.Count) lst.SelectedIndex = row;
        }

        private void AddRule()
        {
            if (manager.State.Fences.Count == 0)
            {
                MessageBox.Show("先画一个分区，规则才知道要把文件搬去哪儿。", "PocketDesk");
                return;
            }
            CommitEdit();
            ClassifyRule r = new ClassifyRule();
            r.Name = "新规则 " + (manager.State.Rules.Count + 1);
            r.FenceId = manager.State.Fences[0].Id;
            r.Enabled = false; // 新规则默认不启用，填完条件再开
            manager.State.Rules.Add(r);
            manager.SaveWithNotice("新增分类规则");
            RefreshList();
            txtExt.Focus();
        }

        private void DeleteRule()
        {
            int i = lst.SelectedIndex;
            if (i < 0 || i >= manager.State.Rules.Count) return;
            manager.State.Rules.RemoveAt(i);
            manager.SaveWithNotice("删除分类规则");
            RefreshList();
        }
    }
}
