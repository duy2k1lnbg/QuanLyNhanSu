using DevExpress.XtraEditors;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bu.CLASS_CHAMCONG;
using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using DA;

namespace QLyNSu.FORM_CHAMCONG
{
    public partial class FrmBangLuong : DevExpress.XtraEditors.XtraForm
    {
        private BANGLUONG _bangluong;
        private KYCONG _kycong;
        private bool _isCalculating;
        private int _pendingGeneration;
        private int _currentPendingCount;
        private CancellationTokenSource _calcCts;

        private LabelControl _lblLyDoKhongTinh;
        private SimpleButton _btnPendingEmployees;
        private Panel _calcProgressPanel;
        private System.Windows.Forms.ProgressBar _calcProgressBar;
        private LabelControl _calcProgressLabel;
        private SimpleButton _btnCancelCalc;

        public FrmBangLuong()
        {
            InitializeComponent();
            Functions.DesktopTypography.Apply(this, barManager1);
            var preparation = new DevExpress.XtraBars.BarButtonItem(barManager1, Functions.TranslationManager.Translate("Quy trình tính lương"));
            preparation.ItemClick += async (s, e) => await OpenPreparation();
            bar1.AddItem(preparation);
            var publication = new DevExpress.XtraBars.BarButtonItem(barManager1, Functions.TranslationManager.Translate("Công bố lương"));
            publication.ItemClick += async (s, e) => await OpenPublication();
            bar1.AddItem(publication);
            Functions.DesktopTypography.Apply(this, barManager1);
            EnsureDynamicControls();
            FormClosing += FrmBangLuong_FormClosing;
        }

        private static string T(string text) => Functions.TranslationManager.Translate(text);
        private static string PeriodText(int period) => $"{period % 100:00}/{period / 100}";

        private void EnsureDynamicControls()
        {
            var host = btnTinhLuongCong.Parent;
            if (host != null && _btnPendingEmployees == null)
            {
                _btnPendingEmployees = new SimpleButton
                {
                    Location = new Point(btnTinhLuongCong.Right + 12, btnTinhLuongCong.Top),
                    Size = new Size(215, btnTinhLuongCong.Height),
                    Visible = false,
                    Text = T("Nhân viên chưa tính: 0")
                };
                _btnPendingEmployees.Appearance.BackColor = Color.FromArgb(255, 243, 224);
                _btnPendingEmployees.Appearance.ForeColor = Color.FromArgb(168, 72, 0);
                _btnPendingEmployees.Appearance.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                _btnPendingEmployees.Appearance.Options.UseBackColor = true;
                _btnPendingEmployees.Appearance.Options.UseForeColor = true;
                _btnPendingEmployees.Appearance.Options.UseFont = true;
                _btnPendingEmployees.ToolTip = T("Mở danh sách nhân viên có hợp đồng nhưng chưa có phiếu lương để tính bổ sung hoặc loại trừ.");
                _btnPendingEmployees.Click += async (s, e) => await OpenPendingEmployees();
                host.Controls.Add(_btnPendingEmployees);
                _btnPendingEmployees.BringToFront();
            }

            if (_calcProgressPanel == null && splitContainer1?.Panel2 != null)
            {
                _calcProgressPanel = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 46,
                    Visible = false,
                    Padding = new Padding(10, 6, 10, 6),
                    BackColor = Color.FromArgb(236, 244, 254)
                };
                _calcProgressBar = new System.Windows.Forms.ProgressBar
                {
                    Dock = DockStyle.Left,
                    Width = 240,
                    Minimum = 0,
                    Maximum = 100
                };
                _calcProgressLabel = new LabelControl
                {
                    Dock = DockStyle.Fill,
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Padding = new Padding(12, 0, 12, 0)
                };
                _calcProgressLabel.Appearance.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                _calcProgressLabel.Appearance.Options.UseFont = true;
                _calcProgressLabel.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;

                _btnCancelCalc = new SimpleButton
                {
                    Text = T("Hủy tính lương"),
                    Dock = DockStyle.Right,
                    Width = 130
                };
                _btnCancelCalc.Click += (s, e) => CancelCalculation();

                _calcProgressPanel.Controls.Add(_calcProgressLabel);
                _calcProgressPanel.Controls.Add(_calcProgressBar);
                _calcProgressPanel.Controls.Add(_btnCancelCalc);
                splitContainer1.Panel2.Controls.Add(_calcProgressPanel);
                _calcProgressPanel.BringToFront();
            }
        }

