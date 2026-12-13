using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;

namespace QLyNSu.FORM_CHAMCONG
{
    public sealed class FrmPayrollPublication : XtraForm
    {
        private readonly int period;
        private readonly decimal actor;
        private PayrollPublicationReview review;
        private bool schemaReady;
        private bool busy;
        private readonly Label summary = new Label { Dock = DockStyle.Fill, AutoSize = false };
        private readonly TextBox guidance = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = SystemColors.Control };
        private readonly TextBox reason = new TextBox { Dock = DockStyle.Fill, Multiline = true, MaxLength = 1000, ScrollBars = ScrollBars.Vertical };
        private readonly CheckBox legacy = new CheckBox { Dock = DockStyle.Fill, AutoSize = false };
        private readonly Button publish = new Button { AutoSize = true };
        private readonly Button viewList = new Button { AutoSize = true };
        private readonly Button openPending = new Button { AutoSize = true };
        private readonly Button excludeSkipped = new Button { AutoSize = true };
        private readonly Button refresh = new Button { AutoSize = true };
        private readonly Button close = new Button { AutoSize = true };

        private static string T(string value) => Functions.TranslationManager.Translate(value);
        private static string PeriodText(int p) => $"{p % 100:00}/{p / 100}";

        public FrmPayrollPublication(int selectedPeriod)
        {
            period = selectedPeriod; actor = UserSession.CurrentUser.IDUSER;
            Text = T("Công bố lương") + " - " + period;
            MinimumSize = new Size(860, 580); Size = new Size(940, 660); StartPosition = FormStartPosition.CenterParent;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(16) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            layout.Controls.Add(new Label { Dock = DockStyle.Fill, Text = T("Công bố để nhân viên xem phiếu lương trên Mobile và Web. Không thay đổi số tiền và không xác nhận đã chi trả.") }, 0, 0);
            layout.Controls.Add(summary, 0, 1); layout.Controls.Add(guidance, 0, 2);
            legacy.Text = T("Tôi đã đối chiếu hồ sơ lương lịch sử và xác nhận công bố đúng số liệu lưu trữ."); layout.Controls.Add(legacy, 0, 3);
            layout.Controls.Add(new Label { Dock = DockStyle.Fill, Text = T("Căn cứ công bố (5–1000 ký tự)") }, 0, 4); layout.Controls.Add(reason, 0, 5);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(0, 8, 0, 0) };
            publish.Text = T("Công bố lương");
            viewList.Text = T("Xem danh sách");
            openPending.Text = T("Mở danh sách nhân viên chưa tính");
            excludeSkipped.Text = T("Đánh dấu không trả lương kỳ này");
            refresh.Text = T("Kiểm tra lại");
            close.Text = T("Đóng");
            actions.Controls.AddRange(new Control[] { publish, viewList, openPending, excludeSkipped, refresh, close });
            layout.Controls.Add(actions, 0, 6);
            Controls.Add(layout);

