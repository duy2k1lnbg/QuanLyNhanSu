using System.Threading.Tasks;
using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using DA;
using DevExpress.XtraEditors;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace QLyNSu.FORM_CHAMCONG
{
    public partial class FrmCauHinhLuong : DevExpress.XtraEditors.XtraForm
    {
        private bool _hasPolicySchema = false;

        private bool _isDirty = false;
        private bool _isProcessing = false;

        public FrmCauHinhLuong()
        {
            InitializeComponent();
            Functions.DesktopTypography.Apply(this, barManager1);
            var manage = new DevExpress.XtraBars.BarButtonItem(barManager1, Functions.TranslationManager.Translate("Chính sách và hồ sơ lương"));
            manage.ItemClick += async (s, e) => {
                try {
                    if (!UserSession.CanView("F_CC_BANGLUONG")) return;
                    using (var editor = new FrmPayrollDataEditor(DateTime.Today.Year * 100 + DateTime.Today.Month, "TB_CHINH_SACH_LUONG"))
                        await Functions.ChildFormWindow.ShowAsync(this, editor);
                    if (!IsDisposed) await LoadData();
                } catch (OperationCanceledException) { }
                catch (Exception error) { Functions.FormDataLoader.ShowLoadError(this, error); }
            };
            bar1.AddItem(manage);
            var verifyBtn = new DevExpress.XtraBars.BarButtonItem(barManager1, Functions.TranslationManager.Translate("Kiểm tra chính sách"));
            verifyBtn.ItemClick += async (s, e) => await VerifyPoliciesAndShowDialogAsync();
            bar1.AddItem(verifyBtn);
            Functions.DesktopTypography.Apply(this, barManager1);
            this.FormClosing += FrmCauHinhLuong_FormClosing;
        }

        private async Task OpenPolicyEditorAsync(string tableName)
        {
            if (!UserSession.CanView("F_CC_BANGLUONG")) return;
            using (var editor = new FrmPayrollDataEditor(DateTime.Today.Year * 100 + DateTime.Today.Month, tableName ?? "TB_CHINH_SACH_LUONG"))
                await Functions.ChildFormWindow.ShowAsync(this, editor);
            if (!IsDisposed) await LoadData();
        }

        private async Task VerifyPoliciesAndShowDialogAsync()
        {
            try
            {
                var issues = await Functions.FormDataLoader.ReadAsync(this, () => new PayrollPreparationDataService().InspectPolicyIntegrity());
                if (IsDisposed || Disposing) return;

                if (issues.Count == 0)
                {
                    XtraMessageBox.Show(
                        this,
                        Functions.TranslationManager.Translate("Toàn bộ chính sách lương, BHXH (đủ 4 vùng), công đoàn và biểu thuế tháng (đủ 5 bậc liên tục) hiện đều hợp lệ, không trùng khoảng hiệu lực."),
                        Functions.TranslationManager.Translate("Kiểm tra chính sách"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                string targetTable = null;
                using (var dlg = new XtraForm())
                {
                    dlg.Text = Functions.TranslationManager.Translate("Phát hiện lỗi cấu hình chính sách") + $" ({issues.Count})";
                    dlg.StartPosition = FormStartPosition.CenterParent;
                    dlg.Size = new Size(860, 440);
                    dlg.MinimumSize = new Size(720, 340);
                    dlg.Padding = new Padding(16);

                    var lbl = new LabelControl
                    {
                        Dock = DockStyle.Top,
                        AutoSizeMode = LabelAutoSizeMode.Vertical,
                        Padding = new Padding(4, 4, 4, 10),
                        Text = Functions.TranslationManager.Translate($"Phát hiện {issues.Count} lỗi cấu hình chính sách cần sửa trước khi tính lương:")
                    };
                    lbl.Appearance.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
                    lbl.Appearance.Options.UseFont = true;

                    var grid = new DevExpress.XtraGrid.GridControl { Dock = DockStyle.Fill };
                    var view = new DevExpress.XtraGrid.Views.Grid.GridView(grid);
                    grid.MainView = view;
                    view.OptionsBehavior.Editable = false;
                    view.OptionsView.ShowGroupPanel = false;
                    view.OptionsView.RowAutoHeight = true;
                    view.OptionsView.ColumnAutoWidth = true;
                    var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
                    grid.RepositoryItems.Add(memo);

                    var rows = issues.Select(i => new
                    {
                        MaLoi = i.Code,
                        ChiTiet = Functions.TranslationManager.Translate(i.Detail),
                        HuongDan = Functions.TranslationManager.Translate(i.ActionLabel),
                        TableName = i.Args != null && i.Args.TryGetValue("TABLE", out var tbl) ? Convert.ToString(tbl) : "TB_CHINH_SACH_LUONG"
                    }).ToList();
                    grid.DataSource = rows;
                    view.PopulateColumns();
                    if (view.Columns["MaLoi"] != null) { view.Columns["MaLoi"].Caption = Functions.TranslationManager.Translate("Mã lỗi"); view.Columns["MaLoi"].Width = 140; }
                    if (view.Columns["ChiTiet"] != null) { view.Columns["ChiTiet"].Caption = Functions.TranslationManager.Translate("Bản ghi & chi tiết lỗi"); view.Columns["ChiTiet"].Width = 360; view.Columns["ChiTiet"].ColumnEdit = memo; }
                    if (view.Columns["HuongDan"] != null) { view.Columns["HuongDan"].Caption = Functions.TranslationManager.Translate("Việc cần làm"); view.Columns["HuongDan"].Width = 300; view.Columns["HuongDan"].ColumnEdit = memo; }
                    if (view.Columns["TableName"] != null) view.Columns["TableName"].Visible = false;
                    Functions.DesktopTypography.Grid(view);

                    var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
                    var btnClose = new SimpleButton { Text = Functions.TranslationManager.Translate("Đóng"), Width = 96, Height = 34 };
                    btnClose.Click += (s, ev) => dlg.Close();

                    var btnFix = new SimpleButton { Text = Functions.TranslationManager.Translate("Mở trình chỉnh sửa chính sách"), Width = 225, Height = 34 };
                    btnFix.Click += (s, ev) =>
                    {
                        targetTable = Convert.ToString(view.GetFocusedRowCellValue("TableName")) ?? "TB_CHINH_SACH_LUONG";
                        dlg.Close();
                    };

                    footer.Controls.Add(btnClose);
                    footer.Controls.Add(btnFix);
                    dlg.Controls.Add(grid);
                    dlg.Controls.Add(lbl);
                    dlg.Controls.Add(footer);
                    Functions.DesktopTypography.Apply(dlg);
                    dlg.ShowDialog(this);
                }

                if (!string.IsNullOrWhiteSpace(targetTable))
                {
                    await OpenPolicyEditorAsync(targetTable);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                string lockMsg = PayrollValidationIssues.TryFormatOraclePolicyLockError(ex);
                string msg = lockMsg ?? ErrorHelper.ResolveUserFriendlyMessage(ex, "kiểm tra chính sách lương");
                XtraMessageBox.Show(this, Functions.TranslationManager.Translate(msg), Functions.TranslationManager.Translate("Lỗi kiểm tra chính sách"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private async void FrmCauHinhLuong_Load(object sender, EventArgs e)
        {
            await LoadData();
            if (IsDisposed || Disposing) return;
            gvKhoanLuong.CellValueChanged += (s, ev) => { _isDirty = true; };
            gvKhoanLuong.ShowingEditor += (s, ev) =>
            {
                var item = gvKhoanLuong.GetFocusedRow() as KhoanLuongConfigItem;
                if (item == null || gvKhoanLuong.FocusedColumn != colTenKhoan || string.IsNullOrEmpty(item.MaKhoan) || !item.MaKhoan.StartsWith("PC_"))
                {
                    ev.Cancel = true;
                }
            };
            gvChinhSach.DoubleClick += async (s, ev) =>
            {
                var row = gvChinhSach.GetFocusedRow() as ChinhSachConfigItem;
                if (row != null && !string.IsNullOrWhiteSpace(row.TargetTable))
                {
                    await OpenPolicyEditorAsync(row.TargetTable);
                }
            };
            Functions.TranslationManager.Translate(this);
        }

        private void FrmCauHinhLuong_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isDirty && this.DialogResult != DialogResult.OK)
            {
                var ask = XtraMessageBox.Show("Có thay đổi cấu hình chưa được lưu. Bạn có chắc chắn muốn đóng form không?", "Cảnh báo dữ liệu chưa lưu", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (ask != DialogResult.Yes)
                {
                    e.Cancel = true;
                }
            }
        }

        private async Task LoadData()
        {
            try
            {
            try
            {
                // 1. Khoản Lương & Phụ cấp
                var listKhoan = new List<KhoanLuongConfigItem>
                {
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "LUONG_CONG_VIEC",
                        TenKhoan = "Lương thỏa thuận theo hợp đồng",
                        Nhom = "Thu nhập",
                        CachTinh = "Theo ngày công thực tế",
                        DonVi = "đồng/tháng",
                        TinhBHXH = "Có",
                        TinhThue = "Có",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "TIEN_AN_CA",
                        TenKhoan = "Tiền ăn ca / Trợ cấp cơm trưa",
                        Nhom = "Thu nhập",
                        CachTinh = "Theo ngày công thực tế",
                        DonVi = "đồng/tháng",
                        TinhBHXH = "Không",
                        TinhThue = "Có (miễn trừ tối đa 730k)",
                        MienThue = 730000,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "TIEN_CHUYENCAN",
                        TenKhoan = "Tiền thưởng chuyên cần",
                        Nhom = "Thu nhập",
                        CachTinh = "Cố định tháng đủ công",
                        DonVi = "đồng/tháng",
                        TinhBHXH = "Không",
                        TinhThue = "Có",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "TIEN_TANGCA",
                        TenKhoan = "Tiền làm thêm giờ (Tăng ca OT)",
                        Nhom = "Thu nhập",
                        CachTinh = "Theo giờ OT thực tế x Hệ số",
                        DonVi = "đồng/giờ",
                        TinhBHXH = "Không",
                        TinhThue = "Miễn thuế phần chênh lệch",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "LUONG_CA_DEM",
                        TenKhoan = "Lương làm thêm ca đêm (+30%)",
                        Nhom = "Thu nhập",
                        CachTinh = "Theo công làm đêm x 130%",
                        DonVi = "đồng/ngày",
                        TinhBHXH = "Không",
                        TinhThue = "Có (Miễn thuế phần phụ cấp ca đêm)",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "BHXH_NLD",
                        TenKhoan = "Bảo hiểm Xã hội (8%)",
                        Nhom = "Khấu trừ",
                        CachTinh = "8% Lương căn cứ đóng BH",
                        DonVi = "%",
                        TinhBHXH = "Không",
                        TinhThue = "Giảm trừ tính thuế",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "BHYT_NLD",
                        TenKhoan = "Bảo hiểm Y tế (1.5%)",
                        Nhom = "Khấu trừ",
                        CachTinh = "1.5% Lương căn cứ đóng BH",
                        DonVi = "%",
                        TinhBHXH = "Không",
                        TinhThue = "Giảm trừ tính thuế",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "BHTN_NLD",
                        TenKhoan = "Bảo hiểm Thất nghiệp (1%)",
                        Nhom = "Khấu trừ",
                        CachTinh = "1% Lương căn cứ đóng BH",
                        DonVi = "%",
                        TinhBHXH = "Không",
                        TinhThue = "Giảm trừ tính thuế",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "DOAN_PHI_NLD",
                        TenKhoan = "Đoàn phí Công đoàn (1%)",
                        Nhom = "Khấu trừ",
                        CachTinh = "1% Lương căn cứ đóng BH",
                        DonVi = "%",
                        TinhBHXH = "Không",
                        TinhThue = "Không",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "THUE_TNCN",
                        TenKhoan = "Thuế thu nhập cá nhân",
                        Nhom = "Khấu trừ",
                        CachTinh = "Biểu lũy tiến từng phần",
                        DonVi = "đồng/kỳ",
                        TinhBHXH = "Không",
                        TinhThue = "Không",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    },
                    new KhoanLuongConfigItem
                    {
                        MaKhoan = "TIEN_TAMUNG",
                        TenKhoan = "Khấu trừ tạm ứng lương",
                        Nhom = "Khấu trừ",
                        CachTinh = "Theo phiếu tạm ứng đã duyệt",
                        DonVi = "đồng/lần",
                        TinhBHXH = "Không",
                        TinhThue = "Không",
                        MienThue = 0,
                        TrangThai = "Mặc định hệ thống (Chỉ đọc)"
                    }
                };

                // Bổ sung các phụ cấp từ TB_PHUCAP (Cho phép sửa tên khoản)
                using (var db = new MyEntities())
                {
                    var dbPcs = await Functions.FormDataLoader.ReadAsync(this, () => db.TB_PHUCAP.ToList());
                    foreach (var pc in dbPcs)
                    {
                        if (!listKhoan.Any(k => k.MaKhoan == "PC_" + pc.IDPC))
                        {
                            listKhoan.Add(new KhoanLuongConfigItem
                            {
                                MaKhoan = "PC_" + pc.IDPC,
                                TenKhoan = pc.TENPC,
                                Nhom = "Thu nhập",
                                CachTinh = "Cố định / Theo ngày công",
                                DonVi = "đồng",
                                TinhBHXH = "Theo quy chế hợp đồng",
                                TinhThue = "Có",
                                MienThue = 0,
                                TrangThai = "Đang áp dụng (Có thể sửa tên)"
                            });
                        }
                    }
                }

                gcKhoanLuong.DataSource = listKhoan;

                // Cấu hình GridView: chỉ cho sửa cột TenKhoan đối với các dòng phụ cấp
                colMaKhoan.OptionsColumn.AllowEdit = false;
                colNhom.OptionsColumn.AllowEdit = false;
                colCachTinh.OptionsColumn.AllowEdit = false;
                colDonVi.OptionsColumn.AllowEdit = false;
                colTinhBHXH.OptionsColumn.AllowEdit = false;
                colTinhThue.OptionsColumn.AllowEdit = false;
                colMienThue.OptionsColumn.AllowEdit = false;
                colTrangThai.OptionsColumn.AllowEdit = false;

                // 2. Quy Tắc Căn Cứ
                var listQuyTac = new List<QuyTacConfigItem>
                {
                    new QuyTacConfigItem
                    {
                        TenQuyTac = "Tăng ca ngày làm việc bình thường",
                        PhamVi = "Toàn công ty",
                        NoiDung = "Đơn giá giờ chuẩn x 150% (Hệ số: 1.5)",
                        HieuLuc = "Luật Lao động 2019"
                    },
                    new QuyTacConfigItem
                    {
                        TenQuyTac = "Tăng ca ngày nghỉ hằng tuần",
                        PhamVi = "Toàn công ty",
                        NoiDung = "Đơn giá giờ chuẩn x 200% (Hệ số: 2.0)",
                        HieuLuc = "Luật Lao động 2019"
                    },
                    new QuyTacConfigItem
                    {
                        TenQuyTac = "Tăng ca ngày lễ, tết, nghỉ có hưởng lương",
                        PhamVi = "Toàn công ty",
                        NoiDung = "Đơn giá giờ chuẩn x 300% (Hệ số: 3.0)",
                        HieuLuc = "Luật Lao động 2019"
                    },
                    new QuyTacConfigItem
                    {
                        TenQuyTac = "Làm việc vào ban đêm (22h - 06h)",
                        PhamVi = "Toàn công ty",
                        NoiDung = "Hệ số lương ca đêm 130% (tăng thêm ít nhất 30% lương ngày)",
                        HieuLuc = "Điều 98 Bộ luật Lao động"
                    },
                    new QuyTacConfigItem
                    {
                        TenQuyTac = "Miễn thuế TNCN đối với tiền ăn ca",
                        PhamVi = "Toàn công ty",
                        NoiDung = "Miễn thuế tối đa 730.000 đ/tháng/người (phần vượt tính thuế TNCN)",
                        HieuLuc = "Thông tư 26/2015/TT-BTC"
                    },
                    new QuyTacConfigItem
                    {
                        TenQuyTac = "Quy tắc không phạt tiền trừ lương",
                        PhamVi = "Toàn công ty",
                        NoiDung = "Nghiêm cấm dùng hình thức phạt tiền, cắt lương thay xử lý kỷ luật lao động",
                        HieuLuc = "Điều 127 Bộ luật Lao động"
                    },
                    new QuyTacConfigItem
                    {
                        TenQuyTac = "Loại trừ phụ cấp phúc lợi khỏi căn cứ BHXH",
                        PhamVi = "Toàn công ty",
                        NoiDung = "Tiền ăn giữa ca, hỗ trợ xăng xe, đi lại, chuyên cần không tính vào lương đóng BHXH",
                        HieuLuc = "Thông tư 59/2015/TT-BLĐTBXH"
                    }
                };
                gcQuyTac.DataSource = listQuyTac;
                gvQuyTac.OptionsBehavior.Editable = false; // Tham số quy tắc luật định chỉ đọc

                // 3. Chính Sách Lương & Tham Số Pháp Lý (dùng hàm kiểm tra dùng chung ở PayrollValidator)
                var inspections = Bu.CLASS_PAYROLL.PayrollValidator.InspectPolicyGroups(DateTime.Today);
                var listChinhSach = new List<ChinhSachConfigItem>();

                foreach (var insp in inspections)
                {
                    listChinhSach.Add(new ChinhSachConfigItem
                    {
                        TenChinhSach = insp.GroupName,
                        GiaTri = insp.Status == Bu.CLASS_PAYROLL.PolicyGroupStatus.Ready ? insp.ValueSummary : insp.StatusDisplay,
                        HieuLuc = insp.Status == Bu.CLASS_PAYROLL.PolicyGroupStatus.Ready ? (insp.EffectivePeriod ?? "Đang hiệu lực") : "Chưa áp dụng",
                        VanBan = insp.Status == Bu.CLASS_PAYROLL.PolicyGroupStatus.Ready ? (insp.LegalReference ?? "Quy chế công ty") : insp.ActionRequired,
                        TargetTable = insp.PrimaryTable
                    });
                }

                // Kiểm tra bổ sung: trùng khoảng hiệu lực, thiếu vùng BHXH, thiếu/hở 5 bậc thuế tháng
                try
                {
                    var integrityIssues = await Functions.FormDataLoader.ReadAsync(this, () => new PayrollPreparationDataService().InspectPolicyIntegrity());
                    foreach (var issue in integrityIssues)
                    {
                        string tbl = issue.Args != null && issue.Args.TryGetValue("TABLE", out var t) ? Convert.ToString(t) : "TB_CHINH_SACH_LUONG";
                        listChinhSach.Add(new ChinhSachConfigItem
                        {
                            TenChinhSach = "[Cảnh báo] " + (issue.Title ?? issue.Code),
                            GiaTri = issue.Detail,
                            HieuLuc = "Cần xử lý trước khi tính lương",
                            VanBan = issue.ActionLabel,
                            TargetTable = tbl
                        });
                    }
                }
                catch { }

                _hasPolicySchema = inspections.All(i => i.Status == Bu.CLASS_PAYROLL.PolicyGroupStatus.Ready);
                gcChinhSach.DataSource = listChinhSach;
                gvChinhSach.OptionsBehavior.Editable = false;
            }
            catch (Exception ex)
            {
                string msg = ErrorHelper.ResolveUserFriendlyMessage(ex, "Tải cấu hình lương");
                XtraMessageBox.Show(msg, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Functions.FormDataLoader.ShowLoadError(this, ex); }
        }

        private async void btnLuu_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (_isProcessing) return;

            gvKhoanLuong.PostEditor();
            gvKhoanLuong.UpdateCurrentRow();
            gvQuyTac.PostEditor();
            gvQuyTac.UpdateCurrentRow();
            gvChinhSach.PostEditor();
            gvChinhSach.UpdateCurrentRow();

            if (UserSession.CurrentUser == null || UserSession.CurrentUser.IDUSER <= 0)
            {
                XtraMessageBox.Show("Phiên làm việc đã hết hạn hoặc chưa đăng nhập. Vui lòng đăng nhập lại!", "Từ chối truy cập", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!UserSession.IsAdmin && !UserSession.CanEdit("F_CC_BANGLUONG"))
            {
                XtraMessageBox.Show("Bạn không có quyền chỉnh sửa cấu hình danh mục lương. Vui lòng liên hệ quản trị viên!", "Từ chối truy cập", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int userId = (int)UserSession.CurrentUser.IDUSER;

            var listKhoan = gcKhoanLuong.DataSource as List<KhoanLuongConfigItem>;
            if (listKhoan == null) return;

            // Xác định các khoản mục phụ cấp thực sự có thay đổi tên
            var changedItems = new List<(int IdPc, string OldName, string NewName)>();
            try
            {
                using (var db = new MyEntities())
                {
                    var dbPcs = db.TB_PHUCAP.ToList();
                    foreach (var pc in dbPcs)
                    {
                        var match = listKhoan.FirstOrDefault(k => k.MaKhoan == "PC_" + pc.IDPC);
                        if (match != null && !string.IsNullOrWhiteSpace(match.TenKhoan) && match.TenKhoan.Trim() != (pc.TENPC ?? "").Trim())
                        {
                            changedItems.Add(((int)pc.IDPC, pc.TENPC, match.TenKhoan.Trim()));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                string msg = ErrorHelper.ResolveUserFriendlyMessage(ex, "Kiểm tra thay đổi danh mục phụ cấp");
                XtraMessageBox.Show(msg, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (changedItems.Count == 0)
            {
                XtraMessageBox.Show("Không có thay đổi để lưu.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _isDirty = false;
                return;
            }

            _isProcessing = true;
            btnLuu.Enabled = false;

            try
            {
                var buPhuCap = new Bu.CLASS_CHAMCONG.PHUCAP();
                foreach (var item in changedItems)
                {
                    buPhuCap.UpdateCatalogItem(item.IdPc, item.NewName, userId);
                }

                // Cập nhật lại cache PolicyResolver nếu có
                try
                {
                    new Bu.CLASS_PAYROLL.PolicyResolver().RefreshCache();
                }
                catch { }

                _isDirty = false;

                // Thông báo rõ ràng nội dung các phụ cấp đã được cập nhật
                var changeLines = changedItems.Select(c => $"'{c.OldName}' -> '{c.NewName}'");
                string message = $"Đã cập nhật tên {changedItems.Count} phụ cấp lương thành công:\n- {string.Join("\n- ", changeLines)}";
                XtraMessageBox.Show(message, "Lưu thành công", MessageBoxButtons.OK, MessageBoxIcon.Information);

                // Sau commit thành công, thực hiện tải lại dữ liệu ở luồng riêng
                try
                {
                    await LoadData();
                    if (IsDisposed || Disposing) return;
                }
                catch (Exception reloadEx)
                {
                    string refId = "REF-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpper();
                    System.Diagnostics.Trace.TraceError($"[{refId}] LoadData reload failed after save: {reloadEx}");
                    XtraMessageBox.Show($"Dữ liệu đã được lưu thành công vào cơ sở dữ liệu, nhưng gặp lỗi khi làm mới hiển thị: {reloadEx.Message} (Mã đối chiếu: {refId}).", "Cảnh báo làm mới", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                // Giữ nguyên dữ liệu nhập trên lưới khi gặp lỗi lưu để người dùng không bị mất dữ liệu
                string lockMsg = PayrollValidationIssues.TryFormatOraclePolicyLockError(ex);
                string msg = lockMsg ?? ErrorHelper.ResolveUserFriendlyMessage(ex, "Lưu cấu hình danh mục lương");
                if (lockMsg != null)
                {
                    if (XtraMessageBox.Show(
                        this,
                        Functions.TranslationManager.Translate(msg) + "\n\n" + Functions.TranslationManager.Translate("Mở trình chỉnh sửa chính sách để tạo chính sách mới và đặt ngày hết hiệu lực cho bản cũ?"),
                        Functions.TranslationManager.Translate("Chính sách đã dùng tính lương"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning) == DialogResult.Yes)
                    {
                        await OpenPolicyEditorAsync("TB_CHINH_SACH_LUONG");
                    }
                }
                else
                {
                    XtraMessageBox.Show(this, Functions.TranslationManager.Translate(msg), Functions.TranslationManager.Translate("Lỗi lưu cấu hình"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                _isProcessing = false;
                btnLuu.Enabled = true;
            }
        }

        private async void btnLamMoi_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            await LoadData();
            if (IsDisposed || Disposing) return;
        }

        private void btnDong_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            this.Close();
        }

        private class KhoanLuongConfigItem
        {
            public string MaKhoan { get; set; }
            public string TenKhoan { get; set; }
            public string Nhom { get; set; }
            public string CachTinh { get; set; }
            public string DonVi { get; set; }
            public string TinhBHXH { get; set; }
            public string TinhThue { get; set; }
            public decimal MienThue { get; set; }
            public string TrangThai { get; set; }
        }

        private class QuyTacConfigItem
        {
            public string TenQuyTac { get; set; }
            public string PhamVi { get; set; }
            public string NoiDung { get; set; }
            public string HieuLuc { get; set; }
        }

        private class ChinhSachConfigItem
        {
            public string TenChinhSach { get; set; }
            public string GiaTri { get; set; }
            public string HieuLuc { get; set; }
            public string VanBan { get; set; }
            public string TargetTable { get; set; }
        }
    }
}
