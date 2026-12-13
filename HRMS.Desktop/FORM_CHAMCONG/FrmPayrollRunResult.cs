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
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QLyNSu.FORM_CHAMCONG
{
    /// <summary>
    /// Màn hình kết quả tính lương với 2 chế độ:
    /// 1) Chế độ chặn kỳ (<see cref="PayrollBlockedException"/>): liệt kê vấn đề cấp kỳ / nhân viên và mở đúng nơi sửa.
    /// 2) Chế độ kết quả chạy (<see cref="PayrollRunResult"/>): hiển thị 2 tab Bỏ qua và Cảnh báo, cho chọn NV tính bổ sung.
    /// </summary>
    public sealed class FrmPayrollRunResult : XtraForm
    {
        public int Period { get; }

        /// <summary>Người dùng yêu cầu tính lại (cả kỳ khi lỗi P11, hoặc tính bổ sung các NV trong <see cref="RecalculateEmployees"/>).</summary>
        public bool RecalculateRequested { get; private set; }

        /// <summary>Danh sách MANV được chọn để gọi Tính bổ sung; rỗng nếu yêu cầu tính lại cả kỳ.</summary>
        public List<decimal> RecalculateEmployees { get; private set; } = new List<decimal>();

        private readonly PayrollBlockedException _error;
        private readonly PayrollRunResult _runResult;
        private readonly bool _isResultMode;

        private readonly LabelControl _summary = new LabelControl { Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(4, 4, 4, 10) };
        private readonly LabelControl _hint = new LabelControl { Dock = DockStyle.Bottom, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(4, 8, 4, 4) };
        private readonly SimpleButton _open = new SimpleButton { Text = "Mở nơi xử lý", Width = 240, Height = 34 };
        private readonly SimpleButton _recalcSelected = new SimpleButton { Text = "Tính bổ sung các NV đã chọn", Width = 225, Height = 34, Visible = false };

        // Chế độ blocked (1 lưới)
        private readonly GridControl _gridBlocked;
        private readonly GridView _viewBlocked;

        // Chế độ kết quả (2 tab Bỏ qua / Cảnh báo)
        private readonly XtraTabControl _tabs;
        private readonly XtraTabPage _tabSkipped;
        private readonly XtraTabPage _tabWarnings;
        private readonly GridControl _gridSkipped;
        private readonly GridView _viewSkipped;
        private readonly GridControl _gridWarnings;
        private readonly GridView _viewWarnings;

        private bool _busy;

        /// <summary>Một dòng hiển thị (DevExpress cần thuộc tính public).</summary>
        public sealed class Row
        {
            public string Nhom { get; set; }
            public string MaNV { get; set; }
            public string HoTen { get; set; }
            public DateTime? Ngay { get; set; }
            public string VanDe { get; set; }
            public string ViecCanLam { get; set; }
            public PayrollIssue Issue { get; set; }
        }

        private static string T(string text) => TranslationManager.Translate(text);

        public FrmPayrollRunResult(int period, PayrollBlockedException error)
        {
            Period = period;
            _error = error ?? throw new ArgumentNullException(nameof(error));
            _isResultMode = false;

            ConfigureWindow(T("Chưa tính được lương") + " – " + PeriodText(period));
            _summary.Text = BuildBlockedSummary();

            var rows = ToRows(error.Issues);
            _gridBlocked = new GridControl { Dock = DockStyle.Fill };
            _viewBlocked = ConfigureGrid(_gridBlocked, rows, multiSelect: false);

            var footer = BuildFooter();
            Controls.Add(_gridBlocked);
            Controls.Add(_hint);
            Controls.Add(_summary);
            Controls.Add(footer);

            Load += (s, e) => SyncAction();
            TranslationManager.Translate(this);
        }

        public FrmPayrollRunResult(int period, PayrollRunResult result)
        {
            Period = period;
            _runResult = result ?? throw new ArgumentNullException(nameof(result));
            _isResultMode = true;

            ConfigureWindow(T("Kết quả tính lương") + " – " + PeriodText(period));
            _summary.Text =
                $"{T("Đã tính")} {result.SUCCESS_COUNT} · " +
                $"{T("Bỏ qua")} {result.SkippedEmployeeCount} NV · " +
                $"{T("Cảnh báo")} {result.WarningEmployeeCount} NV · " +
                $"{T("Lần tính")} #{result.RUN_ID:0}";

            _tabs = new XtraTabControl { Dock = DockStyle.Fill };
            _tabSkipped = new XtraTabPage { Text = $"{T("Bỏ qua")} ({result.Skipped.Count})" };
            _tabWarnings = new XtraTabPage { Text = $"{T("Cảnh báo")} ({result.Warnings.Count})" };

            _gridSkipped = new GridControl { Dock = DockStyle.Fill };
            _viewSkipped = ConfigureGrid(_gridSkipped, ToRows(result.Skipped), multiSelect: true);
            _viewSkipped.SelectionChanged += (s, e) => SyncAction();

            _gridWarnings = new GridControl { Dock = DockStyle.Fill };
            _viewWarnings = ConfigureGrid(_gridWarnings, ToRows(result.Warnings), multiSelect: false);

            _tabSkipped.Controls.Add(_gridSkipped);
            _tabWarnings.Controls.Add(_gridWarnings);
            _tabs.TabPages.AddRange(new[] { _tabSkipped, _tabWarnings });
            _tabs.SelectedTabPage = result.Skipped.Count > 0 ? _tabSkipped : _tabWarnings;
            _tabs.SelectedPageChanged += (s, e) => SyncAction();

            _recalcSelected.Visible = result.Skipped.Count > 0 && UserSession.CanEdit("F_CC_BANGLUONG");
            _recalcSelected.Appearance.Font = new Font(Font, FontStyle.Bold);
            _recalcSelected.Appearance.Options.UseFont = true;
            _recalcSelected.Click += (s, e) => RequestRecalculateSelected();

            var footer = BuildFooter();
            Controls.Add(_tabs);
            Controls.Add(_hint);
            Controls.Add(_summary);
            Controls.Add(footer);

            Load += (s, e) => SyncAction();
            TranslationManager.Translate(this);
        }

        private static string PeriodText(int period) => $"{period % 100:00}/{period / 100}";

        private void ConfigureWindow(string title)
        {
            Text = title;
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(1200, 700);
            MinimumSize = new Size(880, 500);
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(16);

            _summary.Appearance.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            _summary.Appearance.Options.UseFont = true;
            _summary.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            _hint.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        }

        private List<Row> ToRows(IEnumerable<PayrollIssue> issues) =>
            (issues ?? Enumerable.Empty<PayrollIssue>()).Select(i => new Row
            {
                Nhom = GroupLabel(i),
                MaNV = i.Manv.HasValue ? i.Manv.Value.ToString("0") : "",
                HoTen = i.HoTen ?? "",
                Ngay = i.Ngay,
                VanDe = i.Detail ?? "",
                ViecCanLam = i.ActionLabel ?? "",
                Issue = i
            }).ToList();

        private static string GroupLabel(PayrollIssue i)
        {
            string prefix = i.Scope == PayrollIssueScope.Period
                ? T("Chặn cả kỳ")
                : i.Severity == PayrollIssueSeverity.Warning ? T("Cảnh báo") : T("Bỏ qua");
            string code = string.IsNullOrWhiteSpace(i.Code) ? "" : "[" + i.Code + "] ";
            return $"{prefix} – {code}{T(i.Title ?? i.Code ?? "")}";
        }

        private GridView ConfigureGrid(GridControl grid, List<Row> rows, bool multiSelect)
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
                view.OptionsSelection.ShowCheckBoxSelectorInGroupRow = DevExpress.Utils.DefaultBoolean.True;
            }
            view.OptionsFind.AlwaysVisible = rows.Count > 20;

            var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
            grid.RepositoryItems.Add(memo);
            grid.DataSource = rows;
            view.PopulateColumns();

            var grp = Column(view, "Nhom", "Nhóm vấn đề", 0, null);
            if (grp != null) grp.GroupIndex = 0;
            Column(view, "MaNV", "Mã NV", 70, null);
            Column(view, "HoTen", "Họ tên", 150, null);
            var day = Column(view, "Ngay", "Ngày", 85, null);
            if (day != null)
            {
                day.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
                day.DisplayFormat.FormatString = "dd/MM/yyyy";
            }
            Column(view, "VanDe", "Vấn đề cụ thể", 420, memo);
            Column(view, "ViecCanLam", "Việc cần làm tiếp theo", 320, memo);
            if (view.Columns["Issue"] != null) view.Columns["Issue"].Visible = false;

            view.ExpandAllGroups();
            if (rows.Count > 0) view.FocusedRowHandle = view.GetChildRowHandle(0, 0);
            view.FocusedRowChanged += (s, e) => SyncAction();
            view.DoubleClick += async (s, e) => await Guard(OpenSelected);
            DesktopTypography.Grid(view);
            return view;
        }

        private FlowLayoutPanel BuildFooter()
        {
            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 8, 0, 0)
            };
            footer.Controls.Add(Button("Đóng", () => { Close(); return Task.CompletedTask; }, 96));
            footer.Controls.Add(Button("Xuất Excel", ExportExcel, 115));
            footer.Controls.Add(Button("Sao chép nội dung", CopyContent, 145));
            footer.Controls.Add(_open);
            if (_isResultMode) footer.Controls.Add(_recalcSelected);
            _open.Click += async (s, e) => await Guard(OpenSelected);
            return footer;
        }

        private string BuildBlockedSummary()
        {
            int periodIssues = _error.Issues.Count(i => i.Scope == PayrollIssueScope.Period);
            if (periodIssues > 0)
                return T("Chưa ghi bảng lương nào.") + " " + periodIssues + " " + T("vấn đề chặn cả kỳ cần xử lý trước:") + "\n• " +
                       string.Join("\n• ", _error.Issues.Where(i => i.Scope == PayrollIssueScope.Period).Select(i => i.Detail));
            int employees = _error.EmployeeCount;
            return employees + "/" + _error.TotalEmployees + " " + T("nhân viên còn thiếu hoặc sai dữ liệu nên chưa tính được lương kỳ này.") +
                   "\n" + T("Chọn từng dòng rồi bấm nút xử lý; nhóm có nhiều nhân viên thường chung một nguyên nhân (sửa một lần cho cả nhóm).");
        }

        private string BuildClipboardText()
        {
            if (!_isResultMode) return _error.Message;
            var sb = new StringBuilder();
            sb.AppendLine(_summary.Text);
            if (_runResult.Skipped.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(T("DANH SÁCH BỎ QUA:"));
                foreach (var i in _runResult.Skipped) sb.AppendLine("• " + i.ToString());
            }
            if (_runResult.Warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(T("CẢNH BÁO:"));
                foreach (var i in _runResult.Warnings) sb.AppendLine("• " + i.ToString());
            }
            return sb.ToString().TrimEnd();
        }

        private Task CopyContent()
        {
            Clipboard.SetText(BuildClipboardText());
            XtraMessageBox.Show(this, T("Đã sao chép danh sách vấn đề."), T("Thông báo"));
            return Task.CompletedTask;
        }

        private static DevExpress.XtraGrid.Columns.GridColumn Column(
            GridView view, string field, string caption, int width, DevExpress.XtraEditors.Repository.RepositoryItem editor)
        {
            var c = view.Columns[field];
            if (c == null) return null;
            c.Caption = T(caption);
            c.Visible = true;
            if (width > 0) c.Width = width;
            if (editor != null) c.ColumnEdit = editor;
            return c;
        }

        private SimpleButton Button(string caption, Func<Task> action, int width)
        {
            var b = new SimpleButton { Text = caption, Width = width, Height = 34 };
            b.Click += async (s, e) => await Guard(action);
            return b;
        }

        private async Task Guard(Func<Task> action)
        {
            if (_busy) return;
            _busy = true;
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (BusinessException e) { XtraMessageBox.Show(this, e.Message, T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            catch (Exception e) { FormDataLoader.ShowLoadError(this, e); }
            finally { _busy = false; }
        }

        private GridView ActiveView =>
            !_isResultMode ? _viewBlocked : (_tabs.SelectedTabPage == _tabWarnings ? _viewWarnings : _viewSkipped);

        private GridControl ActiveGrid =>
            !_isResultMode ? _gridBlocked : (_tabs.SelectedTabPage == _tabWarnings ? _gridWarnings : _gridSkipped);

        private PayrollIssue Selected => (ActiveView?.GetFocusedRow() as Row)?.Issue;

        private List<decimal> SelectedSkippedEmployees()
        {
            if (!_isResultMode || _viewSkipped == null) return new List<decimal>();
            var handles = _viewSkipped.GetSelectedRows();
            var list = new List<decimal>();
            foreach (int h in handles)
            {
                if (h < 0) continue;
                var r = _viewSkipped.GetRow(h) as Row;
                if (r?.Issue?.Manv.HasValue == true) list.Add(r.Issue.Manv.Value);
            }
            if (list.Count == 0 && _viewSkipped.GetFocusedRow() is Row focused && focused.Issue?.Manv.HasValue == true)
                list.Add(focused.Issue.Manv.Value);
            return list.Distinct().ToList();
        }

        private void SyncAction()
        {
            var issue = Selected;
            _open.Enabled = issue != null && issue.ActionCode != PayrollIssueActions.ContactAdmin;
            _open.Text = ActionButtonText(issue);
            _hint.Text = issue == null
                ? ""
                : T("Việc cần làm:") + " " + issue.ActionLabel + (issue.Manv.HasValue ? "  (" + issue.EmployeeText + ")" : "");

            if (_isResultMode && _recalcSelected.Visible)
            {
                var selected = SelectedSkippedEmployees();
                _recalcSelected.Enabled = selected.Count > 0;
                _recalcSelected.Text = selected.Count > 0
                    ? T("Tính bổ sung") + $" ({selected.Count} NV)"
                    : T("Tính bổ sung các NV đã chọn");
            }
        }

        private static string ActionButtonText(PayrollIssue issue)
        {
            if (issue == null) return T("Mở nơi xử lý");
            switch (issue.ActionCode)
            {
                case PayrollIssueActions.Recalculate: return T("Tính lương lại");
                case PayrollIssueActions.GenerateProfiles: return T("Sinh hồ sơ theo hợp đồng");
                case PayrollIssueActions.OpenCompany: return T("Mở Công ty");
                case PayrollIssueActions.OpenAdvances: return T("Mở Ứng lương");
                default: return T("Mở nơi xử lý");
            }
        }

        private void RequestRecalculateSelected()
        {
            var manvs = SelectedSkippedEmployees();
            if (manvs.Count == 0)
            {
                XtraMessageBox.Show(this, T("Vui lòng chọn ít nhất một nhân viên trên tab Bỏ qua để tính bổ sung."), T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            RecalculateEmployees = manvs;
            RecalculateRequested = true;
            Close();
        }

        private async Task OpenSelected()
        {
            var issue = Selected;
            if (issue == null) return;
            decimal? manv = issue.Manv;
            DateTime? day = issue.Ngay ?? TryGetDateArg(issue, "NGAY");
            switch (issue.ActionCode)
            {
                case PayrollIssueActions.Recalculate:
                    RecalculateEmployees = new List<decimal>();
                    RecalculateRequested = true;
                    Close();
                    return;
                case PayrollIssueActions.OpenAttendancePeriod:
                case PayrollIssueActions.PublishAttendance:
                    await OpenForm(new FrmBangCong { InitialPeriod = Period }, "F_CC_BANGCONG");
                    return;
                case PayrollIssueActions.OpenAttendanceDetail:
                    await OpenForm(new FrmBangCong_ChiTiet { _MAKYCONG = Period, _nam = Period / 100, _thang = Period % 100 }, "F_CC_BANGCONG");
                    return;
                case PayrollIssueActions.OpenContracts:
                    await OpenForm(new QLyNSu.FrmHopDongLaoDong
                    {
                        InitialManv = manv,
                        InitialSoHd = TryGetStringArg(issue, "SOHD")
                    }, "F_NV_HOPDONG");
                    return;
                case PayrollIssueActions.OpenSalaryAdjustment:
                    await OpenForm(new FrmDieuChinhLuong(), "F_CC_BANGLUONG");
                    return;
                case PayrollIssueActions.GenerateProfiles:
                    if (!UserSession.CanAdd("F_CC_BANGLUONG"))
                        throw new UnauthorizedAccessException(T("Cần quyền Thêm chức năng Bảng lương (F_CC_BANGLUONG) để sinh hồ sơ theo hợp đồng."));
                    var targets = manv.HasValue ? new[] { manv.Value } : null;
                    await OpenForm(new FrmPayrollProfileGeneration(Period, targets), "F_CC_BANGLUONG");
                    return;
                case PayrollIssueActions.OpenCompany:
                    await OpenForm(new QLyNSu.FrmCongTy(), "F_DM_CONGTY");
                    return;
                case PayrollIssueActions.OpenAdvances:
                    await OpenForm(new FrmUngLuong
                    {
                        InitialEmployeeId = manv.HasValue ? (int)manv.Value : 0
                    }, "F_CC_UNGLUONG");
                    return;
                case PayrollIssueActions.OpenData:
                    string table = TryGetStringArg(issue, "TABLE");
                    if (string.IsNullOrWhiteSpace(table)) return;
                    PayrollPreparationDataService.Demand(table);
                    decimal? focusId = TryGetDecimalArg(issue, "RECORD_ID") ?? TryGetDecimalArg(issue, "POLICY_ID");
                    await OpenForm(new FrmPayrollDataEditor(Period, table, manv, day, focusId), PayrollPreparationDataService.Find(table).Capability);
                    return;
            }
        }

        private static string TryGetStringArg(PayrollIssue issue, string key)
        {
            if (issue?.Args == null || !issue.Args.TryGetValue(key, out var raw) || raw == null) return null;
            return Convert.ToString(raw, CultureInfo.InvariantCulture);
        }

        private static decimal? TryGetDecimalArg(PayrollIssue issue, string key)
        {
            if (issue?.Args == null || !issue.Args.TryGetValue(key, out var raw) || raw == null) return null;
            if (raw is decimal d) return d;
            return decimal.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
                ? (decimal?)parsed : null;
        }

        private static DateTime? TryGetDateArg(PayrollIssue issue, string key)
        {
            if (issue?.Args == null || !issue.Args.TryGetValue(key, out var raw) || raw == null) return null;
            if (raw is DateTime dt) return dt;
            return DateTime.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? (DateTime?)parsed : null;
        }

        private async Task OpenForm(Form child, string capability)
        {
            using (child)
            {
                if (!UserSession.CanView(capability))
                    throw new UnauthorizedAccessException(T("Cần quyền") + " " + capability + " " + T("để mở nơi xử lý. Hãy yêu cầu quản trị viên cấp quyền tương ứng."));
                await ChildFormWindow.ShowAsync(this, child);
            }
        }

        private Task ExportExcel()
        {
            string suffix = !_isResultMode ? "VanDe" : (_tabs.SelectedTabPage == _tabWarnings ? "CanhBao" : "BoQua");
            using (var dialog = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"KetQuaTinhLuong_{suffix}_{Period}.xlsx" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return Task.CompletedTask;
                ActiveGrid.ExportToXlsx(dialog.FileName);
                XtraMessageBox.Show(this, T("Đã xuất danh sách vấn đề ra") + " " + dialog.FileName, T("Thông báo"));
            }
            return Task.CompletedTask;
        }

        /// <summary>Tìm <see cref="PayrollBlockedException"/> trong chuỗi lỗi (kể cả bị bọc).</summary>
        public static PayrollBlockedException Find(Exception error)
        {
            while (error != null)
            {
                if (error is PayrollBlockedException blocked) return blocked;
                if (error is PayrollIssueException single) return PayrollBlockedException.Single(0, single.Issue, single);
                if (error is AggregateException aggregate && aggregate.InnerExceptions.Count == 1) { error = aggregate.InnerExceptions[0]; continue; }
                error = error.InnerException;
            }
            return null;
        }
    }
}
