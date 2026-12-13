using Bu.CLASS_CHAMCONG;
using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraTab;
using QLyNSu.Functions;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QLyNSu.FORM_CHAMCONG
{
    /// <summary>
    /// Quản lý nhân viên có hợp đồng trong kỳ nhưng chưa có phiếu lương:
    /// xem lý do lần tính gần nhất, tính bổ sung, sinh hồ sơ, đánh dấu "Không trả lương kỳ này" và thu hồi loại trừ.
    /// </summary>
    public sealed class FrmPayrollPendingEmployees : XtraForm
    {
        public int Period { get; }
        public bool DataChanged { get; private set; }

        private bool _busy;
        private bool _schemaReady;
        private bool _periodFrozen;
        private CancellationTokenSource _calcCts;

        private readonly LabelControl _summary = new LabelControl { Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(6, 4, 6, 6) };
        private readonly LabelControl _schemaNotice = new LabelControl { Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(8, 6, 8, 6), Visible = false };
        private readonly XtraTabControl _tabs = new XtraTabControl { Dock = DockStyle.Fill };
        private readonly XtraTabPage _tabPending = new XtraTabPage();
        private readonly XtraTabPage _tabExcluded = new XtraTabPage();
        private readonly GridControl _gridPending = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _viewPending;
        private readonly GridControl _gridExcluded = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _viewExcluded;

        private readonly Panel _progressPanel = new Panel { Dock = DockStyle.Bottom, Height = 44, Visible = false, Padding = new Padding(6), BackColor = Color.FromArgb(242, 246, 252) };
        private readonly System.Windows.Forms.ProgressBar _progressBar = new System.Windows.Forms.ProgressBar { Dock = DockStyle.Left, Width = 220, Minimum = 0, Maximum = 100 };
        private readonly LabelControl _progressLabel = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Padding = new Padding(10, 0, 10, 0) };
        private readonly SimpleButton _btnCancelCalc = new SimpleButton { Text = "Hủy", Dock = DockStyle.Right, Width = 88 };

        private readonly SimpleButton _btnRecalc = new SimpleButton { Text = "Tính bổ sung", Width = 145, Height = 34 };
        private readonly SimpleButton _btnGenProfile = new SimpleButton { Text = "Sinh hồ sơ cho NV đã chọn", Width = 205, Height = 34 };
        private readonly SimpleButton _btnExclude = new SimpleButton { Text = "Không trả lương kỳ này", Width = 185, Height = 34 };
        private readonly SimpleButton _btnRevoke = new SimpleButton { Text = "Thu hồi loại trừ", Width = 145, Height = 34, Visible = false };
        private readonly SimpleButton _btnRefresh = new SimpleButton { Text = "Tải lại", Width = 96, Height = 34 };
        private readonly SimpleButton _btnClose = new SimpleButton { Text = "Đóng", Width = 90, Height = 34 };

        public sealed class PendingGridRow
        {
            public decimal Manv { get; set; }
            public string MaNV { get; set; }
            public string HoTen { get; set; }
            public string PhongBan { get; set; }
            public string LyDo { get; set; }
            public string LanTinhLuc { get; set; }
            public PayrollPendingEmployee Source { get; set; }
        }

        public sealed class ExclusionGridRow
        {
            public decimal Manv { get; set; }
            public string MaNV { get; set; }
            public string HoTen { get; set; }
            public string LyDo { get; set; }
            public string NguoiThucHien { get; set; }
            public string ThoiDiem { get; set; }
            public PayrollExclusionDto Source { get; set; }
        }

        private static string T(string text) => TranslationManager.Translate(text);
        private static string PeriodText(int period) => $"{period % 100:00}/{period / 100}";

        public FrmPayrollPendingEmployees(int period)
        {
            Period = period;
            Text = T("Nhân viên chưa tính lương") + " – " + PeriodText(period);
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(1160, 680);
            MinimumSize = new Size(900, 520);
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(14);

            _summary.Appearance.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            _summary.Appearance.Options.UseFont = true;
            _summary.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

            _schemaNotice.Appearance.BackColor = Color.FromArgb(255, 244, 229);
            _schemaNotice.Appearance.ForeColor = Color.FromArgb(148, 72, 0);
            _schemaNotice.Appearance.Options.UseBackColor = true;
            _schemaNotice.Appearance.Options.UseForeColor = true;
            _schemaNotice.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            _schemaNotice.Text = T("Cần chạy migration V1_50 (TB_PAYROLL_RUN_ISSUE / TB_PAYROLL_EXCLUSION) để sử dụng chức năng Không trả lương kỳ này và xem đầy đủ lý do lần tính trước.");

            _viewPending = CreateView(_gridPending, multiSelect: true);
            _viewPending.SelectionChanged += (s, e) => SyncButtons();
            _viewPending.FocusedRowChanged += (s, e) => SyncButtons();

            _viewExcluded = CreateView(_gridExcluded, multiSelect: false);
            _viewExcluded.FocusedRowChanged += (s, e) => SyncButtons();

            _tabPending.Text = T("Chưa tính");
            _tabPending.Controls.Add(_gridPending);
            _tabExcluded.Text = T("Đã loại trừ");
            _tabExcluded.Controls.Add(_gridExcluded);
            _tabs.TabPages.AddRange(new[] { _tabPending, _tabExcluded });
            _tabs.SelectedPageChanged += (s, e) => SyncButtons();

            _progressLabel.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            _btnCancelCalc.Click += (s, e) => CancelCalculation();
            _progressPanel.Controls.Add(_progressLabel);
            _progressPanel.Controls.Add(_progressBar);
            _progressPanel.Controls.Add(_btnCancelCalc);

            _btnRecalc.Appearance.Font = new Font(Font, FontStyle.Bold);
            _btnRecalc.Appearance.Options.UseFont = true;
            _btnRecalc.Click += async (s, e) => await Guard(RecalculateSelected, "tính lương bổ sung");
            _btnGenProfile.Click += async (s, e) => await Guard(GenerateProfilesForSelected, "sinh hồ sơ theo hợp đồng");
            _btnExclude.Click += async (s, e) => await Guard(ExcludeSelected, "đánh dấu không trả lương kỳ này");
            _btnRevoke.Click += async (s, e) => await Guard(RevokeSelectedExclusion, "thu hồi loại trừ");
            _btnRefresh.Click += async (s, e) => await Guard(LoadData, "tải danh sách nhân viên chưa tính");
            _btnClose.Click += (s, e) => Close();

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 8, 0, 0)
            };
            footer.Controls.Add(_btnClose);
            footer.Controls.Add(_btnRefresh);
            footer.Controls.Add(_btnRevoke);
            footer.Controls.Add(_btnExclude);
            footer.Controls.Add(_btnGenProfile);
            footer.Controls.Add(_btnRecalc);

            Controls.Add(_tabs);
            Controls.Add(_progressPanel);
            Controls.Add(_schemaNotice);
            Controls.Add(_summary);
            Controls.Add(footer);

            Shown += async (s, e) => await Guard(LoadData, "tải danh sách nhân viên chưa tính");
            FormClosing += (s, e) =>
            {
                if (_busy)
                {
                    if (_calcCts != null && !_calcCts.IsCancellationRequested) CancelCalculation();
                    e.Cancel = true;
                }
            };

            TranslationManager.Translate(this);
            DesktopTypography.Apply(this);
        }

        private static GridView CreateView(GridControl grid, bool multiSelect)
        {
            var view = new GridView(grid);
            grid.MainView = view;
            view.OptionsBehavior.Editable = false;
            view.OptionsView.ShowGroupPanel = false;
            view.OptionsView.ColumnAutoWidth = true;
            view.OptionsView.RowAutoHeight = true;
            view.OptionsView.ShowAutoFilterRow = true;
            view.OptionsSelection.EnableAppearanceFocusedCell = false;
            view.OptionsSelection.MultiSelect = multiSelect;
            if (multiSelect)
            {
                view.OptionsSelection.MultiSelectMode = GridMultiSelectMode.CheckBoxRowSelect;
                view.OptionsSelection.CheckBoxSelectorColumnWidth = 36;
            }
            return view;
        }

        private async Task Guard(Func<Task> action, string context)
        {
            if (_busy) return;
            _busy = true;
            SyncButtons();
            try
            {
                await action();
            }
            catch (OperationCanceledException) { }
            catch (BusinessException ex)
            {
                XtraMessageBox.Show(this, ex.Message, T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show(this, ErrorHelper.ResolveUserFriendlyMessage(ex, context), T("Lỗi"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _busy = false;
                if (!IsDisposed) SyncButtons();
            }
        }

        private async Task LoadData()
        {
            var data = await FormDataLoader.ReadAsync(this, () =>
            {
                var svc = new PayrollRunIssueService();
                bool schema = svc.IsSchemaReady();
                var pending = svc.GetPendingEmployees(Period);
                var exclusions = schema ? svc.GetExclusions(Period) : new List<PayrollExclusionDto>();
                bool frozen = new KYCONG().IsPayrollFrozen(Period);
                return new { Schema = schema, Pending = pending, Exclusions = exclusions, Frozen = frozen };
            });

            _schemaReady = data.Schema;
            _periodFrozen = data.Frozen;
            _schemaNotice.Visible = !_schemaReady;

            _summary.Text =
                $"{T("Kỳ")} {PeriodText(Period)}  ·  {T("Nhân viên chưa tính")}: {data.Pending.Count}  ·  {T("Đã loại trừ")}: {data.Exclusions.Count}" +
                (_periodFrozen ? "  ·  " + T("Kỳ đã công bố và khóa bất biến") : "");

            _tabPending.Text = $"{T("Chưa tính")} ({data.Pending.Count})";
            _tabExcluded.Text = $"{T("Đã loại trừ")} ({data.Exclusions.Count})";

            BindPendingGrid(data.Pending);
            BindExcludedGrid(data.Exclusions);
            SyncButtons();
        }

        private void BindPendingGrid(List<PayrollPendingEmployee> items)
        {
            var rows = items.Select(p => new PendingGridRow
            {
                Manv = p.Manv,
                MaNV = p.Manv.ToString("0"),
                HoTen = p.HoTen ?? "",
                PhongBan = p.TenPhongBan ?? "",
                LyDo = p.LastIssues != null && p.LastIssues.Count > 0
                    ? string.Join("; ", p.LastIssues.Select(i => i.Detail).Where(d => !string.IsNullOrWhiteSpace(d)).Distinct())
                    : T("Chưa từng tính trong kỳ."),
                LanTinhLuc = p.LastRunAt.HasValue ? p.LastRunAt.Value.ToString("HH:mm dd/MM/yyyy") : "",
                Source = p
            }).ToList();

            _gridPending.RepositoryItems.Clear();
            var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
            _gridPending.RepositoryItems.Add(memo);
            _gridPending.DataSource = rows;
            _viewPending.PopulateColumns();
            foreach (DevExpress.XtraGrid.Columns.GridColumn c in _viewPending.Columns) c.Visible = false;

            SetCol(_viewPending, "MaNV", "Mã NV", 80, null);
            SetCol(_viewPending, "HoTen", "Họ tên", 175, null);
            SetCol(_viewPending, "PhongBan", "Phòng ban", 160, null);
            SetCol(_viewPending, "LyDo", "Lý do lần tính gần nhất", 430, memo);
            SetCol(_viewPending, "LanTinhLuc", "Lần tính lúc", 130, null);
            _viewPending.OptionsFind.AlwaysVisible = rows.Count > 20;
            DesktopTypography.Grid(_viewPending);
        }

        private void BindExcludedGrid(List<PayrollExclusionDto> items)
        {
            var rows = items.Select(x => new ExclusionGridRow
            {
                Manv = x.Manv,
                MaNV = x.Manv.ToString("0"),
                HoTen = x.HoTen ?? "",
                LyDo = x.LyDo ?? "",
                NguoiThucHien = "USER_" + x.CreatedBy.ToString("0"),
                ThoiDiem = x.CreatedAt.ToString("HH:mm dd/MM/yyyy"),
                Source = x
            }).ToList();

            _gridExcluded.RepositoryItems.Clear();
            var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
            _gridExcluded.RepositoryItems.Add(memo);
            _gridExcluded.DataSource = rows;
            _viewExcluded.PopulateColumns();
            foreach (DevExpress.XtraGrid.Columns.GridColumn c in _viewExcluded.Columns) c.Visible = false;

            SetCol(_viewExcluded, "MaNV", "Mã NV", 80, null);
            SetCol(_viewExcluded, "HoTen", "Họ tên", 180, null);
            SetCol(_viewExcluded, "LyDo", "Lý do không trả lương kỳ này", 470, memo);
            SetCol(_viewExcluded, "NguoiThucHien", "Người đánh dấu", 115, null);
            SetCol(_viewExcluded, "ThoiDiem", "Thời điểm", 130, null);
            _viewExcluded.OptionsFind.AlwaysVisible = rows.Count > 20;
            DesktopTypography.Grid(_viewExcluded);
        }

        private static void SetCol(GridView view, string field, string caption, int width, DevExpress.XtraEditors.Repository.RepositoryItem editor)
        {
            var c = view.Columns[field];
            if (c == null) return;
            c.Visible = true;
            c.Caption = T(caption);
            c.Width = width;
            if (editor != null) c.ColumnEdit = editor;
        }

        private List<PendingGridRow> SelectedPendingRows()
        {
            var list = new List<PendingGridRow>();
            foreach (int h in _viewPending.GetSelectedRows())
            {
                if (h < 0) continue;
                if (_viewPending.GetRow(h) is PendingGridRow row) list.Add(row);
            }
            if (list.Count == 0 && _viewPending.GetFocusedRow() is PendingGridRow focused) list.Add(focused);
            return list;
        }

        private void SyncButtons()
        {
            bool onPending = _tabs.SelectedTabPage == _tabPending;
            bool canEdit = UserSession.CanEdit("F_CC_BANGLUONG") && !_periodFrozen;
            bool canAdd = UserSession.CanAdd("F_CC_BANGLUONG") && !_periodFrozen;
            int selectedPending = onPending ? SelectedPendingRows().Count : 0;
            bool hasExcludedFocus = !onPending && _viewExcluded.GetFocusedRow() is ExclusionGridRow;

            _btnRecalc.Visible = onPending;
            _btnRecalc.Enabled = !_busy && canEdit && selectedPending > 0;
            _btnRecalc.Text = selectedPending > 0 ? $"{T("Tính bổ sung")} ({selectedPending})" : T("Tính bổ sung");

            _btnGenProfile.Visible = onPending;
            _btnGenProfile.Enabled = !_busy && canAdd && selectedPending > 0;

            _btnExclude.Visible = onPending && _schemaReady;
            _btnExclude.Enabled = !_busy && _schemaReady && canEdit && selectedPending > 0;

            _btnRevoke.Visible = !onPending && _schemaReady;
            _btnRevoke.Enabled = !_busy && _schemaReady && canEdit && hasExcludedFocus;

            _btnRefresh.Enabled = !_busy;
            _btnClose.Enabled = !_busy;
        }

        private void CancelCalculation()
        {
            if (_calcCts == null || _calcCts.IsCancellationRequested) return;
            _btnCancelCalc.Enabled = false;
            _progressLabel.Text = T("Đang hủy tính lương...");
            try { _calcCts.Cancel(); } catch (ObjectDisposedException) { }
        }

        private async Task RecalculateSelected()
        {
            var selected = SelectedPendingRows().Select(r => r.Manv).Distinct().ToList();
            if (selected.Count == 0) return;
            await RunSupplementaryLoop(selected);
        }

        private async Task RunSupplementaryLoop(List<decimal> targetManvs)
        {
            if (!UserSession.CanEdit("F_CC_BANGLUONG"))
            {
                XtraMessageBox.Show(this, T("Cần quyền Sửa chức năng Bảng lương (F_CC_BANGLUONG) để tính bổ sung."), T("Phân quyền"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int actorId = (int)UserSession.CurrentUser.IDUSER;
            var currentTargets = targetManvs;

            while (currentTargets != null && currentTargets.Count > 0)
            {
                _calcCts?.Dispose();
                _calcCts = new CancellationTokenSource();
                var token = _calcCts.Token;

                _progressBar.Value = 0;
                _progressLabel.Text = T("Đang chuẩn bị tính bổ sung...");
                _btnCancelCalc.Enabled = true;
                _progressPanel.Visible = true;

                Action<int, int, string> progress = (current, total, text) =>
                {
                    int percent = Math.Max(0, Math.Min(100, total > 0 ? current * 100 / total : current));
                    bool writing = text != null && text.IndexOf("ghi bảng lương", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!IsDisposed && IsHandleCreated)
                    {
                        try
                        {
                            BeginInvoke(new Action(() =>
                            {
                                if (IsDisposed) return;
                                _progressBar.Value = percent;
                                _progressLabel.Text = $"{text} ({percent}%)";
                                if (writing) _btnCancelCalc.Enabled = false;
                            }));
                        }
                        catch (InvalidOperationException) { }
                    }
                };

                PayrollRunResult result = null;
                try
                {
                    result = await FormDataLoader.ReadAsync(this, () =>
                        new BANGLUONG().TinhBoSung(Period, currentTargets, actorId, progress, token));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    _progressPanel.Visible = false;
                    XtraMessageBox.Show(this, T($"Đã hủy tính lương kỳ {PeriodText(Period)}. Chưa ghi phiếu nào."), T("Đã hủy"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                catch (Exception ex)
                {
                    _progressPanel.Visible = false;
                    var blocked = FrmPayrollRunResult.Find(ex);
                    if (blocked != null)
                    {
                        using (var dlg = new FrmPayrollRunResult(Period, blocked))
                        {
                            await ChildFormWindow.ShowAsync(this, dlg);
                            if (dlg.RecalculateRequested) continue;
                        }
                        await LoadData();
                        return;
                    }
                    throw;
                }
                finally
                {
                    _progressPanel.Visible = false;
                    _calcCts?.Dispose();
                    _calcCts = null;
                }

                DataChanged = true;
                await LoadData();
                if (IsDisposed) return;

                if (result.Skipped.Count > 0 || result.Warnings.Count > 0)
                {
                    using (var dlg = new FrmPayrollRunResult(Period, result))
                    {
                        await ChildFormWindow.ShowAsync(this, dlg);
                        if (dlg.RecalculateRequested && dlg.RecalculateEmployees.Count > 0)
                        {
                            currentTargets = dlg.RecalculateEmployees;
                            continue;
                        }
                    }
                    await LoadData();
                    return;
                }

                XtraMessageBox.Show(this,
                    T($"Đã tính bổ sung thành công {result.SUCCESS_COUNT} nhân viên cho kỳ {PeriodText(Period)} (Lần tính #{result.RUN_ID:0})."),
                    T("Hoàn tất"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }

        private async Task GenerateProfilesForSelected()
        {
            var manvs = SelectedPendingRows().Select(r => r.Manv).Distinct().ToList();
            if (manvs.Count == 0) return;
            if (!UserSession.CanAdd("F_CC_BANGLUONG"))
            {
                XtraMessageBox.Show(this, T("Cần quyền Thêm chức năng Bảng lương (F_CC_BANGLUONG) để sinh hồ sơ theo hợp đồng."), T("Phân quyền"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            using (var frm = new FrmPayrollProfileGeneration(Period, manvs))
            {
                await ChildFormWindow.ShowAsync(this, frm);
                if (frm.ProfilesCreated) DataChanged = true;
            }
            if (!IsDisposed) await LoadData();
        }

        private async Task ExcludeSelected()
        {
            var rows = SelectedPendingRows();
            if (rows.Count == 0) return;
            if (!UserSession.CanEdit("F_CC_BANGLUONG"))
            {
                XtraMessageBox.Show(this, T("Cần quyền Sửa chức năng Bảng lương (F_CC_BANGLUONG) để đánh dấu không trả lương kỳ này."), T("Phân quyền"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string previewNames = string.Join(", ", rows.Take(5).Select(r => $"NV {r.MaNV} - {r.HoTen}")) +
                (rows.Count > 5 ? $" … (+{rows.Count - 5})" : "");
            string desc = $"Đánh dấu \"Không trả lương kỳ này\" cho {rows.Count} nhân viên kỳ {PeriodText(Period)}: {previewNames}.\r\n" +
                "Những nhân viên này sẽ không chặn công bố lương và lý do sẽ được ghi lịch sử.";

            string reason;
            using (var dlg = new FrmPayrollReasonDialog("Không trả lương kỳ này", desc, "Xác nhận loại trừ"))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                reason = dlg.Reason;
            }

            decimal actorId = UserSession.CurrentUser.IDUSER;
            var manvs = rows.Select(r => r.Manv).Distinct().ToList();
            int count = await FormDataLoader.ReadAsync(this, () =>
                new PayrollRunIssueService().ExcludeEmployees(Period, manvs, reason, actorId));

            DataChanged = true;
            XtraMessageBox.Show(this, T($"Đã đánh dấu không trả lương kỳ {PeriodText(Period)} cho {count} nhân viên."), T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            await LoadData();
        }

        private async Task RevokeSelectedExclusion()
        {
            var row = _viewExcluded.GetFocusedRow() as ExclusionGridRow;
            if (row == null) return;
            if (!UserSession.CanEdit("F_CC_BANGLUONG"))
            {
                XtraMessageBox.Show(this, T("Cần quyền Sửa chức năng Bảng lương (F_CC_BANGLUONG) để thu hồi loại trừ."), T("Phân quyền"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string desc = $"Thu hồi đánh dấu \"Không trả lương kỳ này\" cho NV {row.MaNV} - {row.HoTen} (kỳ {PeriodText(Period)}).\r\n" +
                "Nhân viên sẽ quay lại danh sách Chưa tính và cần được tính bổ sung trước khi công bố.";
            string reason;
            using (var dlg = new FrmPayrollReasonDialog("Thu hồi loại trừ", desc, "Xác nhận thu hồi"))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                reason = dlg.Reason;
            }

            decimal actorId = UserSession.CurrentUser.IDUSER;
            await FormDataLoader.RunAsync(this, () =>
                new PayrollRunIssueService().RevokeExclusion(Period, row.Manv, reason, actorId));

            DataChanged = true;
            XtraMessageBox.Show(this, T($"Đã thu hồi loại trừ cho NV {row.MaNV} - {row.HoTen}."), T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            await LoadData();
        }
    }
}
