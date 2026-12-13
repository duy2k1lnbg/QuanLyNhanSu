using Bu.CLASS_PAYROLL;
using DevExpress.XtraEditors;
using QLyNSu.Functions;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace QLyNSu.FORM_CHAMCONG
{
    /// <summary>
    /// Hộp thoại dùng chung nhập lý do bắt buộc (tối thiểu 5 ký tự) cho thao tác
    /// đánh dấu "Không trả lương kỳ này" và thu hồi loại trừ.
    /// </summary>
    public sealed class FrmPayrollReasonDialog : XtraForm
    {
        private readonly int _minLength;
        private readonly MemoEdit _memo = new MemoEdit { Dock = DockStyle.Fill };
        private readonly LabelControl _counter = new LabelControl { Dock = DockStyle.Bottom, Height = 24, AutoSizeMode = LabelAutoSizeMode.None };
        private readonly SimpleButton _confirm = new SimpleButton { Width = 140, Height = 34, Enabled = false };

        public string Reason => (_memo.Text ?? "").Trim();

        private static string T(string text) => TranslationManager.Translate(text);

        public FrmPayrollReasonDialog(
            string title,
            string description,
            string confirmText = "Xác nhận",
            int minLength = PayrollRunIssueService.MinReasonLength,
            int maxLength = 1000)
        {
            _minLength = Math.Max(1, minLength);
            Text = T(title);
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(560, 340);
            MinimumSize = new Size(460, 280);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Padding = new Padding(16);

            var lblDesc = new LabelControl
            {
                Dock = DockStyle.Top,
                AutoSizeMode = LabelAutoSizeMode.Vertical,
                Padding = new Padding(0, 0, 0, 10),
                Text = T(description)
            };
            lblDesc.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

            var lblInput = new LabelControl
            {
                Dock = DockStyle.Top,
                Height = 24,
                AutoSizeMode = LabelAutoSizeMode.None,
                Text = T($"Lý do (tối thiểu {_minLength} ký tự) *")
            };
            lblInput.Appearance.Font = new Font(Font, FontStyle.Bold);
            lblInput.Appearance.Options.UseFont = true;

            _memo.Properties.MaxLength = maxLength;
            _memo.Properties.NullValuePrompt = T("Nhập lý do rõ ràng để lưu lịch sử đối chiếu...");
            _memo.EditValueChanged += (s, e) => SyncState();

            _counter.Appearance.ForeColor = Color.FromArgb(120, 120, 120);
            _counter.Appearance.Options.UseForeColor = true;
            _counter.Padding = new Padding(0, 4, 0, 0);

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 10, 0, 0)
            };
            var btnCancel = new SimpleButton { Text = T("Hủy"), Width = 96, Height = 34 };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            _confirm.Text = T(confirmText);
            _confirm.Appearance.Font = new Font(Font, FontStyle.Bold);
            _confirm.Appearance.Options.UseFont = true;
            _confirm.Click += (s, e) =>
            {
                if (Reason.Length < _minLength)
                {
                    XtraMessageBox.Show(this, T($"Cần nhập lý do tối thiểu {_minLength} ký tự."), T("Thiếu lý do"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _memo.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };

            footer.Controls.Add(btnCancel);
            footer.Controls.Add(_confirm);

            var body = new Panel { Dock = DockStyle.Fill };
            body.Controls.Add(_memo);
            body.Controls.Add(_counter);

            Controls.Add(body);
            Controls.Add(lblInput);
            Controls.Add(lblDesc);
            Controls.Add(footer);

            CancelButton = btnCancel;
            Shown += (s, e) => { SyncState(); _memo.Focus(); };
            TranslationManager.Translate(this);
            DesktopTypography.Apply(this);
        }

        private void SyncState()
        {
            int len = Reason.Length;
            bool ok = len >= _minLength;
            _confirm.Enabled = ok;
            _counter.Text = ok
                ? $"{len}/{_memo.Properties.MaxLength} " + T("ký tự (hợp lệ)")
                : $"{len}/{_minLength} " + T("ký tự tối thiểu");
            _counter.Appearance.ForeColor = ok ? Color.FromArgb(30, 110, 52) : Color.FromArgb(176, 72, 0);
        }
    }
}

