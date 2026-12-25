using System;
using System.Drawing;
using System.Windows.Forms;

namespace PocketDesk
{
    /// <summary>跨卷搬移大文件夹时的进度窗：逐文件回报字节，可取消（已复制的部分会清掉，原件保住）。</summary>
    public sealed class MoveProgressForm : Form
    {
        private readonly string _name;
        private readonly Label _lblName;
        private readonly Label _lblDetail;
        private readonly ProgressBar _bar;
        private readonly Button _btnCancel;
        private volatile bool _cancelled;
        private int _lastPct = -1;

        public bool Cancelled { get { return _cancelled; } }

        public MoveProgressForm(string name)
        {
            _name = name;
            Text = "正在搬移…";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            ClientSize = new Size(430, 158);
            BackColor = Color.FromArgb(24, 32, 50);
            Font = Ui.Font(13);

            _lblName = new Label();
            _lblName.Text = "正在把「" + name + "」搬进分区";
            _lblName.ForeColor = Color.White;
            _lblName.AutoSize = false;
            _lblName.Bounds = new Rectangle(20, 18, 390, 28);
            _lblName.Font = Ui.Font(14, FontStyle.Bold);

            _bar = new ProgressBar();
            _bar.Bounds = new Rectangle(20, 58, 390, 16);
            _bar.Minimum = 0;
            _bar.Maximum = 100;
            _bar.Value = 0;

            _lblDetail = new Label();
            _lblDetail.Text = "准备中…";
            _lblDetail.ForeColor = Ui.SubInk;
            _lblDetail.AutoSize = false;
            _lblDetail.Bounds = new Rectangle(20, 84, 390, 24);

            _btnCancel = new Button();
            _btnCancel.Text = "取消搬移";
            _btnCancel.Bounds = new Rectangle(290, 116, 120, 30);
            _btnCancel.FlatStyle = FlatStyle.Flat;
            _btnCancel.FlatAppearance.BorderColor = Color.FromArgb(90, 110, 145);
            _btnCancel.BackColor = Color.FromArgb(40, 52, 78);
            _btnCancel.ForeColor = Color.White;
            _btnCancel.Click += delegate(object s, EventArgs e)
            {
                _cancelled = true;
                _btnCancel.Enabled = false;
                _lblDetail.Text = "正在取消，已复制的部分会清掉…";
            };

            Controls.Add(_lblName);
            Controls.Add(_bar);
            Controls.Add(_lblDetail);
            Controls.Add(_btnCancel);
        }

        /// <summary>由后台搬移线程调用，回传已复制字节与总字节。</summary>
        public void Report(long done, long total)
        {
            if (IsDisposed || !IsHandleCreated) return;
            int pct = total > 0 ? (int)Math.Min(100L, done * 100L / total) : 0;
            if (pct == _lastPct) return;
            _lastPct = pct;
            try
            {
                BeginInvoke((MethodInvoker)delegate()
                {
                    if (IsDisposed) return;
                    _bar.Value = pct;
                    _lblDetail.Text = Fmt(done) + " / " + Fmt(total) + "  (" + pct + "%)";
                });
            }
            catch { }
        }

        private static string Fmt(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024)
                return (bytes / (1024.0 * 1024 * 1024)).ToString("0.##") + " GB";
            if (bytes >= 1024L * 1024)
                return (bytes / (1024.0 * 1024)).ToString("0.#") + " MB";
            if (bytes >= 1024L)
                return (bytes / 1024.0).ToString("0") + " KB";
            return bytes + " B";
        }
    }
}
