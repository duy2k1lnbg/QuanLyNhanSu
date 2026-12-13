using Bu;
using Bu.CLASS_CHAMCONG;
using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using Bu.DTO;
using DA;
using DevExpress.XtraEditors;
using DevExpress.XtraReports.UI;
using QLyNSu.FORM_NHANSU;
using QLyNSu.Reports;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QLyNSu
{
    public partial class FrmHopDongLaoDong : DevExpress.XtraEditors.XtraForm
    {
        public FrmHopDongLaoDong()
        {
            InitializeComponent();
        }

        private HOPDONGLAODONG _hdld;
        private NHANVIEN _nhanvien;
        private PHUCAP _phucap;
        private Bu.CLASS_NHANSU.LOAIHOPDONG _loaiHopDong;
        public List<HOPDONG_DTO> _lstHD;
        public decimal? InitialManv { get; set; }
        public string InitialSoHd { get; set; }
        private bool _them;
        private string _SOHD;

        private async void FrmHopDongLaoDong_Load(object sender, EventArgs e)
        {
            if (!Functions.FormSecurity.CheckViewPermission(this, "F_NV_HOPDONG")) return;

            _hdld = new HOPDONGLAODONG();
            _nhanvien = new NHANVIEN();
            _phucap = new PHUCAP();
            _loaiHopDong = new Bu.CLASS_NHANSU.LOAIHOPDONG();
            _them = false;
            txtNoiDung.Properties.MaxLength = 4000;
            showHide(true);
            splitContainer1.Panel1Collapsed = true;

            searchMANV.EditValueChanged += searchMANV_EditValueChanged;

            await LoadInitialDataAsync();
            Functions.TranslationManager.Translate(this);
        }

        private void showHide(bool kt)
        {
            btnLuu.Enabled = !kt;
            btnHuy.Enabled = !kt;
            btnDong.Enabled = kt;
            gcDsHDLD.Enabled = kt;
            Functions.FormSecurity.ApplyButtons("F_NV_HOPDONG", btnThem, btnSua, btnXoa, btnIn, kt);

            dtNgayKetThuc.Enabled = !kt && cbThoiHan.Text != "Vô thời hạn";
            dtNgayBatDau.Enabled = !kt;
            dtNgayKy.Enabled = !kt;
            cbThoiHan.Enabled = !kt;
            cbLoaiHD.Enabled = !kt;
            spHeSoLuong.Enabled = !kt;
            spLuongThoaThuan.Enabled = !kt;
            spLanKy.Enabled = !kt;
            txtSoHD.Enabled = !kt;
            searchMANV.Enabled = !kt;
            txtNoiDung.Enabled = !kt;

            // Chế độ 13 loại phụ cấp
            spPC_NhaO.Enabled = !kt;
            spPC_DiLai.Enabled = !kt;
            spPC_GiaDinh.Enabled = !kt;
            spPC_NguoiPhuThuoc.Enabled = !kt;
            spPC_ChucVu.Enabled = !kt;
            spPC_ChungChi.Enabled = !kt;
            spPC_KyNang.Enabled = !kt;
            spPC_KhuVuc.Enabled = !kt;
            spPC_ChuyenCan.Enabled = !kt;
            spPC_ThamNien.Enabled = !kt;
            spPC_LamViecTaiNha.Enabled = !kt;
            spPC_DacBiet.Enabled = !kt;
            spPC_Khac.Enabled = !kt;
        }

        private void _reset()
        {
            txtSoHD.Text = string.Empty;
            dtNgayBatDau.Value = DateTime.Now;
            dtNgayKy.Value = DateTime.Now;
            dtNgayKetThuc.Value = DateTime.Now.AddYears(1);
            cbThoiHan.Text = "1 Năm";
            if (cbLoaiHD.Items.Count > 0) cbLoaiHD.SelectedIndex = 0;
            spLanKy.EditValue = 1;
            spHeSoLuong.EditValue = 1;
            spLuongThoaThuan.EditValue = 0;
            searchMANV.EditValue = null;
            txtNoiDung.Text = string.Empty;

            // Reset 13 loại phụ cấp
            spPC_NhaO.EditValue = 0;
            spPC_DiLai.EditValue = 0;
            spPC_GiaDinh.EditValue = 0;
            spPC_NguoiPhuThuoc.EditValue = 0;
            spPC_ChucVu.EditValue = 0;
            spPC_ChungChi.EditValue = 0;
            spPC_KyNang.EditValue = 0;
            spPC_KhuVuc.EditValue = 0;
            spPC_ChuyenCan.EditValue = 0;
            spPC_ThamNien.EditValue = 0;
            spPC_LamViecTaiNha.EditValue = 0;
            spPC_DacBiet.EditValue = 0;
            spPC_Khac.EditValue = 0;
            spPC_Tong.EditValue = 0;
        }

        private async Task LoadInitialDataAsync()
        {
            try
            {
                var taskHd = Task.Run(() => _hdld.getlistFull_DTO());
                var taskNv = Task.Run(() => _nhanvien.getList());
                var taskLhd = Task.Run(() => _loaiHopDong.getList());

                await Task.WhenAll(taskHd, taskNv, taskLhd);

                gcDsHDLD.DataSource = taskHd.Result;
                FormManager_Functions.CustomView_Colums(gvDsHDLD);

                searchMANV.Properties.DataSource = taskNv.Result;
                searchMANV.Properties.ValueMember = "MANV";
                searchMANV.Properties.DisplayMember = "HOTEN";

                cbLoaiHD.DataSource = taskLhd.Result;
                cbLoaiHD.DisplayMember = "TENLOAIHD";
                cbLoaiHD.ValueMember = "LOAIHD";

                await ApplyInitialFilterAndSelectionAsync();
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show(this, Functions.TranslationManager.Translate("Lỗi tải dữ liệu: ") + ex.Message, Functions.TranslationManager.Translate("Lỗi"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task ApplyInitialFilterAndSelectionAsync()
        {
            if (InitialManv.HasValue && InitialManv.Value > 0)
            {
                gvDsHDLD.ActiveFilterString = $"[MANV] = {InitialManv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
                searchMANV.EditValue = InitialManv.Value;
            }

            if (!string.IsNullOrWhiteSpace(InitialSoHd))
            {
                int handle = gvDsHDLD.LocateByValue("SOHD", InitialSoHd.Trim());
                if (handle < 0 && !string.IsNullOrEmpty(gvDsHDLD.ActiveFilterString))
                {
                    gvDsHDLD.ActiveFilterString = string.Empty;
                    handle = gvDsHDLD.LocateByValue("SOHD", InitialSoHd.Trim());
                }
                if (handle >= 0)
                {
                    gvDsHDLD.FocusedRowHandle = handle;
                    await LoadContractIntoEditorAsync(InitialSoHd.Trim());
                    return;
                }
            }

            if (InitialManv.HasValue && InitialManv.Value > 0 && gvDsHDLD.RowCount > 0)
            {
                gvDsHDLD.FocusedRowHandle = 0;
                var rowVal = gvDsHDLD.GetFocusedRowCellValue("SOHD");
                if (rowVal != null && !string.IsNullOrWhiteSpace(rowVal.ToString()))
                {
                    await LoadContractIntoEditorAsync(rowVal.ToString());
                }
            }
        }

        private async Task LoadDataAsync()
        {
            try
            {
                var list = await Task.Run(() => _hdld.getlistFull_DTO());
                gcDsHDLD.DataSource = list;
                FormManager_Functions.CustomView_Colums(gvDsHDLD);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Lỗi làm mới dữ liệu: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void searchMANV_EditValueChanged(object sender, EventArgs e)
        {
            if (searchMANV.EditValue != null && int.TryParse(searchMANV.EditValue.ToString(), out int manv))
            {
                await LoadPhuCapForNhanVienAsync(manv);
            }
        }

        private async Task LoadPhuCapForNhanVienAsync(int manv)
        {
            if (_phucap == null) _phucap = new PHUCAP();
            var dict = await Task.Run(() => _phucap.GetPhuCapByNhanVien(manv));

            if (dict != null)
            {
                spPC_NhaO.EditValue = dict.ContainsKey(1) ? dict[1] : 0;
                spPC_DiLai.EditValue = dict.ContainsKey(2) ? dict[2] : 0;
                spPC_GiaDinh.EditValue = dict.ContainsKey(3) ? dict[3] : 0;
                spPC_NguoiPhuThuoc.EditValue = dict.ContainsKey(4) ? dict[4] : 0;
                spPC_ChucVu.EditValue = dict.ContainsKey(5) ? dict[5] : 0;
                spPC_ChungChi.EditValue = dict.ContainsKey(6) ? dict[6] : 0;
                spPC_KyNang.EditValue = dict.ContainsKey(7) ? dict[7] : 0;
                spPC_KhuVuc.EditValue = dict.ContainsKey(8) ? dict[8] : 0;
                spPC_ChuyenCan.EditValue = dict.ContainsKey(9) ? dict[9] : 0;
                spPC_ThamNien.EditValue = dict.ContainsKey(10) ? dict[10] : 0;
                spPC_LamViecTaiNha.EditValue = dict.ContainsKey(11) ? dict[11] : 0;
                spPC_DacBiet.EditValue = dict.ContainsKey(12) ? dict[12] : 0;
                spPC_Khac.EditValue = dict.ContainsKey(13) ? dict[13] : 0;
            }

            CalculateTotalAllowance(null, null);
        }

        private void CalculateTotalAllowance(object sender, EventArgs e)
        {
            decimal total = Convert.ToDecimal(spPC_NhaO.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_DiLai.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_GiaDinh.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_NguoiPhuThuoc.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_ChucVu.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_ChungChi.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_KyNang.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_KhuVuc.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_ChuyenCan.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_ThamNien.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_LamViecTaiNha.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_DacBiet.EditValue ?? 0)
                          + Convert.ToDecimal(spPC_Khac.EditValue ?? 0);
            spPC_Tong.EditValue = total;
        }

        private string StripRtfIfNeeded(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (text.TrimStart().StartsWith("{\\rtf"))
            {
                try
                {
                    using (var rtb = new System.Windows.Forms.RichTextBox())
                    {
                        rtb.Rtf = text;
                        return rtb.Text;
                    }
                }
                catch
                {
                    return Regex.Replace(text, @"\\[a-zA-Z0-9]+ ?", "").Replace("{", "").Replace("}", "").Trim();
                }
            }
            return text;
        }

        private void btnThem_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!Functions.FormSecurity.AssertPermission("F_NV_HOPDONG", Bu.DTO.PermissionAction.Add)) return;
            _them = true;
            showHide(false);
            _reset();
            if (InitialManv.HasValue && InitialManv.Value > 0)
            {
                searchMANV.EditValue = InitialManv.Value;
            }
            splitContainer1.Panel1Collapsed = false;
        }

        private void btnSua_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!Functions.FormSecurity.AssertPermission("F_NV_HOPDONG", Bu.DTO.PermissionAction.Edit)) return;
            if (string.IsNullOrEmpty(_SOHD))
            {
                MessageBox.Show("Vui lòng chọn hợp đồng cần sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _them = false;
            showHide(false);
            splitContainer1.Panel1Collapsed = false;
            gcDsHDLD.Enabled = true;
        }

        private async void btnXoa_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!Functions.FormSecurity.AssertPermission("F_NV_HOPDONG", Bu.DTO.PermissionAction.Delete)) return;
            if (string.IsNullOrEmpty(_SOHD))
            {
                MessageBox.Show("Vui lòng chọn hợp đồng cần xóa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (MessageBox.Show("Bạn có chắc chắn muốn xóa hợp đồng: " + _SOHD + " không?", "Thông báo", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                string sohd = _SOHD;
                await Task.Run(() => _hdld.Delete(sohd, 1));
                await LoadDataAsync();
                splitContainer1.Panel1Collapsed = true;
            }
        }

        private async void btnLuu_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            await SaveDataAsync();
        }

        private void btnHuy_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            _them = false;
            showHide(true);
            splitContainer1.Panel1Collapsed = true;
        }

        private void btnDong_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            this.Close();
        }

        private async void btnIn_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!Functions.FormSecurity.AssertPermission("F_NV_HOPDONG", Bu.DTO.PermissionAction.Print)) return;
            if (string.IsNullOrEmpty(_SOHD))
            {
                MessageBox.Show("Vui lòng chọn hợp đồng để in.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string sohd = _SOHD;
            _lstHD = await Task.Run(() => _hdld.getItem_FULL(sohd));
            rptHopDongLaoDong rpt = new rptHopDongLaoDong(_lstHD);
            rpt.ShowRibbonPreview();
        }

        private async Task SaveDataAsync()
        {
            try
            {
                var permAction = _them ? Bu.DTO.PermissionAction.Add : Bu.DTO.PermissionAction.Edit;
                if (!Functions.FormSecurity.AssertPermission("F_NV_HOPDONG", permAction)) return;
                if (string.IsNullOrWhiteSpace(cbThoiHan.Text))
                {
                    ShowFieldValidationDialog(
                        Functions.TranslationManager.Translate("Chưa chọn thời hạn hợp đồng. Chọn Thời hạn hợp đồng trước khi lưu."),
                        cbThoiHan);
                    return;
                }

                if (searchMANV.EditValue == null || !int.TryParse(searchMANV.EditValue.ToString(), out int manv) || manv <= 0)
                {
                    ShowFieldValidationDialog(
                        Functions.TranslationManager.Translate("Chưa chọn nhân viên hợp lệ cho hợp đồng. Chọn Nhân viên trước khi lưu."),
                        searchMANV);
                    return;
                }

                string employeeName = searchMANV.Text;
                string previewSoHd = _them ? "(hợp đồng mới)" : (_SOHD ?? "");

                if (cbLoaiHD.SelectedValue == null || !decimal.TryParse(cbLoaiHD.SelectedValue.ToString(), out decimal loaiHd) || loaiHd <= 0)
                {
                    ShowFieldValidationDialog(
                        Functions.TranslationManager.Translate($"Hợp đồng {previewSoHd} của NV {manv} - {employeeName} chưa chọn Loại hợp đồng (bắt buộc để xác định BHXH và thuế TNCN)."),
                        cbLoaiHD);
                    return;
                }

                decimal luongThoaThuan = Convert.ToDecimal(spLuongThoaThuan.EditValue ?? 0);
                if (luongThoaThuan <= 0)
                {
                    ShowFieldValidationDialog(
                        Functions.TranslationManager.Translate($"Hợp đồng {previewSoHd} của NV {manv} - {employeeName} đang có Lương thỏa thuận = {luongThoaThuan:N0} đ (bắt buộc > 0). Nhập mức lương thỏa thuận > 0 trước khi lưu."),
                        spLuongThoaThuan);
                    return;
                }

                bool isVoThoiHan = cbThoiHan.Text.Trim().Equals("Vô thời hạn", StringComparison.OrdinalIgnoreCase);

                if (!isVoThoiHan)
                {
                    if (dtNgayBatDau.Value.Date > dtNgayKetThuc.Value.Date)
                    {
                        ShowFieldValidationDialog(
                            Functions.TranslationManager.Translate($"Hợp đồng {previewSoHd} của NV {manv} - {employeeName} có Ngày bắt đầu ({dtNgayBatDau.Value:dd/MM/yyyy}) lớn hơn Ngày kết thúc ({dtNgayKetThuc.Value:dd/MM/yyyy}). Sửa lại khoảng ngày hợp đồng."),
                            dtNgayKetThuc);
                        return;
                    }

                    if (dtNgayKy.Value.Date < dtNgayBatDau.Value.Date || dtNgayKy.Value.Date > dtNgayKetThuc.Value.Date)
                    {
                        ShowFieldValidationDialog(
                            Functions.TranslationManager.Translate($"Ngày ký ({dtNgayKy.Value:dd/MM/yyyy}) của hợp đồng {previewSoHd} (NV {manv} - {employeeName}) phải nằm trong khoảng {dtNgayBatDau.Value:dd/MM/yyyy} – {dtNgayKetThuc.Value:dd/MM/yyyy}."),
                            dtNgayKy);
                        return;
                    }
                }

                bool isThem = _them;
                string currentSoHD = _SOHD;
                DateTime ngayBatDau = dtNgayBatDau.Value;
                DateTime? ngayKetThuc = isVoThoiHan ? (DateTime?)null : dtNgayKetThuc.Value;
                DateTime ngayKy = dtNgayKy.Value;
                string thoiHan = cbThoiHan.Text;
                decimal heSoLuong = Convert.ToDecimal(spHeSoLuong.EditValue ?? 1);
                int lanKy = Convert.ToInt32(spLanKy.EditValue ?? 1);
                string rawNoiDung = txtNoiDung.Text ?? string.Empty;
                string noiDung = rawNoiDung.Length > 4000 ? rawNoiDung.Substring(0, 4000) : rawNoiDung;

                var allowances = new Dictionary<int, decimal>
                {
                    { 1, Convert.ToDecimal(spPC_NhaO.EditValue ?? 0) },
                    { 2, Convert.ToDecimal(spPC_DiLai.EditValue ?? 0) },
                    { 3, Convert.ToDecimal(spPC_GiaDinh.EditValue ?? 0) },
                    { 4, Convert.ToDecimal(spPC_NguoiPhuThuoc.EditValue ?? 0) },
                    { 5, Convert.ToDecimal(spPC_ChucVu.EditValue ?? 0) },
                    { 6, Convert.ToDecimal(spPC_ChungChi.EditValue ?? 0) },
                    { 7, Convert.ToDecimal(spPC_KyNang.EditValue ?? 0) },
                    { 8, Convert.ToDecimal(spPC_KhuVuc.EditValue ?? 0) },
                    { 9, Convert.ToDecimal(spPC_ChuyenCan.EditValue ?? 0) },
                    { 10, Convert.ToDecimal(spPC_ThamNien.EditValue ?? 0) },
                    { 11, Convert.ToDecimal(spPC_LamViecTaiNha.EditValue ?? 0) },
                    { 12, Convert.ToDecimal(spPC_DacBiet.EditValue ?? 0) },
                    { 13, Convert.ToDecimal(spPC_Khac.EditValue ?? 0) }
                };

                await Task.Run(() =>
                {
                    TB_HOPDONG hd;
                    if (isThem)
                    {
                        var maxSoHD = _hdld.MaxSoHopDong();
                        int so = 1;
                        if (!string.IsNullOrEmpty(maxSoHD) && maxSoHD.Length >= 5 && int.TryParse(maxSoHD.Substring(0, 5), out int parseSo))
                        {
                            so = parseSo + 1;
                        }

                        hd = new TB_HOPDONG();
                        hd.SOHD = so.ToString("00000") + @"/" + DateTime.Now.Year.ToString() + @"/HĐLĐ";
                        hd.CREATED_BY = 1;
                        hd.CREATED_DATE = DateTime.Now;
                    }
                    else
                    {
                        hd = _hdld.getItem(currentSoHD);
                        if (hd == null)
                        {
                            throw new Exception("Không tìm thấy hợp đồng: " + currentSoHD);
                        }
                        hd.UPDATE_BY = 1;
                        hd.UPDATE_DATE = DateTime.Now;
                    }

                    hd.MANV = manv;
                    hd.NGAYBATDAU = ngayBatDau;
                    hd.NGAYKETTHUC = ngayKetThuc;
                    hd.NGAYKY = ngayKy;
                    hd.THOIHAN = thoiHan;
                    hd.LOAIHD = loaiHd;
                    hd.HESOLUONG = heSoLuong;
                    hd.LUONG_THOA_THUAN = luongThoaThuan;
                    hd.LANKY = lanKy;
                    hd.NOIDUNG = noiDung;
                    hd.IDCTY = 1;

                    if (isThem)
                    {
                        _hdld.Add(hd);
                    }
                    else
                    {
                        _hdld.Update(hd);
                    }

                    _phucap.SavePhuCapHopDong(manv, allowances, 1, ngayBatDau, ngayKetThuc);
                });

                XtraMessageBox.Show(this, Functions.TranslationManager.Translate("Lưu hợp đồng và 13 loại phụ cấp thành công!"), Functions.TranslationManager.Translate("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Information);

                await LoadDataAsync();
                _them = false;
                showHide(true);
                splitContainer1.Panel1Collapsed = true;
            }
            catch (PayrollIssueException issueEx)
            {
                await HandleContractIssueAsync(issueEx.Issue);
            }
            catch (BusinessException be)
            {
                ShowFieldValidationDialog(Functions.TranslationManager.Translate(be.Message), null);
            }
            catch (Exception ex)
            {
                string msg = ErrorHelper.ResolveUserFriendlyMessage(ex, "lưu hợp đồng lao động");
                XtraMessageBox.Show(this, Functions.TranslationManager.Translate(msg), Functions.TranslationManager.Translate("Lỗi"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowFieldValidationDialog(string message, Control focusTarget)
        {
            using (var dlg = new XtraForm())
            {
                dlg.Text = Functions.TranslationManager.Translate("Không thể lưu hợp đồng");
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.Size = new Size(560, 210);
                dlg.Padding = new Padding(16);

                var lbl = new LabelControl
                {
                    Dock = DockStyle.Fill,
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Text = message
                };
                lbl.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

                var footer = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom,
                    Height = 44,
                    FlowDirection = FlowDirection.RightToLeft,
                    Padding = new Padding(0, 8, 0, 0)
                };

                var btnClose = new SimpleButton { Text = Functions.TranslationManager.Translate("Đóng"), Width = 96, Height = 32 };
                btnClose.Click += (s, e) => dlg.Close();
                footer.Controls.Add(btnClose);

                if (focusTarget != null)
                {
                    var btnGo = new SimpleButton { Text = Functions.TranslationManager.Translate("Đi tới trường cần sửa"), Width = 175, Height = 32 };
                    btnGo.Click += (s, e) => { dlg.DialogResult = DialogResult.Retry; dlg.Close(); };
                    footer.Controls.Add(btnGo);
                }

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(footer);
                Functions.DesktopTypography.Apply(dlg);

                if (dlg.ShowDialog(this) == DialogResult.Retry && focusTarget != null && focusTarget.CanFocus)
                {
                    focusTarget.Focus();
                }
            }
        }

        private async Task HandleContractIssueAsync(PayrollIssue issue)
        {
            if (issue == null) return;

            if (issue.Args != null && issue.Args.TryGetValue("CONFLICT_SOHD", out object conflictObj) && conflictObj != null)
            {
                string conflictSoHd = conflictObj.ToString();
                string text = Functions.TranslationManager.Translate(issue.Detail) + "\n\n" +
                              Functions.TranslationManager.Translate("Việc cần làm: ") + Functions.TranslationManager.Translate(issue.ActionLabel);

                bool openConflict = false;
                using (var dlg = new XtraForm())
                {
                    dlg.Text = Functions.TranslationManager.Translate("Hợp đồng chồng lấn thời gian hiệu lực");
                    dlg.StartPosition = FormStartPosition.CenterParent;
                    dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                    dlg.MaximizeBox = false;
                    dlg.MinimizeBox = false;
                    dlg.Size = new Size(640, 240);
                    dlg.Padding = new Padding(16);

                    var lbl = new LabelControl
                    {
                        Dock = DockStyle.Fill,
                        AutoSizeMode = LabelAutoSizeMode.None,
                        Text = text
                    };
                    lbl.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;

                    var footer = new FlowLayoutPanel
                    {
                        Dock = DockStyle.Bottom,
                        Height = 46,
                        FlowDirection = FlowDirection.RightToLeft,
                        Padding = new Padding(0, 8, 0, 0)
                    };

                    var btnStay = new SimpleButton { Text = Functions.TranslationManager.Translate("Quay lại sửa hợp đồng này"), Width = 195, Height = 34 };
                    btnStay.Click += (s, e) => dlg.Close();

                    var btnOpenConflict = new SimpleButton { Text = Functions.TranslationManager.Translate("Mở hợp đồng bị trùng") + $" ({conflictSoHd})", Width = 250, Height = 34 };
                    btnOpenConflict.Click += (s, e) => { openConflict = true; dlg.Close(); };

                    footer.Controls.Add(btnStay);
                    footer.Controls.Add(btnOpenConflict);
                    dlg.Controls.Add(lbl);
                    dlg.Controls.Add(footer);
                    Functions.DesktopTypography.Apply(dlg);
                    dlg.ShowDialog(this);
                }

                if (openConflict)
                {
                    int handle = gvDsHDLD.LocateByValue("SOHD", conflictSoHd);
                    if (handle >= 0)
                    {
                        gvDsHDLD.FocusedRowHandle = handle;
                        await LoadContractIntoEditorAsync(conflictSoHd);
                        _them = false;
                        showHide(false);
                        splitContainer1.Panel1Collapsed = false;
                        gcDsHDLD.Enabled = true;
                        if (dtNgayKetThuc.Enabled) dtNgayKetThuc.Focus();
                    }
                }
                return;
            }

            Control target = null;
            if (issue.Args != null && issue.Args.TryGetValue("FIELD", out object fieldObj))
            {
                string field = fieldObj?.ToString();
                if (field == "LOAIHD") target = cbLoaiHD;
                else if (field == "LUONG_THOA_THUAN") target = spLuongThoaThuan;
                else if (field == "NGAYKETTHUC") target = dtNgayKetThuc;
                else if (field == "NGAYBATDAU") target = dtNgayBatDau;
                else if (field == "MANV") target = searchMANV;
            }

            string msg = Functions.TranslationManager.Translate(issue.Detail) + "\n\n" +
                         Functions.TranslationManager.Translate("Việc cần làm: ") + Functions.TranslationManager.Translate(issue.ActionLabel);
            ShowFieldValidationDialog(msg, target);
        }

        private async void gvDsHDLD_Click(object sender, EventArgs e)
        {
            if (gvDsHDLD.RowCount > 0 && gvDsHDLD.FocusedRowHandle >= 0)
            {
                var rowVal = gvDsHDLD.GetFocusedRowCellValue("SOHD");
                if (rowVal == null) return;
                await LoadContractIntoEditorAsync(rowVal.ToString());
            }
        }

        private async Task LoadContractIntoEditorAsync(string sohd)
        {
            if (string.IsNullOrWhiteSpace(sohd)) return;
            _SOHD = sohd;
            var hd = await Task.Run(() => _hdld.getItem(sohd));
            if (IsDisposed || Disposing || hd == null) return;

            txtSoHD.Text = _SOHD;
            dtNgayBatDau.Value = hd.NGAYBATDAU ?? DateTime.Now;
            dtNgayKy.Value = hd.NGAYKY ?? DateTime.Now;
            cbThoiHan.Text = hd.THOIHAN ?? "1 Năm";

            bool isVoThoiHan = (hd.THOIHAN == "Vô thời hạn") || !hd.NGAYKETTHUC.HasValue;
            if (isVoThoiHan)
            {
                cbThoiHan.Text = "Vô thời hạn";
                dtNgayKetThuc.Enabled = false;
            }
            else
            {
                dtNgayKetThuc.Value = hd.NGAYKETTHUC.Value;
                dtNgayKetThuc.Enabled = true;
            }

            spHeSoLuong.EditValue = hd.HESOLUONG ?? 1;
            spLuongThoaThuan.EditValue = hd.LUONG_THOA_THUAN ?? 0;
            spLanKy.EditValue = hd.LANKY ?? 1;
            searchMANV.EditValue = hd.MANV;
            if (hd.LOAIHD.HasValue)
            {
                cbLoaiHD.SelectedValue = hd.LOAIHD.Value;
            }
            else
            {
                cbLoaiHD.SelectedIndex = -1;
            }
            txtNoiDung.Text = StripRtfIfNeeded(hd.NOIDUNG);

            if (hd.MANV.HasValue)
            {
                await LoadPhuCapForNhanVienAsync(Convert.ToInt32(hd.MANV.Value));
            }

            _lstHD = await Task.Run(() => _hdld.getItem_FULL(sohd));
        }

        private void cbThoiHan_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cbThoiHan.SelectedItem == null) return;
            string selected = cbThoiHan.SelectedItem.ToString();

            if (selected == "Vô thời hạn")
            {
                dtNgayKetThuc.Enabled = false;
                return;
            }

            dtNgayKetThuc.Enabled = true;
            DateTime startDate = dtNgayBatDau.Value;

            switch (selected)
            {
                case "3 Tháng":
                    dtNgayKetThuc.Value = startDate.AddMonths(3);
                    break;
                case "6 Tháng":
                    dtNgayKetThuc.Value = startDate.AddMonths(6);
                    break;
                case "9 Tháng":
                    dtNgayKetThuc.Value = startDate.AddMonths(9);
                    break;
                case "1 Năm":
                    dtNgayKetThuc.Value = startDate.AddYears(1);
                    break;
                case "2 Năm":
                    dtNgayKetThuc.Value = startDate.AddYears(2);
                    break;
                case "3 Năm":
                    dtNgayKetThuc.Value = startDate.AddYears(3);
                    break;
                case "4 Năm":
                    dtNgayKetThuc.Value = startDate.AddYears(4);
                    break;
                case "5 Năm":
                    dtNgayKetThuc.Value = startDate.AddYears(5);
                    break;
                case "6 Năm":
                    dtNgayKetThuc.Value = startDate.AddYears(6);
                    break;
            }
        }

        private void gvDsHDLD_CustomDrawCell(object sender, DevExpress.XtraGrid.Views.Base.RowCellCustomDrawEventArgs e)
        {
            if (e.Column.Name == "DEL_BY")
            {
                Image img;
                if (e.CellValue != null)
                {
                    img = Properties.Resources.del;
                }
                else
                {
                    img = Properties.Resources.no_del;
                }
                Rectangle rect = new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height);
                e.Graphics.DrawImage(img, rect);
                e.Handled = true;
            }
        }

        private async void btnPhuLuc_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            try
            {
            if (string.IsNullOrEmpty(_SOHD))
            {
                DevExpress.XtraEditors.XtraMessageBox.Show("Vui lòng chọn một hợp đồng lao động để lập phụ lục!", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var hd = await Task.Run(() => _hdld.getItem(_SOHD));
            if (IsDisposed || Disposing) return;
            if (hd == null)
            {
                DevExpress.XtraEditors.XtraMessageBox.Show("Không tìm thấy thông tin hợp đồng đã chọn!", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string tenNhanVien = searchMANV.Text;
            using (var frm = new FrmPhuLucHopDong(hd, tenNhanVien))
            {
                if (await Functions.ChildFormWindow.ShowAsync(this, frm) == DialogResult.OK)
                {
                    await LoadDataAsync();
                }
            }
        
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Functions.FormDataLoader.ShowLoadError(this, ex); }
        }
    }
}