        private void FrmBangLuong_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isCalculating)
            {
                if (_calcCts != null && !_calcCts.IsCancellationRequested) CancelCalculation();
                e.Cancel = true;
            }
        }

        private void CancelCalculation()
        {
            if (_calcCts == null || _calcCts.IsCancellationRequested) return;
            if (_btnCancelCalc != null) _btnCancelCalc.Enabled = false;
            if (_calcProgressLabel != null) _calcProgressLabel.Text = T("Đang hủy tính lương...");
            try { _calcCts.Cancel(); } catch (ObjectDisposedException) { }
        }

        private async void FrmBangLuong_Load(object sender, EventArgs e)
        {
            _bangluong = new BANGLUONG();
            _kycong = new KYCONG();
            ConfigureGrid();
            await LoadCombo();
            if (IsDisposed || Disposing) return;
            await LoadData();
            if (IsDisposed || Disposing) return;
            gvBangLuong.DoubleClick += gvBangLuong_DoubleClick;
        }

        private void ConfigureGrid()
        {
            gvBangLuong.OptionsView.ColumnAutoWidth = false;
            gvBangLuong.HorzScrollVisibility = DevExpress.XtraGrid.Views.Base.ScrollVisibility.Always;

            gvBangLuong.Appearance.HeaderPanel.Font = new Font("Tahoma", 8.25f, FontStyle.Bold);
            gvBangLuong.Appearance.HeaderPanel.Options.UseFont = true;
            gvBangLuong.Appearance.HeaderPanel.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            gvBangLuong.Appearance.HeaderPanel.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            gvBangLuong.Appearance.HeaderPanel.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            gvBangLuong.ColumnPanelRowHeight = 36;
            gvBangLuong.RowHeight = 26;

            var statusColumn = gvBangLuong.Columns.ColumnByFieldName("TRANG_THAI") ?? gvBangLuong.Columns.AddVisible("TRANG_THAI");
            statusColumn.Caption = T("Kết quả lương");
            statusColumn.VisibleIndex = 2; statusColumn.MinWidth = 140; statusColumn.Width = 150;
            gvBangLuong.CustomColumnDisplayText += (sender, args) =>
            {
                if (args.Column.FieldName != "TRANG_THAI") return;
                var status = Convert.ToString(args.Value);
                if (status == "CAN_TINH_LAI") args.DisplayText = T("Cần tính lại");
                else if (status == "CALCULATED") args.DisplayText = T("Đã tính");
                else if (status == "PUBLISHED") args.DisplayText = T("Đã công bố");
                else if (status == "LEGACY_READONLY") args.DisplayText = T("Lương lịch sử");
            };

            Functions.DesktopTypography.Grid(gvBangLuong);

            MANV.Fixed = DevExpress.XtraGrid.Columns.FixedStyle.Left;
            HOTEN.Fixed = DevExpress.XtraGrid.Columns.FixedStyle.Left;

            MANV.MaxWidth = 0;
            HOTEN.MaxWidth = 0;
            MANV.MinWidth = 80;
            HOTEN.MinWidth = 180;

            foreach (DevExpress.XtraGrid.Columns.GridColumn col in gvBangLuong.Columns)
            {
                if (col.DisplayFormat.FormatType == DevExpress.Utils.FormatType.Numeric)
                {
                    col.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
                }
            }

            gvBangLuong.OptionsView.ShowFooter = true;
            MANV.Summary.Clear();
            MANV.Summary.Add(DevExpress.Data.SummaryItemType.Count, "MANV", "Tổng: {0} NV");

            TONG_CONG.Summary.Clear();
            TONG_CONG.Summary.Add(DevExpress.Data.SummaryItemType.Sum, "TONG_CONG", "{0:n0}");

            TIEN_BHXH_TRICH.Summary.Clear();
            TIEN_BHXH_TRICH.Summary.Add(DevExpress.Data.SummaryItemType.Sum, "TIEN_BHXH_TRICH", "{0:n0}");

            THUE_TNCN.Summary.Clear();
            THUE_TNCN.Summary.Add(DevExpress.Data.SummaryItemType.Sum, "THUE_TNCN", "{0:n0}");

            THUC_LINH.Summary.Clear();
            THUC_LINH.Summary.Add(DevExpress.Data.SummaryItemType.Sum, "THUC_LINH", "{0:n0}");
        }

        private async Task LoadCombo()
        {
            try
            {
                cboKyCong.DataSource = await Functions.FormDataLoader.ReadAsync(this, () => _kycong.getList());
                cboKyCong.DisplayMember = "MAKYCONG";
                cboKyCong.ValueMember = "MAKYCONG";
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Functions.FormDataLoader.ShowLoadError(this, ex); }
        }

        private int? SelectedPeriod()
        {
            if (cboKyCong.SelectedValue != null && int.TryParse(cboKyCong.SelectedValue.ToString(), out int makycong)
                && PayrollReadinessService.IsValidPeriod(makycong))
                return makycong;
            return null;
        }

        private async Task LoadData()
        {
            try
            {
                var periodVal = SelectedPeriod();
                if (!periodVal.HasValue) return;
                int makycong = periodVal.Value;

                var kc = await Functions.FormDataLoader.ReadAsync(this, () => _kycong.getItem(makycong));
                bool isKhoa = kc != null && (kc.KHOA ?? 0) == 1;
                bool isPayrollFrozen = await Functions.FormDataLoader.ReadAsync(this, () => _kycong.IsPayrollFrozen(makycong));
                bool canEdit = UserSession.CanEdit("F_CC_BANGLUONG");
                bool canCalculate = !_isCalculating && canEdit && isKhoa && !isPayrollFrozen;
                btnTinhLuong.Enabled = canCalculate;
                btnTinhLuongCong.Enabled = canCalculate;
                ShowCalculateBlockReason(makycong, kc != null, canEdit, isKhoa, isPayrollFrozen);

                gcBangLuong.DataSource = await Functions.FormDataLoader.ReadAsync(this, () => _bangluong.getList(makycong));
                gvBangLuong.OptionsBehavior.Editable = false;

                gvBangLuong.BestFitColumns();
                MANV.Width = Math.Max(MANV.Width, 80);
                HOTEN.Width = Math.Max(HOTEN.Width, 180);
                MAKYCONG.Width = Math.Max(MAKYCONG.Width, 90);
                CONG_CHUAN.Width = Math.Max(CONG_CHUAN.Width, 100);
                CONG_THUCTE.Width = Math.Max(CONG_THUCTE.Width, 105);
                DAILY_RATE.Width = Math.Max(DAILY_RATE.Width, 110);
                LUONG_CONG_THUCTE.Width = Math.Max(LUONG_CONG_THUCTE.Width, 130);
                TIEN_TANGCA.Width = Math.Max(TIEN_TANGCA.Width, 105);
                TIEN_CHUYENCAN.Width = Math.Max(TIEN_CHUYENCAN.Width, 105);
                TIEN_AN_CA.Width = Math.Max(TIEN_AN_CA.Width, 100);
                KHOAN_CONG_KHAC.Width = Math.Max(KHOAN_CONG_KHAC.Width, 105);
                TONG_CONG.Width = Math.Max(TONG_CONG.Width, 135);
                LUONG_BHXH.Width = Math.Max(LUONG_BHXH.Width, 120);
                TIEN_BHXH.Width = Math.Max(TIEN_BHXH.Width, 100);
                TIEN_BHYT.Width = Math.Max(TIEN_BHYT.Width, 100);
                TIEN_BHTN.Width = Math.Max(TIEN_BHTN.Width, 100);
                TIEN_BHXH_TRICH.Width = Math.Max(TIEN_BHXH_TRICH.Width, 135);
                TIEN_CONG_DOAN.Width = Math.Max(TIEN_CONG_DOAN.Width, 105);
                TIEN_TAMUNG.Width = Math.Max(TIEN_TAMUNG.Width, 100);
                THUE_TNCN.Width = Math.Max(THUE_TNCN.Width, 105);
                KHOAN_TRU_KHAC.Width = Math.Max(KHOAN_TRU_KHAC.Width, 100);
                THUC_LINH.Width = Math.Max(THUC_LINH.Width, 140);

                // Tải số nhân viên chưa tính ở nền sau khi bảng lương hiển thị
                _ = RefreshPendingBadgeAsync(makycong);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Functions.FormDataLoader.ShowLoadError(this, ex); }
        }

        private async Task RefreshPendingBadgeAsync(int makycong)
        {
            int gen = ++_pendingGeneration;
            try
            {
                int count = await Functions.FormDataLoader.ReadAsync(this, () => new PayrollRunIssueService().CountPending(makycong));
                if (IsDisposed || Disposing || gen != _pendingGeneration) return;
                _currentPendingCount = count;
                if (_btnPendingEmployees != null)
                {
                    _btnPendingEmployees.Visible = count > 0;
                    _btnPendingEmployees.Text = T("Nhân viên chưa tính") + $": {count}";
                    _btnPendingEmployees.Enabled = !_isCalculating && UserSession.CanView("F_CC_BANGLUONG");
                }
                RepositionHeaderControls();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning($"[FrmBangLuong] Không đếm được NV chưa tính kỳ {makycong}: {ex.Message}");
                if (!IsDisposed && gen == _pendingGeneration && _btnPendingEmployees != null)
                {
                    _btnPendingEmployees.Visible = false;
                    RepositionHeaderControls();
                }
            }
        }

        private void RepositionHeaderControls()
        {
            var host = btnTinhLuongCong.Parent;
            if (host == null || _lblLyDoKhongTinh == null) return;
            int left = (_btnPendingEmployees != null && _btnPendingEmployees.Visible)
                ? _btnPendingEmployees.Right + 12
                : btnTinhLuongCong.Right + 12;
            _lblLyDoKhongTinh.Location = new Point(left, btnTinhLuongCong.Top - 4);
            _lblLyDoKhongTinh.Size = new Size(Math.Max(220, host.ClientSize.Width - left - 16), btnTinhLuongCong.Height + 8);
        }

        /// <summary>Nói rõ vì sao nút Tính lương bị mờ và cần làm gì, thay vì để nút mờ im lặng.</summary>
        private void ShowCalculateBlockReason(int makycong, bool periodExists, bool canEdit, bool isKhoa, bool isPayrollFrozen)
        {
            string ky = PeriodText(makycong);
            string reason =
                !periodExists ? $"Chưa có kỳ công {ky}. Mở Bảng công → Thêm kỳ." :
                !canEdit ? "Cần quyền Sửa chức năng Bảng lương (F_CC_BANGLUONG) để tính lương. Liên hệ quản trị viên." :
                isPayrollFrozen ? $"Lương kỳ {ky} đã công bố và khóa bất biến – không tính lại được. Dùng Điều chỉnh lương cho kỳ sau." :
                !isKhoa ? $"Kỳ {ky} chưa khóa sổ bảng công. Mở Bảng công → công bố công, xử lý bất thường → Khóa sổ, rồi quay lại tính lương." :
                null;
            if (_lblLyDoKhongTinh == null)
            {
                var host = btnTinhLuongCong.Parent;
                if (host == null) return;
                _lblLyDoKhongTinh = new LabelControl
                {
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };
                _lblLyDoKhongTinh.Appearance.ForeColor = Color.FromArgb(176, 72, 0);
                _lblLyDoKhongTinh.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
                _lblLyDoKhongTinh.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
                host.Controls.Add(_lblLyDoKhongTinh);
                _lblLyDoKhongTinh.BringToFront();
            }
            RepositionHeaderControls();
            _lblLyDoKhongTinh.Text = reason == null ? "" : T(reason);
            _lblLyDoKhongTinh.Visible = reason != null;
            btnTinhLuongCong.ToolTip = _lblLyDoKhongTinh.Text;
            btnTinhLuong.Hint = _lblLyDoKhongTinh.Text;
        }

        private async Task OpenPendingEmployees()
        {
            if (_isCalculating) return;
            var period = SelectedPeriod();
            if (!period.HasValue) return;
            if (!UserSession.CanView("F_CC_BANGLUONG")) return;
            try
            {
                using (var frm = new FrmPayrollPendingEmployees(period.Value))
                {
                    await Functions.ChildFormWindow.ShowAsync(this, frm);
                    if (!IsDisposed && frm.DataChanged) await LoadData();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Functions.FormDataLoader.ShowLoadError(this, error); }
        }

        private void btnTinhLuong_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            TinhLuong();
        }

        private void btnTinhLuongCong_Click(object sender, EventArgs e)
        {
            TinhLuong();
        }

        private async Task OpenPublication()
        {
            if (_isCalculating) return;
            var period = SelectedPeriod();
            if (!period.HasValue) return;
            try
            {
                using (var publication = new FrmPayrollPublication(period.Value))
                    await Functions.ChildFormWindow.ShowAsync(this, publication);
                if (!IsDisposed) await LoadData();
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Functions.FormDataLoader.ShowLoadError(this, error); }
        }

        private async Task OpenPreparation()
        {
            if (_isCalculating) return;
            try
            {
                if (!UserSession.CanView("F_CC_BANGLUONG")) return;
                var period = SelectedPeriod();
                if (!period.HasValue) return;
                using (var workflow = new FrmPayrollWorkflow(period.Value))
                {
                    await Functions.ChildFormWindow.ShowAsync(this, workflow);
                    if (workflow.CalculationRequested) TinhLuong(true);
                    else if (!IsDisposed) await LoadData();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Functions.FormDataLoader.ShowLoadError(this, error); }
        }

        private void SetCalculatingUi(bool calculating, string initialStatus = null)
        {
            _isCalculating = calculating;
            cboKyCong.Enabled = !calculating;
            btnTinhLuong.Enabled = !calculating;
            btnTinhLuongCong.Enabled = !calculating;
            if (_btnPendingEmployees != null) _btnPendingEmployees.Enabled = !calculating && _currentPendingCount > 0;
            if (_calcProgressPanel != null)
            {
                _calcProgressPanel.Visible = calculating;
                if (calculating)
                {
                    _calcProgressBar.Value = 0;
                    _calcProgressLabel.Text = initialStatus ?? T("Đang chuẩn bị tính lương...");
                    _btnCancelCalc.Enabled = true;
                }
            }
        }

        private async void TinhLuong(bool skipPreparation = false, List<decimal> onlyEmployees = null)
        {
            if (_isCalculating) return;
            if (!UserSession.IsLoggedIn)
            {
                XtraMessageBox.Show(T("Vui lòng đăng nhập để tính lương."), T("Thông báo"));
                return;
            }
            var periodVal = SelectedPeriod();
            if (!periodVal.HasValue)
            {
                XtraMessageBox.Show(T("Vui lòng chọn kỳ công hợp lệ!"), T("Thông báo"));
                return;
            }
            if (!UserSession.CanEdit("F_CC_BANGLUONG"))
            {
                XtraMessageBox.Show(T("Cần được cấp quyền sửa Bảng lương để thực hiện tính lương."), T("Phân quyền"));
                return;
            }

            int period = periodVal.Value;
            int actorId = (int)UserSession.CurrentUser.IDUSER;
            bool retryFull = false;
            List<decimal> retryEmployees = null;

            try
            {
                if (!skipPreparation && (onlyEmployees == null || onlyEmployees.Count == 0))
                {
                    using (var workflow = new FrmPayrollWorkflow(period))
                    {
                        await Functions.ChildFormWindow.ShowAsync(this, workflow);
                        if (!workflow.CalculationRequested)
                        {
                            if (!IsDisposed) await LoadData();
                            return;
                        }
                    }
                }

                if (onlyEmployees == null || onlyEmployees.Count == 0)
                {
                    var readiness = await Functions.FormDataLoader.ReadAsync(this, () => new PayrollReadinessService().Inspect(period));
                    if (!readiness.CanCalculate)
                    {
                        XtraMessageBox.Show(T("Dữ liệu đầu vào cấp kỳ chưa đủ hoặc vừa thay đổi. Mở Quy trình tính lương để xử lý các mục chặn kỳ."), T("Chưa đủ điều kiện tính lương"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        using (var workflow = new FrmPayrollWorkflow(period))
                            await Functions.ChildFormWindow.ShowAsync(this, workflow);
                        if (!IsDisposed) await LoadData();
                        return;
                    }
                }

                _calcCts?.Dispose();
                _calcCts = new CancellationTokenSource();
                var token = _calcCts.Token;

                bool isSupplementary = onlyEmployees != null && onlyEmployees.Count > 0;
                SetCalculatingUi(true, isSupplementary
                    ? T($"Đang chuẩn bị tính bổ sung cho {onlyEmployees.Count} nhân viên...")
                    : T($"Đang chuẩn bị tính lương kỳ {PeriodText(period)}..."));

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
                                if (IsDisposed || !_isCalculating) return;
                                _calcProgressBar.Value = percent;
                                _calcProgressLabel.Text = $"{text} ({percent}%)";
                                if (writing) _btnCancelCalc.Enabled = false;
                            }));
                        }
                        catch (InvalidOperationException) { }
                    }
                };

                PayrollRunResult result;
                try
                {
                    result = await Functions.FormDataLoader.ReadAsync(this, () => isSupplementary
                        ? new BANGLUONG().TinhBoSung(period, onlyEmployees, actorId, progress, token)
                        : new BANGLUONG().TinhLuongKyCong(period, actorId, progress, token));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    SetCalculatingUi(false);
                    if (!IsDisposed && !Disposing)
                    {
                        await LoadData();
                        XtraMessageBox.Show(this, T($"Đã hủy tính lương kỳ {PeriodText(period)}. Chưa ghi phiếu nào."), T("Đã hủy"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }

                SetCalculatingUi(false);
                if (IsDisposed || Disposing) return;
                await LoadData();
                if (IsDisposed || Disposing) return;

                if (result.Skipped.Count > 0 || result.Warnings.Count > 0)
                {
                    using (var dlg = new FrmPayrollRunResult(period, result))
                    {
                        await Functions.ChildFormWindow.ShowAsync(this, dlg);
                        if (dlg.RecalculateRequested)
                        {
                            if (dlg.RecalculateEmployees != null && dlg.RecalculateEmployees.Count > 0)
                                retryEmployees = dlg.RecalculateEmployees;
                            else
                                retryFull = true;
                        }
                    }
                    if (!IsDisposed) await LoadData();
                }
                else
                {
                    string doneText = isSupplementary
                        ? T($"Đã tính bổ sung kỳ {PeriodText(period)} cho {result.SUCCESS_COUNT} nhân viên (Lần tính #{result.RUN_ID:0}).")
                        : T($"Đã tính lương kỳ {PeriodText(period)} cho {result.SUCCESS_COUNT} nhân viên (Lần tính #{result.RUN_ID:0}). Mở Chi tiết lương để đối chiếu trước khi công bố.");
                    XtraMessageBox.Show(this, doneText, T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                SetCalculatingUi(false);
                if (!IsDisposed && !Disposing)
                {
                    var blocked = FrmPayrollRunResult.Find(error);
                    if (blocked != null)
                    {
                        using (var dlg = new FrmPayrollRunResult(period, blocked))
                        {
                            await Functions.ChildFormWindow.ShowAsync(this, dlg);
                            if (dlg.RecalculateRequested) retryFull = true;
                        }
                        if (!IsDisposed) await LoadData();
                    }
                    else if (error is BusinessException biz)
                    {
                        XtraMessageBox.Show(this, biz.Message, T("Lỗi tính lương"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else
                    {
                        string text = ErrorHelper.ResolveUserFriendlyMessage(error, "tính lương", out string _);
                        XtraMessageBox.Show(this, text, T("Lỗi tính lương"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
            finally
            {
                if (!IsDisposed) SetCalculatingUi(false);
                _calcCts?.Dispose();
                _calcCts = null;
            }

            if (IsDisposed || Disposing) return;
            if (retryEmployees != null && retryEmployees.Count > 0)
                TinhLuong(true, retryEmployees);
            else if (retryFull)
                TinhLuong(true);
        }

        private void btnIn_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (gvBangLuong.RowCount > 0)
            {
                gcBangLuong.ShowPrintPreview();
            }
            else
            {
                XtraMessageBox.Show(T("Không có dữ liệu để in!"), T("Cảnh báo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void btnDong_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            this.Close();
        }

        private async void cboKyCong_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (SelectedPeriod().HasValue)
            {
                await LoadData();
            }
        }

        private async void btnChiTiet_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            await OpenChiTietLuong();
        }

        private async void btnPhatSinh_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            try
            {
                using (var frm = new FrmPhatSinhLuong())
                {
                    await Functions.ChildFormWindow.ShowAsync(this, frm);
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Functions.FormDataLoader.ShowLoadError(this, ex); }
        }

        private async void gvBangLuong_DoubleClick(object sender, EventArgs e)
        {
            await OpenChiTietLuong();
        }

        private async Task OpenChiTietLuong()
        {
            try
            {
                var item = gvBangLuong.GetFocusedRow() as Bu.DTO.BANGLUONG_DTO;
                if (item != null)
                {
                    using (var frm = new FrmChiTietLuong(item))
                    {
                        await Functions.ChildFormWindow.ShowAsync(this, frm);
                    }
                }
                else
                {
                    XtraMessageBox.Show(T("Vui lòng chọn một nhân viên trong bảng lương để xem chi tiết!"), T("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Functions.FormDataLoader.ShowLoadError(this, ex); }
        }
    }
}