            Functions.DesktopTypography.Apply(this);
            Shown += async (s, e) => await Reload();
            publish.Click += async (s, e) => await Save();
            viewList.Click += async (s, e) => await ShowDetailListDialogAsync();
            openPending.Click += async (s, e) => await OpenPendingEmployeesAsync();
            excludeSkipped.Click += async (s, e) => await ExcludeSkippedEmployeesFlowAsync();
            refresh.Click += async (s, e) => await Reload();
            close.Click += (s, e) => Close();
            FormClosing += (s, e) => { if (busy) e.Cancel = true; };
            publish.Enabled = false;
            viewList.Enabled = false;
            openPending.Visible = false;
            excludeSkipped.Visible = false;
        }

        public static string Guidance(string code)
        {
            return Guidance(code, null);
        }

        public static string Guidance(string code, PayrollPublicationBlockerDetail detail)
        {
            if (code == PayrollPublicationBlockerCodes.SkippedEmployees && detail != null)
            {
                string parts = string.Join(" ", new[] { detail.Summary, detail.Guidance }.Where(s => !string.IsNullOrWhiteSpace(s)));
                if (!string.IsNullOrWhiteSpace(parts)) return parts;
            }
            if (detail != null && !string.IsNullOrWhiteSpace(detail.Guidance))
                return detail.Guidance;

            switch (code)
            {
                case "PAYROLL_FROZEN": return ErrorHelper.PayrollFrozenMessage;
                case "GLOBAL_PERIOD_SCOPE": return "Kỳ công dùng chung giữa các công ty. Cần người quản trị có phạm vi toàn kỳ để công bố và khóa bất biến.";
                case "EMPTY_PAYROLL": return "Chưa có bảng lương. Mở Bảng lương và tính lương cho kỳ đã chọn.";
                case "LOCK_PERIOD": return "Đối chiếu lương, sau đó mở Bảng công và khóa kỳ công trước khi công bố lương.";
                case "CALCULATION_REQUIRED": return "Cần tính lại lương để có kết quả và phiên bản công hợp lệ. Thực hiện tại PC: Chấm công > Bảng lương > Tính lương.";
                case "INPUT_CHANGED": return "Đầu vào công hoặc hồ sơ đã thay đổi. Công bố lại công và tính lại lương trước khi công bố phiếu.";
                case "INVALID_TOTALS": return "Phiếu thiếu số tiền hoặc tổng thu nhập/khấu trừ không khớp thực lĩnh. Đối chiếu Chi tiết lương và tính lại.";
                case PayrollPublicationBlockerCodes.SkippedEmployees:
                    return detail != null && detail.AffectedCount > 0
                        ? $"Còn {detail.AffectedCount} nhân viên có hợp đồng trong kỳ nhưng chưa có phiếu lương. Mở danh sách nhân viên chưa tính để tính bổ sung hoặc đánh dấu Không trả lương kỳ này (kèm lý do)."
                        : "Còn nhân viên có hợp đồng trong kỳ nhưng chưa có phiếu lương. Mở danh sách nhân viên chưa tính để tính bổ sung hoặc đánh dấu Không trả lương kỳ này (kèm lý do).";
                default: return "Trạng thái phiếu chưa phù hợp để công bố. Kiểm tra và xử lý tại Bảng lương.";
            }
        }

        private bool HasSkippedBlocker => review != null && review.BlockerCodes != null && review.BlockerCodes.Contains(PayrollPublicationBlockerCodes.SkippedEmployees);

        private PayrollPublicationBlockerDetail SkippedBlockerDetail =>
            review?.BlockerDetails?.FirstOrDefault(d => d.Code == PayrollPublicationBlockerCodes.SkippedEmployees);

        private bool HasDetailRows => review != null &&
            ((review.BlockerDetails != null && review.BlockerDetails.Any(d => d.Employees != null && d.Employees.Count > 0))
             || (review.NegativeNetEmployees != null && review.NegativeNetEmployees.Count > 0));

        private void Toggle(bool value)
        {
            busy = value;
            refresh.Enabled = !value;
            close.Enabled = !value;
            reason.Enabled = !value && review?.Frozen != true;
            legacy.Enabled = !value && review?.Frozen != true;
            publish.Enabled = !value && review != null && review.CanPublish;
            viewList.Enabled = !value && HasDetailRows;

            bool hasSkipped = HasSkippedBlocker;
            openPending.Visible = hasSkipped;
            openPending.Enabled = !value && hasSkipped && UserSession.CanView("F_CC_BANGLUONG");

            excludeSkipped.Visible = hasSkipped && schemaReady;
            excludeSkipped.Enabled = !value && hasSkipped && schemaReady && review?.Frozen != true && UserSession.CanEdit("F_CC_BANGLUONG");
        }

        private async Task Reload()
        {
            if (busy) return; Toggle(true);
            try
            {
                var loaded = await Functions.FormDataLoader.ReadAsync(this, () => new
                {
                    Review = new PayrollPublicationService().Review(period, actor, "DESKTOP"),
                    Schema = new PayrollRunIssueService().IsSchemaReady()
                });
                review = loaded.Review;
                schemaReady = loaded.Schema;

                var skippedDetail = SkippedBlockerDetail;
                summary.Text = T("Kỳ công") + ": " + period + "\r\n" +
                    T("Tổng phiếu") + ": " + review.Total + "   " +
                    T("Chưa công bố") + ": " + review.Pending + "   " +
                    T("Đã công bố") + ": " + review.Published +
                    (skippedDetail != null && skippedDetail.AffectedCount > 0 ? "   " + T("Chưa tính") + ": " + skippedDetail.AffectedCount : "") +
                    (review.NegativeNetCount > 0 ? "   " + T("Cảnh báo thực lĩnh âm") + ": " + review.NegativeNetCount : "");

                var detailByCode = (review.BlockerDetails ?? new List<PayrollPublicationBlockerDetail>())
                    .GroupBy(d => d.Code)
                    .ToDictionary(g => g.Key, g => g.First());
                var lines = new List<string>();
                foreach (var code in review.BlockerCodes)
                {
                    detailByCode.TryGetValue(code, out var detail);
                    lines.Add("• [" + code + "] " + T(Guidance(code, detail)));
                }
                if (HasSkippedBlocker && !schemaReady)
                    lines.Add("• " + T("Cần chạy migration V1_50 để đánh dấu Không trả lương kỳ này."));
                if (!review.HasPermission) lines.Add("• " + T("Cần quyền Sửa của chức năng Công bố lương trên nền tảng đang sử dụng."));
                if (review.LegacyPending > 0) lines.Add("• " + T("Có phiếu lương lịch sử. Xác nhận đã đối chiếu hồ sơ lưu trữ trước khi công bố; không tính lại theo chính sách mới."));
                if (review.NegativeNetCount > 0) lines.Add("• " + T($"Cảnh báo (W06): Có {review.NegativeNetCount} phiếu lương thực lĩnh âm (< 0 đ). Bấm 'Xem danh sách' để đối chiếu tạm ứng/khấu trừ trước khi công bố."));
                if (review.Frozen) lines.Add("• " + T(ErrorHelper.PayrollFrozenMessage));
                if (lines.Count == 0 && review.CanPublish) lines.Add(T("Tất cả điều kiện đã đạt. Nhập căn cứ công bố rồi bấm 'Công bố lương'."));
                guidance.Text = string.Join("\r\n\r\n", lines);
                int detailCount = (review.BlockerDetails?.Sum(d => d.Employees?.Count ?? 0) ?? 0) + (review.NegativeNetEmployees?.Count ?? 0);
                viewList.Text = T("Xem danh sách") + (detailCount > 0 ? $" ({detailCount})" : "");
                legacy.Visible = review.LegacyPending > 0; legacy.Checked = false;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { review = null; Functions.FormDataLoader.ShowLoadError(this, ex); }
            finally { if (!IsDisposed) Toggle(false); }
        }

        private async Task OpenPendingEmployeesAsync()
        {
            if (busy) return;
            if (!UserSession.CanView("F_CC_BANGLUONG"))
            {
                XtraMessageBox.Show(this, T("Cần quyền xem Bảng lương (F_CC_BANGLUONG) để mở danh sách nhân viên chưa tính."), T("Phân quyền"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            using (var frm = new FrmPayrollPendingEmployees(period))
                await Functions.ChildFormWindow.ShowAsync(this, frm);
            if (!IsDisposed) await Reload();
        }

        private async Task ExcludeSkippedEmployeesFlowAsync()
        {
            if (busy || !HasSkippedBlocker || !schemaReady) return;
            await ShowDetailListDialogAsync(onlySkipped: true);
        }

        private async Task ShowDetailListDialogAsync(bool onlySkipped = false)
        {
            if (review == null) return;
            var rows = new List<BlockerGridRow>();
            if (review.BlockerDetails != null)
            {
                foreach (var detail in review.BlockerDetails)
                {
                    if (onlySkipped && detail.Code != PayrollPublicationBlockerCodes.SkippedEmployees) continue;
                    if (detail.Employees == null) continue;
                    foreach (var emp in detail.Employees)
                    {
                        rows.Add(new BlockerGridRow
                        {
                            ManvValue = emp.Manv,
                            MaChan = detail.Code,
                            MaNV = emp.Manv.ToString("0"),
                            HoTen = emp.HoTen ?? "",
                            TinhLuc = emp.CalculatedAt.HasValue ? emp.CalculatedAt.Value.ToString("HH:mm dd/MM/yyyy") : "",
                            LyDo = T(emp.Reason ?? "")
                        });
                    }
                }
            }
            if (!onlySkipped && review.NegativeNetEmployees != null)
            {
                foreach (var emp in review.NegativeNetEmployees)
                {
                    rows.Add(new BlockerGridRow
                    {
                        ManvValue = emp.Manv,
                        MaChan = "W06_THUC_LINH_AM",
                        MaNV = emp.Manv.ToString("0"),
                        HoTen = emp.HoTen ?? "",
                        TinhLuc = emp.CalculatedAt.HasValue ? emp.CalculatedAt.Value.ToString("HH:mm dd/MM/yyyy") : "",
                        LyDo = T(emp.Reason ?? "")
                    });
                }
            }
            if (rows.Count == 0) return;

            bool needsReload = false;
            using (var dlg = new XtraForm())
            {
                dlg.Text = T(onlySkipped ? "Nhân viên chưa tính (chặn công bố)" : "Danh sách chi tiết công bố lương") + " - " + period + $" ({rows.Count})";
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.Size = new Size(980, 560);
                dlg.MinimumSize = new Size(780, 420);
                dlg.Padding = new Padding(14);

                var grid = new GridControl { Dock = DockStyle.Fill };
                var view = new GridView(grid);
                grid.MainView = view;
                view.OptionsBehavior.Editable = false;
                view.OptionsView.ShowGroupPanel = false;
                view.OptionsView.ShowAutoFilterRow = true;
                view.OptionsView.RowAutoHeight = true;
                view.OptionsView.ColumnAutoWidth = true;
                bool canExcludeRows = schemaReady && review.Frozen != true && UserSession.CanEdit("F_CC_BANGLUONG") &&
                    rows.Any(r => r.MaChan == PayrollPublicationBlockerCodes.SkippedEmployees);
                view.OptionsSelection.MultiSelect = canExcludeRows;
                if (canExcludeRows)
                {
                    view.OptionsSelection.MultiSelectMode = GridMultiSelectMode.CheckBoxRowSelect;
                    view.OptionsSelection.CheckBoxSelectorColumnWidth = 36;
                }
                var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
                grid.RepositoryItems.Add(memo);

                grid.DataSource = rows;
                view.PopulateColumns();
                if (view.Columns["ManvValue"] != null) view.Columns["ManvValue"].Visible = false;
                if (view.Columns["MaChan"] != null) { view.Columns["MaChan"].Caption = T("Mã chặn / Cảnh báo"); view.Columns["MaChan"].Width = 160; }
                if (view.Columns["MaNV"] != null) { view.Columns["MaNV"].Caption = T("Mã NV"); view.Columns["MaNV"].Width = 75; }
                if (view.Columns["HoTen"] != null) { view.Columns["HoTen"].Caption = T("Họ tên"); view.Columns["HoTen"].Width = 175; }
                if (view.Columns["TinhLuc"] != null) { view.Columns["TinhLuc"].Caption = T("Tính lúc"); view.Columns["TinhLuc"].Width = 120; }
                if (view.Columns["LyDo"] != null) { view.Columns["LyDo"].Caption = T("Lý do"); view.Columns["LyDo"].Width = 390; view.Columns["LyDo"].ColumnEdit = memo; }
                Functions.DesktopTypography.Grid(view);

                var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
                var btnClose = new SimpleButton { Text = T("Đóng"), Width = 96, Height = 34 };
                btnClose.Click += (s, e) => dlg.Close();
                footer.Controls.Add(btnClose);

                if (canExcludeRows)
                {
                    var btnExclude = new SimpleButton { Text = T("Đánh dấu không trả lương kỳ này"), Width = 230, Height = 34 };
                    btnExclude.Click += async (s, e) =>
                    {
                        var chosen = new List<BlockerGridRow>();
                        foreach (int h in view.GetSelectedRows())
                        {
                            if (h < 0) continue;
                            if (view.GetRow(h) is BlockerGridRow row && row.MaChan == PayrollPublicationBlockerCodes.SkippedEmployees)
                                chosen.Add(row);
                        }
                        if (chosen.Count == 0 && view.GetFocusedRow() is BlockerGridRow focused && focused.MaChan == PayrollPublicationBlockerCodes.SkippedEmployees)
                            chosen.Add(focused);

                        if (chosen.Count == 0)
                        {
                            XtraMessageBox.Show(dlg, T("Chọn ít nhất một dòng có mã SKIPPED_EMPLOYEES để đánh dấu không trả lương kỳ này."), T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }

                        string previewNames = string.Join(", ", chosen.Take(5).Select(r => $"NV {r.MaNV} - {r.HoTen}")) +
                            (chosen.Count > 5 ? $" … (+{chosen.Count - 5})" : "");
                        string desc = $"Đánh dấu \"Không trả lương kỳ này\" cho {chosen.Count} nhân viên kỳ {PeriodText(period)}: {previewNames}.";
                        string lyDo;
                        using (var reasonDlg = new FrmPayrollReasonDialog("Không trả lương kỳ này", desc, "Xác nhận loại trừ"))
                        {
                            if (reasonDlg.ShowDialog(dlg) != DialogResult.OK) return;
                            lyDo = reasonDlg.Reason;
                        }

                        try
                        {
                            btnExclude.Enabled = false;
                            var manvs = chosen.Select(r => r.ManvValue).Distinct().ToList();
                            int excludedCount = await Functions.FormDataLoader.ReadAsync(dlg, () =>
                                new PayrollRunIssueService().ExcludeEmployees(period, manvs, lyDo, actor));
                            needsReload = true;
                            XtraMessageBox.Show(dlg, T($"Đã đánh dấu không trả lương kỳ {PeriodText(period)} cho {excludedCount} nhân viên."), T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                            dlg.Close();
                        }
                        catch (OperationCanceledException) { }
                        catch (BusinessException ex) { XtraMessageBox.Show(dlg, ex.Message, T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                        catch (Exception ex) { XtraMessageBox.Show(dlg, ErrorHelper.ResolveUserFriendlyMessage(ex, "đánh dấu không trả lương kỳ này"), T("Lỗi"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                        finally { if (!dlg.IsDisposed) btnExclude.Enabled = true; }
                    };
                    footer.Controls.Add(btnExclude);
                }

                var note = new LabelControl
                {
                    Dock = DockStyle.Top,
                    AutoSizeMode = LabelAutoSizeMode.Vertical,
                    Padding = new Padding(4, 2, 4, 8),
                    Text = T("Hiển thị tối đa 20 nhân viên cho mỗi mã chặn/cảnh báo.") +
                        (canExcludeRows ? " " + T("Đánh dấu chọn các dòng SKIPPED_EMPLOYEES để loại trừ có lý do, hoặc bấm 'Mở danh sách nhân viên chưa tính' để xem đầy đủ.") : "")
                };

                dlg.Controls.Add(grid);
                dlg.Controls.Add(note);
                dlg.Controls.Add(footer);
                Functions.DesktopTypography.Apply(dlg);
                await Functions.ChildFormWindow.ShowAsync(this, dlg);
            }

            if (needsReload && !IsDisposed) await Reload();
        }

        private sealed class BlockerGridRow
        {
            public decimal ManvValue { get; set; }
            public string MaChan { get; set; }
            public string MaNV { get; set; }
            public string HoTen { get; set; }
            public string TinhLuc { get; set; }
            public string LyDo { get; set; }
        }

        private async Task Save()
        {
            if (busy || review == null) return;
            if (!UserSession.IsLoggedIn || UserSession.CurrentUser == null || UserSession.CurrentUser.IDUSER != actor || !UserSession.CanEdit(PayrollPublicationService.Capability))
            { XtraMessageBox.Show(T("Cần quyền Sửa của chức năng Công bố lương trên nền tảng đang sử dụng."), T("Thông báo")); return; }
            if (reason.Text.Trim().Length < 5) { XtraMessageBox.Show(T("Nhập căn cứ công bố từ 5 đến 1000 ký tự."), T("Thông báo")); reason.Focus(); return; }
            if (review.LegacyPending > 0 && !legacy.Checked) { XtraMessageBox.Show(T("Cần xác nhận đã đối chiếu hồ sơ lương lịch sử."), T("Thông báo")); return; }
            string warningExtra = review.NegativeNetCount > 0
                ? "\r\n\r\n" + T($"Lưu ý: Có {review.NegativeNetCount} phiếu lương thực lĩnh âm (< 0 đ). Hãy chắc chắn bạn đã đối chiếu trước khi công bố.")
                : "";
            if (XtraMessageBox.Show(T("Công bố các phiếu đã kiểm tra cho nhân viên xem? Thao tác này không xác nhận chi trả.") + "\r\n\r\n" + T("Công bố sẽ khóa bất biến lương và bảng công của kỳ này. Sau công bố không được sửa, xóa, tính lại, đổi trạng thái hay mở khóa, kể cả ADMIN.") + warningExtra, T("Xác nhận"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var command = new PayrollPublicationCommand { ExpectedStamp = review.Stamp, Reason = reason.Text.Trim(), ConfirmLegacy = legacy.Checked }; Toggle(true);
            try
            {
                var result = await Functions.FormDataLoader.ReadAsync(this, () => new PayrollPublicationService().Publish(period, actor, "DESKTOP", command));
                XtraMessageBox.Show(T("Đã cập nhật số phiếu") + ": " + result.Changed, T("Thông báo")); reason.Clear();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Functions.FormDataLoader.ShowLoadError(this, ex); }
            finally { if (!IsDisposed) Toggle(false); }
            if (!IsDisposed) await Reload();
        }
    }
}
