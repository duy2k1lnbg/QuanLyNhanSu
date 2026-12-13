using Bu;
using Bu.CLASS_SYSTEM;
using DA;
using DevExpress.XtraEditors;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QLyNSu
{
    public partial class FrmCongTy : DevExpress.XtraEditors.XtraForm
    {
        private sealed class WageRegionOption
        {
            public int Value { get; set; }
            public string Label { get; set; }
            public override string ToString() => Functions.TranslationManager.Translate(Label);
        }

        private readonly LabelControl _lblVungLuong = new LabelControl();
        private readonly ComboBoxEdit _cboVungLuong = new ComboBoxEdit();
        private readonly DevExpress.XtraGrid.Columns.GridColumn _colVungLuong = new DevExpress.XtraGrid.Columns.GridColumn();

        public FrmCongTy()
        {
            InitializeComponent();
            InitializeWageRegionControls();
        }

        private void InitializeWageRegionControls()
        {
            _lblVungLuong.Appearance.Font = new Font("Times New Roman", 12F, FontStyle.Bold);
            _lblVungLuong.Appearance.Options.UseFont = true;
            _lblVungLuong.Location = new Point(44, 144);
            _lblVungLuong.Name = "lblVungLuong";
            _lblVungLuong.Text = "Vùng lương (*):";

            _cboVungLuong.Location = new Point(168, 141);
            _cboVungLuong.Name = "cboVungLuong";
            _cboVungLuong.Size = new Size(465, 30);
            _cboVungLuong.Properties.Appearance.Font = new Font("Times New Roman", 12F, FontStyle.Regular);
            _cboVungLuong.Properties.Appearance.Options.UseFont = true;
            _cboVungLuong.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
            _cboVungLuong.Properties.NullText = Functions.TranslationManager.Translate("-- Chọn vùng lương (I–IV) --");
            _cboVungLuong.Properties.Items.AddRange(new object[]
            {
                new WageRegionOption { Value = 1, Label = "Vùng I" },
                new WageRegionOption { Value = 2, Label = "Vùng II" },
                new WageRegionOption { Value = 3, Label = "Vùng III" },
                new WageRegionOption { Value = 4, Label = "Vùng IV" }
            });

            splitContainer1.Panel1.Controls.Add(_lblVungLuong);
            splitContainer1.Panel1.Controls.Add(_cboVungLuong);

            _colVungLuong.AppearanceHeader.Font = new Font("Tahoma", 7.8F, FontStyle.Bold);
            _colVungLuong.AppearanceHeader.Options.UseFont = true;
            _colVungLuong.Caption = "Vùng lương";
            _colVungLuong.FieldName = "VUNG_LUONG";
            _colVungLuong.Name = "VUNG_LUONG";
            _colVungLuong.Visible = true;
            _colVungLuong.VisibleIndex = 7;
            _colVungLuong.Width = 110;
            gvDsCT.Columns.Add(_colVungLuong);
            gvDsCT.CustomColumnDisplayText += gvDsCT_CustomColumnDisplayText;
        }

        private void gvDsCT_CustomColumnDisplayText(object sender, DevExpress.XtraGrid.Views.Base.CustomColumnDisplayTextEventArgs e)
        {
            if (e.Column != null && e.Column.FieldName == "VUNG_LUONG")
            {
                if (e.Value == null || e.Value == DBNull.Value)
                {
                    e.DisplayText = Functions.TranslationManager.Translate("(Chưa khai báo)");
                    return;
                }
                if (int.TryParse(e.Value.ToString(), out int region))
                {
                    e.DisplayText = Functions.TranslationManager.Translate(FormatWageRegion(region));
                }
            }
        }

        private static string FormatWageRegion(int region)
        {
            switch (region)
            {
                case 1: return "Vùng I";
                case 2: return "Vùng II";
                case 3: return "Vùng III";
                case 4: return "Vùng IV";
                default: return region.ToString();
            }
        }

        private int? GetSelectedWageRegion()
        {
            var opt = _cboVungLuong.SelectedItem as WageRegionOption;
            return opt?.Value;
        }

        private void SetSelectedWageRegion(int? region)
        {
            if (!region.HasValue)
            {
                _cboVungLuong.SelectedIndex = -1;
                return;
            }
            foreach (var item in _cboVungLuong.Properties.Items)
            {
                if (item is WageRegionOption opt && opt.Value == region.Value)
                {
                    _cboVungLuong.SelectedItem = opt;
                    return;
                }
            }
            _cboVungLuong.SelectedIndex = -1;
        }

        private CONGTY _congty;
        bool _them;
        int _IDCTY;

        private void showHide(bool kt)
        {
            btnLuu.Enabled = !kt;
            btnHuy.Enabled = !kt;
            btnDong.Enabled = kt;
            Functions.FormSecurity.ApplyButtons("F_DM_CONGTY", btnThem, btnSua, btnXoa, btnIn, kt);
            txtTen.Enabled = !kt;
            txtSDT.Enabled = !kt;
            txtEMAIL.Enabled = !kt;
            txtDC.Enabled = !kt;
            txtDaiDien.Enabled = !kt;
            txtMaSoThue.Enabled = !kt;
            _cboVungLuong.Enabled = !kt;
        }

        private async Task LoadData()
        {
            try
            {
                gcDsCT.DataSource = await Functions.FormDataLoader.ReadAsync(this, () => _congty.getList());
                FormManager_Functions.CustomView_Colums(gvDsCT);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Functions.FormDataLoader.ShowLoadError(this, ex); }
        }

        private void ShowValidationDialog(string message, Control target)
        {
            using (var dlg = new XtraForm())
            {
                dlg.Text = Functions.TranslationManager.Translate("Thiếu thông tin công ty");
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.Size = new Size(560, 200);
                dlg.Padding = new Padding(16);

                var lbl = new LabelControl
                {
                    Dock = DockStyle.Fill,
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Text = Functions.TranslationManager.Translate(message)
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

                if (target != null)
                {
                    var btnGo = new SimpleButton { Text = Functions.TranslationManager.Translate("Đi tới trường cần nhập"), Width = 180, Height = 32 };
                    btnGo.Click += (s, e) => { dlg.DialogResult = DialogResult.Retry; dlg.Close(); };
                    footer.Controls.Add(btnGo);
                }

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(footer);
                Functions.DesktopTypography.Apply(dlg);

                if (dlg.ShowDialog(this) == DialogResult.Retry && target != null && target.CanFocus)
                {
                    target.Focus();
                }
            }
        }

        private bool SaveData()
        {
            try
            {
                var permAction = _them ? Bu.DTO.PermissionAction.Add : Bu.DTO.PermissionAction.Edit;
                if (!Functions.FormSecurity.AssertPermission("F_DM_CONGTY", permAction)) return false;

                if (string.IsNullOrWhiteSpace(txtTen.Text))
                {
                    ShowValidationDialog("Chưa nhập tên công ty. Nhập Tên công ty tại màn hình Công ty trước khi lưu.", txtTen);
                    return false;
                }

                int? vungLuong = GetSelectedWageRegion();
                if (!vungLuong.HasValue)
                {
                    ShowValidationDialog($"Công ty '{txtTen.Text.Trim()}' chưa khai báo Vùng lương (bắt buộc chọn Vùng I, II, III hoặc IV).", _cboVungLuong);
                    return false;
                }

                if (_them)
                {
                    TB_CONGTY cty = new TB_CONGTY();
                    cty.TENCTY = !string.IsNullOrEmpty(txtTen.Text) ? txtTen.Text.Trim() : null;
                    cty.DIENTHOAICTY = !string.IsNullOrEmpty(txtSDT.Text) ? txtSDT.Text : null;
                    cty.EMAILCTY = !string.IsNullOrEmpty(txtEMAIL.Text) ? txtEMAIL.Text : null;
                    cty.DIACHICTY = !string.IsNullOrEmpty(txtDC.Text) ? txtDC.Text : null;
                    cty.DAIDIEN = !string.IsNullOrEmpty(txtDaiDien.Text) ? txtDaiDien.Text : null;
                    cty.MASOTHUECTY = !string.IsNullOrEmpty(txtMaSoThue.Text) ? txtMaSoThue.Text : null;
                    cty.VUNG_LUONG = vungLuong;
                    _congty.Add(cty);
                }
                else
                {
                    var cty = _congty.getItem(_IDCTY);
                    if (cty != null)
                    {
                        cty.TENCTY = !string.IsNullOrEmpty(txtTen.Text) ? txtTen.Text.Trim() : null;
                        cty.DIENTHOAICTY = !string.IsNullOrEmpty(txtSDT.Text) ? txtSDT.Text : null;
                        cty.EMAILCTY = !string.IsNullOrEmpty(txtEMAIL.Text) ? txtEMAIL.Text : null;
                        cty.DIACHICTY = !string.IsNullOrEmpty(txtDC.Text) ? txtDC.Text : null;
                        cty.DAIDIEN = !string.IsNullOrEmpty(txtDaiDien.Text) ? txtDaiDien.Text : null;
                        cty.MASOTHUECTY = !string.IsNullOrEmpty(txtMaSoThue.Text) ? txtMaSoThue.Text : null;
                        cty.VUNG_LUONG = vungLuong;
                        _congty.Update(cty);
                    }
                    else
                    {
                        throw new BusinessException("COMPANY_NOT_FOUND", $"Không tìm thấy công ty với ID: {_IDCTY}.");
                    }
                }
                return true;
            }
            catch (BusinessException be)
            {
                Control target = be.TargetField == "VUNG_LUONG" ? (Control)_cboVungLuong : be.TargetField == "TENCTY" ? (Control)txtTen : null;
                ShowValidationDialog(be.Message, target);
                return false;
            }
            catch (Exception ex)
            {
                string msg = ErrorHelper.ResolveUserFriendlyMessage(ex, "lưu thông tin công ty");
                XtraMessageBox.Show(this, Functions.TranslationManager.Translate(msg), Functions.TranslationManager.Translate("Lỗi"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private void btnThem_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!Functions.FormSecurity.AssertPermission("F_DM_CONGTY", Bu.DTO.PermissionAction.Add)) return;
            _them = true;
            showHide(false);
            txtTen.Text = string.Empty;
            txtSDT.Text = string.Empty;
            txtEMAIL.Text = string.Empty;
            txtDC.Text = string.Empty;
            txtMaSoThue.Text = string.Empty;
            txtDaiDien.Text = string.Empty;
            SetSelectedWageRegion(null);
        }

        private void btnSua_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!Functions.FormSecurity.AssertPermission("F_DM_CONGTY", Bu.DTO.PermissionAction.Edit)) return;
            _them = false;
            showHide(false);
        }

        private async void btnXoa_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!Functions.FormSecurity.AssertPermission("F_DM_CONGTY", Bu.DTO.PermissionAction.Delete)) return;
            if (_IDCTY <= 0)
            {
                XtraMessageBox.Show(this, Functions.TranslationManager.Translate("Vui lòng chọn một công ty để xóa."), Functions.TranslationManager.Translate("Thông báo"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (XtraMessageBox.Show(this, Functions.TranslationManager.Translate("Bạn có chắc là xoá công ty đang chọn không?"), Functions.TranslationManager.Translate("Thông báo"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                _congty.Delete(_IDCTY);
                await LoadData();
                if (IsDisposed || Disposing) return;
            }
        }

        private async void btnLuu_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!SaveData()) return;
            await LoadData();
            if (IsDisposed || Disposing) return;
            _them = false;
            showHide(true);
        }

        private void btnHuy_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            _them = false;
            showHide(true);
        }

        private void btnDong_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            this.Close();
        }

        private void btnIn_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!Functions.FormSecurity.AssertPermission("F_DM_CONGTY", Bu.DTO.PermissionAction.Print)) return;
        }

        private void gvDsCT_Click(object sender, EventArgs e)
        {
            if (gvDsCT.RowCount > 0 && gvDsCT.FocusedRowHandle >= 0)
            {
                _IDCTY = gvDsCT.GetFocusedRowCellValue("IDCTY") != null ?
                 int.Parse(gvDsCT.GetFocusedRowCellValue("IDCTY").ToString()) : 0;

                txtTen.Text = gvDsCT.GetFocusedRowCellValue("TENCTY") != null ?
                              gvDsCT.GetFocusedRowCellValue("TENCTY").ToString() : "";

                txtSDT.Text = gvDsCT.GetFocusedRowCellValue("DIENTHOAICTY") != null ?
                              gvDsCT.GetFocusedRowCellValue("DIENTHOAICTY").ToString() : "";

                txtEMAIL.Text = gvDsCT.GetFocusedRowCellValue("EMAILCTY") != null ?
                                gvDsCT.GetFocusedRowCellValue("EMAILCTY").ToString() : "";

                txtDC.Text = gvDsCT.GetFocusedRowCellValue("DIACHICTY") != null ?
                             gvDsCT.GetFocusedRowCellValue("DIACHICTY").ToString() : "";

                txtDaiDien.Text = gvDsCT.GetFocusedRowCellValue("DAIDIEN") != null ?
                                  gvDsCT.GetFocusedRowCellValue("DAIDIEN").ToString() : "";

                txtMaSoThue.Text = gvDsCT.GetFocusedRowCellValue("MASOTHUECTY") != null ?
                                   gvDsCT.GetFocusedRowCellValue("MASOTHUECTY").ToString() : "";

                object vungVal = gvDsCT.GetFocusedRowCellValue("VUNG_LUONG");
                if (vungVal != null && vungVal != DBNull.Value && int.TryParse(vungVal.ToString(), out int vung))
                    SetSelectedWageRegion(vung);
                else
                    SetSelectedWageRegion(null);
            }
        }

        private async void FrmCongTy_Load(object sender, EventArgs e)
        {
            if (!Functions.FormSecurity.CheckViewPermission(this, "F_DM_CONGTY")) return;
            _them = false;
            _congty = new CONGTY();
            showHide(true);
            await LoadData();
            if (IsDisposed || Disposing) return;
            Functions.TranslationManager.Translate(this);
        }
    }
}