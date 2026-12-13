using Bu.CLASS_CHAMCONG;
using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using QLyNSu.Functions;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QLyNSu.FORM_CHAMCONG
{
    public sealed class FrmPayrollWorkflow : XtraForm
    {
        public int Period { get; }
        public bool CalculationRequested { get; private set; }

        private PayrollReadinessReport _report;
        private readonly LabelControl _summary = new LabelControl { Dock = DockStyle.Top, Height = 64, AutoSizeMode = LabelAutoSizeMode.None, Padding = new Padding(10, 8, 10, 8) };
        private readonly LabelControl _guidance = new LabelControl { Dock = DockStyle.Top, Height = 82, AutoSizeMode = LabelAutoSizeMode.None, Padding = new Padding(8) };
        private readonly GridControl _steps = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _stepView;
        private readonly GridControl _issues = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _issueView;

        private readonly TextEdit _searchBox = new TextEdit { Width = 220 };
        private readonly ComboBoxEdit _severityFilter = new ComboBoxEdit { Width = 155 };
        private readonly SimpleButton _btnExport = new SimpleButton { Text = "Xuất Excel", Width = 105, Height = 30 };

        private readonly SimpleButton _calculate = new SimpleButton { Text = "Tiếp tục tính lương", Width = 245, Height = 34, Enabled = false };
        private readonly SimpleButton _btnGenerateProfiles = new SimpleButton { Text = "Sinh hồ sơ theo hợp đồng", Width = 200, Height = 34 };
        private readonly SimpleButton _open = new SimpleButton { Text = "Mở nơi xử lý", Width = 180, Height = 34 };

        private readonly DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit _guidanceEditor = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
        private readonly LabelControl _empty = new LabelControl { Text = "Bước này không có hồ sơ cần xử lý.", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
        private readonly GroupControl _detail = new GroupControl { Dock = DockStyle.Fill, Text = "Chi tiết bước đang chọn", Padding = new Padding(10) };

        private bool _busy;
        private List<IssueRow> _currentStepRows = new List<IssueRow>();

        public sealed class StepRow
        {
            public string Title { get; set; }
            public string Status { get; set; }
            public int IssueCount { get; set; }
            public PayrollPreparationStep Step { get; set; }
        }

        public sealed class IssueRow
        {
            public string SeverityText { get; set; }
            public string Code { get; set; }
            public string EmployeeIdText { get; set; }
            public string EmployeeName { get; set; }
            public DateTime? Day { get; set; }
            public string Reason { get; set; }
            public PayrollIssueSeverity Severity { get; set; }
            public PayrollPreparationIssue Issue { get; set; }
        }

        private sealed class FilterOption
        {
            public PayrollIssueSeverity? Value;
            public string Caption;
            public override string ToString() => TranslationManager.Translate(Caption);
        }

        private static string T(string text) => TranslationManager.Translate(text);

        public FrmPayrollWorkflow(int period)
        {
            if (!PayrollReadinessService.IsValidPeriod(period)) throw new ArgumentException("Kỳ công không hợp lệ.");
            Period = period;
            Text = T("Chuẩn bị tính lương") + " - " + period;
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(1240, 760);
            MinimumSize = new Size(940, 650);
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(14);

            _stepView = View(_steps, multiSelect: false);
            _stepView.OptionsView.ColumnAutoWidth = true;
            _stepView.OptionsView.RowAutoHeight = true;
            _stepView.RowHeight = 38;
            _steps.RepositoryItems.Add(_guidanceEditor);

            _issueView = View(_issues, multiSelect: true);
            _issueView.OptionsView.ColumnAutoWidth = true;
            _issueView.OptionsView.RowAutoHeight = true;
            _issueView.OptionsView.ShowAutoFilterRow = false;
            _issues.RepositoryItems.Add(_guidanceEditor);
            _issueView.FocusedRowChanged += (s, e) => SyncIssueSelection();
            _issueView.SelectionChanged += (s, e) => SyncIssueSelection();
            _issueView.DoubleClick += async (s, e) => await Guard(OpenSelected);
            _issueView.RowCellStyle += IssueView_RowCellStyle;

            var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 10, 0, 10) };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));

            var stepGroup = new GroupControl { Dock = DockStyle.Fill, Text = T("Các bước chuẩn bị"), Padding = new Padding(8), Margin = new Padding(0, 0, 10, 0) };
            stepGroup.Controls.Add(_steps);
            content.Controls.Add(stepGroup, 0, 0);
            content.Controls.Add(_detail, 1, 0);

            _guidance.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            _guidance.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;

            // Thanh lọc / tìm kiếm / Xuất Excel cho lưới vấn đề
            var filterBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, WrapContents = false, Padding = new Padding(4, 3, 4, 3) };
            _searchBox.Properties.NullValuePrompt = T("Tìm theo mã, tên NV, lý do...");
            _searchBox.EditValueChanged += (s, e) => ApplyIssueFilter();

            _severityFilter.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
            _severityFilter.Properties.Items.AddRange(new object[]
            {
                new FilterOption { Value = null, Caption = "Tất cả mức độ" },
                new FilterOption { Value = PayrollIssueSeverity.BlockPeriod, Caption = "Chặn kỳ" },
                new FilterOption { Value = PayrollIssueSeverity.SkipEmployee, Caption = "Sẽ bỏ qua" },
                new FilterOption { Value = PayrollIssueSeverity.Warning, Caption = "Cảnh báo" }
            });
            _severityFilter.SelectedIndex = 0;
            _severityFilter.SelectedIndexChanged += (s, e) => ApplyIssueFilter();

            _btnExport.Click += (s, e) => ExportIssuesExcel();
            filterBar.Controls.Add(_searchBox);
            filterBar.Controls.Add(_severityFilter);
            filterBar.Controls.Add(_btnExport);

            var actionPanel = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(4, 6, 4, 4) };
            actionPanel.Controls.Add(_open);
            actionPanel.Controls.Add(_btnGenerateProfiles);

            _detail.Controls.Add(_issues);
            _detail.Controls.Add(_empty);
            _detail.Controls.Add(filterBar);
            _detail.Controls.Add(_guidance);
            _detail.Controls.Add(actionPanel);

            _empty.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            _empty.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;

            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, 8, 0, 0) };
            footer.Controls.Add(Button("Đóng", () => { Close(); return Task.CompletedTask; }, 95));
            _calculate.Appearance.Font = new Font(Font, FontStyle.Bold);
            _calculate.Appearance.Options.UseFont = true;
            footer.Controls.Add(_calculate);
            footer.Controls.Add(Button("Kiểm tra lại cả kỳ", Reload, 155));

            var more = new ContextMenuStrip { Font = Font };
            AddAction(more, "Phân ca / ngày nghỉ", () => OpenData("TB_LICH_LAMVIEC"));
            AddAction(more, "Đơn nghỉ / vắng", () => OpenData("TB_YEUCAU_NGHIPHEP"));
            AddAction(more, "Điều chỉnh giờ công", () => OpenData("TB_YEUCAU_DIEUCHINHCONG"));
            AddAction(more, "Xác minh bất thường", () => OpenData("TB_CHAMCONG_BATTHUONG"));
            AddAction(more, "Đơn tăng ca", () => OpenData("TB_YEUCAU_TANGCA"));
            AddAction(more, "Công bố lại công", Publish);
            more.Items.Add(new ToolStripSeparator());
            AddAction(more, "Phụ cấp", () => OpenForm(new FrmPhuCap(), "F_CC_PHUCAP", null));
            AddAction(more, "Ứng lương", () => OpenForm(new FrmUngLuong(), "F_CC_UNGLUONG", null));
            AddAction(more, "Người phụ thuộc", () => OpenData("TB_NGUOI_PHU_THUOC"));
            AddAction(more, "Công ty (Vùng lương)", () => OpenForm(new QLyNSu.FrmCongTy(), "F_DM_CONGTY", null));

            var other = new SimpleButton { Text = T("Thao tác khác ▾"), Width = 145, Height = 34 };
            other.Click += (sender, args) => more.Show(other, new Point(0, other.Height));
            footer.Controls.Add(other);
            FormClosed += (sender, args) => more.Dispose();

            _summary.Appearance.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            _summary.Appearance.Options.UseFont = true;
            _summary.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            _summary.Appearance.BackColor = Color.FromArgb(242, 246, 252);
            _summary.Appearance.Options.UseBackColor = true;

            Controls.Add(content);
            Controls.Add(_summary);
            Controls.Add(footer);

            _stepView.FocusedRowChanged += (s, e) => SelectStep();
            _stepView.DoubleClick += async (s, e) => await Guard(OpenSelected);
            _open.Click += async (s, e) => await Guard(OpenSelected);
            _btnGenerateProfiles.Click += async (s, e) => await Guard(OpenProfileGeneration);
            _calculate.Click += async (s, e) => await Guard(async () =>
            {
                await Reload();
                if (_report?.CanCalculate != true || !UserSession.CanEdit("F_CC_BANGLUONG")) return;
                CalculationRequested = true;
                Close();
            });

            Load += async (s, e) => await Guard(Reload);
            TranslationManager.Translate(this);
        }

        private void AddAction(ContextMenuStrip menu, string caption, Func<Task> action)
        {
            var item = menu.Items.Add(T(caption));
            item.Click += async (s, e) => await Guard(action);
        }

        private static GridView View(GridControl grid, bool multiSelect)
        {
            var view = new GridView(grid);
            grid.MainView = view;
            view.OptionsBehavior.Editable = false;
            view.OptionsView.ShowGroupPanel = false;
            view.OptionsView.ColumnAutoWidth = false;
            view.OptionsDetail.EnableMasterViewMode = false;
            view.OptionsSelection.EnableAppearanceFocusedCell = false;
            view.OptionsSelection.MultiSelect = multiSelect;
            if (multiSelect)
            {
                view.OptionsSelection.MultiSelectMode = GridMultiSelectMode.CheckBoxRowSelect;
                view.OptionsSelection.CheckBoxSelectorColumnWidth = 34;
                view.OptionsSelection.ShowCheckBoxSelectorInGroupRow = DevExpress.Utils.DefaultBoolean.True;
            }
            view.RowHeight = 30;
            view.Appearance.HeaderPanel.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            view.Appearance.HeaderPanel.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            return view;
        }

        private SimpleButton Button(string caption, Func<Task> action, int width = 145)
        {
            var b = new SimpleButton { Text = T(caption), Width = width, Height = 34 };
            b.Click += async (s, e) => await Guard(action);
            return b;
        }

        private async Task Guard(Func<Task> action)
        {
            if (_busy) return;
            _busy = true;
            try { await action(); }
            catch (OperationCanceledException) { }
            catch (BusinessException ex) { XtraMessageBox.Show(this, ex.Message, T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            catch (Exception e) { FormDataLoader.ShowLoadError(this, e); }
            finally { _busy = false; }
        }

        public void ApplyReport(PayrollReadinessReport report)
        {
            ApplyReportInternal(report, keepStepIndex: -1);
        }

        private void ApplyReportInternal(PayrollReadinessReport report, int keepStepIndex)
        {
            if (report.Period != Period) throw new ArgumentException("Kết quả kiểm tra không thuộc kỳ đang mở.");
            _report = report;

            var stepRows = report.Steps.Select(s => new StepRow
            {
                Title = s.Title,
                Status = T(s.Status),
                IssueCount = s.Issues?.Count ?? 0,
                Step = s
            }).ToList();

            _steps.DataSource = stepRows;
            _stepView.PopulateColumns();
            foreach (DevExpress.XtraGrid.Columns.GridColumn c in _stepView.Columns) c.Visible = false;
            SetColumn(_stepView, "Title", "Bước thực hiện", 240);
            SetColumn(_stepView, "Status", "Kết quả", 95);
            SetColumn(_stepView, "IssueCount", "Số mục", 65);
            _stepView.OptionsView.RowAutoHeight = true;
            if (_stepView.Columns["Title"] != null) _stepView.Columns["Title"].ColumnEdit = _guidanceEditor;
            DesktopTypography.Grid(_stepView);
            _stepView.RowHeight = 38;

            var sum = report.Summary ?? new PayrollReadinessSummary();
            _summary.Text =
                $"{T("Tháng")} {Period % 100:00}/{Period / 100}  ·  " +
                $"{T("Chặn kỳ")}: {sum.BlockingIssues}  ·  " +
                $"{T("Sẽ bỏ qua")}: {sum.SkippedEmployees} NV  ·  " +
                $"{T("Cảnh báo")}: {sum.WarningEmployees} NV  ·  " +
                $"{T("Đủ điều kiện")}: {sum.EligibleEmployees}/{sum.TotalEmployees}";

            bool canCalc = report.CanCalculate && UserSession.CanEdit("F_CC_BANGLUONG");
            _calculate.Enabled = canCalc;
            _calculate.Text = T($"Tính lương {sum.EligibleEmployees} NV (bỏ qua {sum.SkippedEmployees})");
            _btnGenerateProfiles.Enabled = UserSession.CanAdd("F_CC_BANGLUONG");

            int focusIndex = keepStepIndex >= 0 && keepStepIndex < report.Steps.Count
                ? keepStepIndex
                : report.Steps.FindIndex(s => s.Blocking);
            if (focusIndex < 0 && report.Steps.Count > 0) focusIndex = 0;
            if (focusIndex >= 0) _stepView.FocusedRowHandle = focusIndex;
            SelectStep();
        }

        private async Task Reload()
        {
            if (!UserSession.CanView("F_CC_BANGLUONG"))
                throw new UnauthorizedAccessException(T("Cần quyền xem Bảng lương."));
            int prevStep = _stepView.FocusedRowHandle;
            var report = await FormDataLoader.ReadAsync(this, () => new PayrollReadinessService().Inspect(Period));
            ApplyReportInternal(report, prevStep);
        }

        private async Task ReloadForEmployees(IReadOnlyCollection<decimal> manvs)
        {
            if (_report == null || manvs == null || manvs.Count == 0)
            {
                await Reload();
                return;
            }
            int prevStep = _stepView.FocusedRowHandle;
            var targetList = manvs.Where(m => m > 0).Distinct().ToList();
            if (targetList.Count == 0)
            {
                await Reload();
                return;
            }
            var partial = await FormDataLoader.ReadAsync(this, () => new PayrollReadinessService().Inspect(Period, targetList));
            var merged = MergePartialReport(_report, partial, new HashSet<decimal>(targetList));
            ApplyReportInternal(merged, prevStep);
        }

        /// <summary>
        /// Chỉ thay thế vấn đề của các nhân viên vừa xử lý (và cập nhật vấn đề cấp kỳ) vào báo cáo đang hiển thị,
        /// tránh phải kiểm tra lại toàn bộ nhân viên trong kỳ.
        /// </summary>
        private static PayrollReadinessReport MergePartialReport(
            PayrollReadinessReport current,
            PayrollReadinessReport partial,
            HashSet<decimal> updatedManvs)
        {
            for (int idx = 0; idx < current.Steps.Count; idx++)
            {
                var curStep = current.Steps[idx];
                var partStep = partial.Steps.FirstOrDefault(s => s.Target == curStep.Target && s.Title == curStep.Title)
                    ?? (idx < partial.Steps.Count && partial.Steps[idx].Target == curStep.Target ? partial.Steps[idx] : null);
                if (partStep == null) continue;

                curStep.Blocking = partStep.Blocking;
                if (curStep.Target == PayrollPreparationTarget.Period || curStep.Target == PayrollPreparationTarget.Policies || curStep.Target == PayrollPreparationTarget.Database)
                {
                    curStep.Issues = partStep.Issues.ToList();
                    curStep.Guidance = partStep.Guidance;
                }
                else
                {
                    var kept = curStep.Issues.Where(i => i.EmployeeId > 0 && !updatedManvs.Contains(i.EmployeeId)).ToList();
                    kept.AddRange(partStep.Issues);
                    curStep.Issues = kept;
                }
                curStep.Status = curStep.Blocking ? "Cần xử lý" : (curStep.Issues.Count > 0 ? "Cần lưu ý" : "Đã kiểm tra");
            }

            var allIssues = current.Steps.SelectMany(s => s.Issues).ToList();
            var skipped = new HashSet<decimal>(allIssues.Where(i => i.EmployeeId > 0 && i.Severity == PayrollIssueSeverity.SkipEmployee).Select(i => i.EmployeeId));
            var warned = new HashSet<decimal>(allIssues.Where(i => i.EmployeeId > 0 && i.Severity == PayrollIssueSeverity.Warning).Select(i => i.EmployeeId));
            int total = current.Summary?.TotalEmployees ?? 0;
            current.Summary = new PayrollReadinessSummary
            {
                TotalEmployees = total,
                SkippedEmployees = skipped.Count,
                WarningEmployees = warned.Count(m => !skipped.Contains(m)),
                EligibleEmployees = Math.Max(0, total - skipped.Count),
                BlockingIssues = current.Steps.Count(s => s.Blocking) + allIssues.Count(i => i.Severity == PayrollIssueSeverity.BlockPeriod && i.EmployeeId <= 0 && !current.Steps.Any(s => s.Blocking && s.Issues.Contains(i)))
            };
            current.CheckedAt = partial.CheckedAt;
            return current;
        }

        private PayrollPreparationStep SelectedStep => (_stepView.GetFocusedRow() as StepRow)?.Step;
        private PayrollPreparationIssue SelectedIssue => (_issueView.GetFocusedRow() as IssueRow)?.Issue;

        private List<decimal> SelectedEmployeeIds()
        {
            var ids = new List<decimal>();
            foreach (int h in _issueView.GetSelectedRows())
            {
                if (h < 0) continue;
                if (_issueView.GetRow(h) is IssueRow row && row.Issue != null && row.Issue.EmployeeId > 0)
                    ids.Add(row.Issue.EmployeeId);
            }
            if (ids.Count == 0 && SelectedIssue != null && SelectedIssue.EmployeeId > 0)
                ids.Add(SelectedIssue.EmployeeId);
            return ids.Distinct().ToList();
        }

        private void SelectStep()
        {
            var step = SelectedStep;
            _detail.Text = T(step?.Title ?? "Chi tiết bước đang chọn");
            _open.Enabled = step != null;
            _open.Text = T(step?.Target == PayrollPreparationTarget.PublishAttendance ? "Công bố lại công" : "Mở nơi xử lý");
            _guidance.Text = T(step?.Guidance ?? "");

            _currentStepRows = (step?.Issues ?? new List<PayrollPreparationIssue>()).Select(i => new IssueRow
            {
                SeverityText = SeverityBadge(i.Severity),
                Code = string.IsNullOrWhiteSpace(i.Code) ? T("CHUNG") : i.Code,
                EmployeeIdText = i.EmployeeId > 0 ? i.EmployeeId.ToString("0") : "",
                EmployeeName = i.EmployeeName ?? "",
                Day = i.Day,
                Reason = i.Reason ?? "",
                Severity = i.Severity,
                Issue = i
            }).ToList();

            ApplyIssueFilter();
        }

        private void ApplyIssueFilter()
        {
            string query = (_searchBox.Text ?? "").Trim();
            var sevFilter = (_severityFilter.SelectedItem as FilterOption)?.Value;

            IEnumerable<IssueRow> filtered = _currentStepRows;
            if (sevFilter.HasValue) filtered = filtered.Where(r => r.Severity == sevFilter.Value);
            if (!string.IsNullOrEmpty(query))
            {
                filtered = filtered.Where(r =>
                    (r.Code != null && r.Code.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (r.EmployeeIdText != null && r.EmployeeIdText.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (r.EmployeeName != null && r.EmployeeName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (r.Reason != null && r.Reason.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            }
            var rows = filtered.ToList();

            _issues.Visible = rows.Count > 0;
            _empty.Visible = rows.Count == 0;
            _btnExport.Enabled = rows.Count > 0;

            _issues.DataSource = rows;
            _issueView.PopulateColumns();
            foreach (DevExpress.XtraGrid.Columns.GridColumn c in _issueView.Columns) c.Visible = false;

            var colCode = SetColumn(_issueView, "Code", "Mã vấn đề", 150);
            if (colCode != null) colCode.GroupIndex = 0;
            SetColumn(_issueView, "SeverityText", "Mức độ", 100);
            SetColumn(_issueView, "EmployeeIdText", "Mã NV", 70);
            SetColumn(_issueView, "EmployeeName", "Họ tên", 145);
            var colDay = SetColumn(_issueView, "Day", "Ngày công", 90);
            if (colDay != null)
            {
                colDay.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
                colDay.DisplayFormat.FormatString = "dd/MM/yyyy";
            }
            var colReason = SetColumn(_issueView, "Reason", "Cần xử lý", 310);
            if (colReason != null) colReason.ColumnEdit = _guidanceEditor;

            _issueView.ExpandAllGroups();
            DesktopTypography.Grid(_issueView);
            SyncIssueSelection();
        }

        private void SyncIssueSelection()
        {
            var issue = SelectedIssue;
            _guidance.Text = T(issue?.Reason ?? SelectedStep?.Guidance ?? "");
            var selectedIds = SelectedEmployeeIds();
            _btnGenerateProfiles.Text = selectedIds.Count > 0
                ? T("Sinh hồ sơ") + $" ({selectedIds.Count} NV)"
                : T("Sinh hồ sơ theo hợp đồng");
        }

        private static string SeverityBadge(PayrollIssueSeverity severity)
        {
            switch (severity)
            {
                case PayrollIssueSeverity.BlockPeriod: return "⛔ " + T("Chặn kỳ");
                case PayrollIssueSeverity.Warning: return "⚠ " + T("Cảnh báo");
                default: return "⏭ " + T("Bỏ qua");
            }
        }

        private void IssueView_RowCellStyle(object sender, RowCellStyleEventArgs e)
        {
            if (e.Column.FieldName != "SeverityText") return;
            var row = _issueView.GetRow(e.RowHandle) as IssueRow;
            if (row == null) return;
            if (row.Severity == PayrollIssueSeverity.BlockPeriod) e.Appearance.ForeColor = Color.FromArgb(180, 32, 32);
            else if (row.Severity == PayrollIssueSeverity.Warning) e.Appearance.ForeColor = Color.FromArgb(168, 96, 0);
            else e.Appearance.ForeColor = Color.FromArgb(32, 84, 150);
            e.Appearance.Font = new Font(e.Appearance.Font, FontStyle.Bold);
        }

        private static DevExpress.XtraGrid.Columns.GridColumn SetColumn(GridView view, string field, string title, int width)
        {
            var c = view.Columns[field];
            if (c == null) return null;
            c.Visible = true;
            c.Caption = T(title);
            c.MinWidth = Math.Min(width, 65);
            c.Width = width;
            return c;
        }

        private async Task OpenSelected()
        {
            var selectedIds = SelectedEmployeeIds();
            var issue = SelectedIssue;
            switch (SelectedStep?.Target)
            {
                case PayrollPreparationTarget.Period:
                    await OpenForm(new FrmBangCong { InitialPeriod = Period }, "F_CC_BANGCONG", null);
                    break;
                case PayrollPreparationTarget.Contracts:
                    await OpenForm(new QLyNSu.FrmHopDongLaoDong
                    {
                        InitialManv = issue != null && issue.EmployeeId > 0 ? (decimal?)issue.EmployeeId : null
                    }, "F_NV_HOPDONG", selectedIds);
                    break;
                case PayrollPreparationTarget.Policies:
                    await OpenData("TB_CHINH_SACH_LUONG", null);
                    break;
                case PayrollPreparationTarget.Insurance:
                    await OpenData("TB_NHANVIEN_BAOHIEM_THAM_GIA", selectedIds);
                    break;
                case PayrollPreparationTarget.Union:
                    await OpenData("TB_NHANVIEN_CONG_DOAN_THAM_GIA", selectedIds);
                    break;
                case PayrollPreparationTarget.Tax:
                    await OpenData(issue?.ActionTable ?? "TB_NHANVIEN_THUE", selectedIds);
                    break;
                case PayrollPreparationTarget.PublishAttendance:
                    await Publish();
                    break;
                case PayrollPreparationTarget.Occurrences:
                    await OpenForm(new FrmPhatSinhLuong { InitialPeriod = Period }, "F_CC_BANGLUONG", selectedIds);
                    break;
                case PayrollPreparationTarget.Attendance:
                    if (issue?.Day != null) await OpenData(issue.ActionTable ?? "TB_LICH_LAMVIEC", selectedIds);
                    else await OpenForm(new FrmBangCong_ChiTiet { _MAKYCONG = Period, _nam = Period / 100, _thang = Period % 100 }, "F_CC_BANGCONG", selectedIds);
                    break;
                case PayrollPreparationTarget.Database:
                    await OpenForm(new QLyNSu.FORM_SYSTEM.FrmDatabaseConfig(), "F_SYSTEM_DB_CONFIG", null);
                    break;
            }
        }

        private async Task OpenProfileGeneration()
        {
            if (!UserSession.CanAdd("F_CC_BANGLUONG"))
                throw new UnauthorizedAccessException(T("Cần quyền Thêm chức năng Bảng lương (F_CC_BANGLUONG) để sinh hồ sơ theo hợp đồng."));
            var selectedIds = SelectedEmployeeIds();
            var targets = selectedIds.Count > 0 ? selectedIds : null;
            bool created;
            using (var frm = new FrmPayrollProfileGeneration(Period, targets))
            {
                await ChildFormWindow.ShowAsync(this, frm);
                created = frm.ProfilesCreated;
            }
            if (IsDisposed) return;
            if (targets != null && targets.Count > 0) await ReloadForEmployees(targets);
            else if (created) await Reload();
        }

        private async Task OpenData(string table, List<decimal> reloadEmployees = null)
        {
            PayrollPreparationDataService.Demand(table);
            var issue = SelectedIssue;
            decimal? empId = issue != null && issue.EmployeeId > 0 ? (decimal?)issue.EmployeeId : null;
            var targets = reloadEmployees ?? (empId.HasValue ? new List<decimal> { empId.Value } : null);
            await OpenForm(new FrmPayrollDataEditor(Period, table, empId, issue?.Day), PayrollPreparationDataService.Find(table).Capability, targets);
        }

        private async Task OpenForm(Form child, string capability, List<decimal> reloadEmployees)
        {
            using (child)
            {
                if (!UserSession.CanView(capability))
                    throw new UnauthorizedAccessException(T("Cần quyền") + " " + capability + " " + T("để mở nơi xử lý. Hãy yêu cầu quản trị viên cấp quyền tương ứng."));
                await ChildFormWindow.ShowAsync(this, child);
            }
            if (IsDisposed) return;
            if (reloadEmployees != null && reloadEmployees.Count > 0) await ReloadForEmployees(reloadEmployees);
            else await Reload();
        }

        private async Task Publish()
        {
            if (!UserSession.CanView("F_CC_BANGCONG") || !UserSession.CanEdit("F_CC_BANGCONG"))
                throw new UnauthorizedAccessException(T("Cần quyền sửa Bảng công để công bố công."));
            if (XtraMessageBox.Show(this, T("Công bố lại công kỳ") + " " + Period + " " + T("từ dữ liệu nguồn và đơn đã phê duyệt? Bất thường còn tồn tại sẽ tiếp tục làm bỏ qua nhân viên tương ứng khi tính lương."), T("Công bố bảng công"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            long actor = (long)UserSession.CurrentUser.IDUSER;
            var result = await FormDataLoader.ReadAsync(this, () => new AttendancePublishingService().PublishAttendance(new AttendancePublishRequest { MaKyCong = Period, NguoiThucHien = actor, ForceRecalculate = true, MaYeuCau = "DESKTOP-PREPARATION-" + Guid.NewGuid().ToString("N"), GhiChu = "Công bố công theo quy trình chuẩn bị tính lương" }));
            if (!result.Success) throw new InvalidOperationException(result.ErrorMessage);
            await Reload();
            XtraMessageBox.Show(this, $"Đã công bố {result.SoNgayCong} ngày công. {result.SoNgaySanSang} ngày đủ điều kiện; {result.SoNgayChoXacMinh} ngày chờ xác minh. Kiểm tra danh sách còn cần xử lý.", T("Công bố bảng công"));
        }

        private void ExportIssuesExcel()
        {
            if (_issueView.RowCount == 0) return;
            using (var dialog = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"ChuanBiTinhLuong_{Period}.xlsx" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _issues.ExportToXlsx(dialog.FileName);
                XtraMessageBox.Show(this, T("Đã xuất danh sách vấn đề ra") + " " + dialog.FileName, T("Thông báo"));
            }
        }
    }
}
