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
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QLyNSu.FORM_CHAMCONG
{
    /// <summary>
    /// Bước tường minh "Sinh hồ sơ theo hợp đồng": xem trước danh sách hồ sơ BHXH / Công đoàn / Thuế
    /// sẽ tạo hoặc không tạo được, xác nhận số lượng, rồi sinh trong một giao dịch.
    /// </summary>
    public sealed class FrmPayrollProfileGeneration : XtraForm
    {
        public int Period { get; }
        public bool ProfilesCreated { get; private set; }
        public ProfileGenerationResult LastResult { get; private set; }

        private readonly IReadOnlyCollection<decimal> _onlyEmployees;
        private ProfileGenerationPreview _preview;
        private bool _busy;

        private readonly LabelControl _summary = new LabelControl { Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(8, 6, 8, 6) };
        private readonly LabelControl _defaultNote = new LabelControl { Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(8, 6, 8, 6) };
        private readonly XtraTabControl _tabs = new XtraTabControl { Dock = DockStyle.Fill };
        private readonly XtraTabPage _tabCreate = new XtraTabPage();
        private readonly XtraTabPage _tabReject = new XtraTabPage();
        private readonly GridControl _gridCreate = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _viewCreate;
        private readonly GridControl _gridReject = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _viewReject;

        private readonly SimpleButton _btnGenerate = new SimpleButton { Text = "Tạo hồ sơ", Width = 150, Height = 36, Enabled = false };
        private readonly SimpleButton _btnOpenCompany = new SimpleButton { Text = "Mở Công ty (khai báo vùng lương)", Width = 240, Height = 36, Visible = false };
        private readonly SimpleButton _btnRefresh = new SimpleButton { Text = "Kiểm tra lại", Width = 120, Height = 36 };
        private readonly SimpleButton _btnExport = new SimpleButton { Text = "Xuất Excel", Width = 115, Height = 36 };
        private readonly SimpleButton _btnClose = new SimpleButton { Text = "Đóng", Width = 96, Height = 36 };

        public sealed class PreviewRow
        {
            public string LoaiHoSo { get; set; }
            public string MaNV { get; set; }
            public string HoTen { get; set; }
            public string SoHd { get; set; }
            public DateTime HieuLucTu { get; set; }
            public string GiaTriSeTao { get; set; }
            public string CanhBao { get; set; }
            public string LyDoKhongTao { get; set; }
            public ProfileGenerationItem Item { get; set; }
        }

        private static string T(string text) => TranslationManager.Translate(text);

        public FrmPayrollProfileGeneration(int period, IReadOnlyCollection<decimal> manvs = null)
        {
            Period = period;
            _onlyEmployees = manvs != null && manvs.Count > 0 ? manvs.Distinct().ToList() : null;

            string periodText = $"{period % 100:00}/{period / 100}";
            Text = T("Sinh hồ sơ theo hợp đồng") + " – " + periodText +
                (_onlyEmployees != null ? $" ({_onlyEmployees.Count} NV)" : "");
            Font = new Font("Segoe UI", 9.5f);
            Size = new Size(1180, 720);
            MinimumSize = new Size(900, 560);
            StartPosition = FormStartPosition.CenterParent;
            Padding = new Padding(14);

            _summary.Appearance.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            _summary.Appearance.Options.UseFont = true;
            _summary.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            _summary.Text = T("Đang kiểm tra danh sách hồ sơ cần tạo...");

            _defaultNote.Appearance.BackColor = Color.FromArgb(235, 243, 253);
            _defaultNote.Appearance.ForeColor = Color.FromArgb(25, 65, 120);
            _defaultNote.Appearance.Options.UseBackColor = true;
            _defaultNote.Appearance.Options.UseForeColor = true;
            _defaultNote.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            _defaultNote.Text = T("Mặc định khi sinh: Đoàn viên = Không, Ủy quyền quyết toán = Không, Người phụ thuộc = 0, MST lấy từ CCCD; người lao động tự khai để thay thế.");

            _viewCreate = CreateView(_gridCreate);
            _viewReject = CreateView(_gridReject);
            _viewReject.FocusedRowChanged += (s, e) => SyncCompanyButton();

            _tabCreate.Text = T("Sẽ tạo");
            _tabCreate.Controls.Add(_gridCreate);
            _tabReject.Text = T("Không tạo được");
            _tabReject.Controls.Add(_gridReject);
            _tabs.TabPages.AddRange(new[] { _tabCreate, _tabReject });
            _tabs.SelectedPageChanged += (s, e) => SyncCompanyButton();

            _btnGenerate.Appearance.Font = new Font(Font, FontStyle.Bold);
            _btnGenerate.Appearance.Options.UseFont = true;
            _btnGenerate.Click += async (s, e) => await Guard(GenerateProfiles, "sinh hồ sơ theo hợp đồng");
            _btnOpenCompany.Click += async (s, e) => await Guard(OpenCompanyForm, "mở danh mục Công ty");
            _btnRefresh.Click += async (s, e) => await Guard(LoadPreview, "tải bản xem trước sinh hồ sơ");
            _btnExport.Click += (s, e) => ExportExcel();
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
            footer.Controls.Add(_btnExport);
            footer.Controls.Add(_btnRefresh);
            footer.Controls.Add(_btnOpenCompany);
            footer.Controls.Add(_btnGenerate);

            Controls.Add(_tabs);
            Controls.Add(_defaultNote);
            Controls.Add(_summary);
            Controls.Add(footer);

            Shown += async (s, e) => await Guard(LoadPreview, "tải bản xem trước sinh hồ sơ");
            FormClosing += (s, e) => { if (_busy) e.Cancel = true; };

            TranslationManager.Translate(this);
            DesktopTypography.Apply(this);
        }

        private static GridView CreateView(GridControl grid)
        {
            var view = new GridView(grid);
            grid.MainView = view;
            view.OptionsBehavior.Editable = false;
            view.OptionsView.ShowGroupPanel = false;
            view.OptionsView.ColumnAutoWidth = true;
            view.OptionsView.RowAutoHeight = true;
            view.OptionsView.ShowAutoFilterRow = true;
            view.OptionsSelection.EnableAppearanceFocusedCell = false;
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

        private async Task LoadPreview()
        {
            _preview = await FormDataLoader.ReadAsync(this, () =>
                new PayrollProfileGenerationService().Preview(Period, _onlyEmployees));

            int insCount = _preview.CountOf(PayrollProfileTypes.Insurance);
            int uniCount = _preview.CountOf(PayrollProfileTypes.Union);
            int taxCount = _preview.CountOf(PayrollProfileTypes.Tax);

            _summary.Text =
                $"{T("Bảo hiểm")}: {insCount}  ·  {T("Công đoàn")}: {uniCount}  ·  {T("Thuế TNCN")}: {taxCount}  ·  " +
                $"{T("Tổng sẽ tạo")}: {_preview.ToCreate.Count}  ·  {T("Không tạo được")}: {_preview.Rejected.Count}";

            _tabCreate.Text = $"{T("Sẽ tạo")} ({_preview.ToCreate.Count})";
            _tabReject.Text = $"{T("Không tạo được")} ({_preview.Rejected.Count})";

            BindCreateGrid(_preview.ToCreate);
            BindRejectGrid(_preview.Rejected);

            if (_preview.ToCreate.Count == 0 && _preview.Rejected.Count > 0)
                _tabs.SelectedTabPage = _tabReject;
            else
                _tabs.SelectedTabPage = _tabCreate;

            SyncButtons();
        }

        private void BindCreateGrid(List<ProfileGenerationItem> items)
        {
            var rows = items.Select(ToRow).ToList();
            _gridCreate.RepositoryItems.Clear();
            var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
            _gridCreate.RepositoryItems.Add(memo);

            _gridCreate.DataSource = rows;
            _viewCreate.PopulateColumns();
            foreach (DevExpress.XtraGrid.Columns.GridColumn c in _viewCreate.Columns) c.Visible = false;

            var colType = ConfigureCol(_viewCreate, "LoaiHoSo", "Loại hồ sơ", 120, null);
            colType.GroupIndex = 0;
            ConfigureCol(_viewCreate, "MaNV", "Mã NV", 75, null);
            ConfigureCol(_viewCreate, "HoTen", "Họ tên", 165, null);
            ConfigureCol(_viewCreate, "SoHd", "Số HĐ", 110, null);
            var colDate = ConfigureCol(_viewCreate, "HieuLucTu", "Hiệu lực từ", 95, null);
            colDate.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            colDate.DisplayFormat.FormatString = "dd/MM/yyyy";
            ConfigureCol(_viewCreate, "GiaTriSeTao", "Giá trị sẽ tạo", 340, memo);
            ConfigureCol(_viewCreate, "CanhBao", "Cảnh báo", 250, memo);

            _viewCreate.OptionsFind.AlwaysVisible = rows.Count > 20;
            _viewCreate.ExpandAllGroups();
            DesktopTypography.Grid(_viewCreate);
        }

        private void BindRejectGrid(List<ProfileGenerationItem> items)
        {
            var rows = items.Select(ToRow).ToList();
            _gridReject.RepositoryItems.Clear();
            var memo = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
            _gridReject.RepositoryItems.Add(memo);

            _gridReject.DataSource = rows;
            _viewReject.PopulateColumns();
            foreach (DevExpress.XtraGrid.Columns.GridColumn c in _viewReject.Columns) c.Visible = false;

            ConfigureCol(_viewReject, "MaNV", "Mã NV", 75, null);
            ConfigureCol(_viewReject, "HoTen", "Họ tên", 165, null);
            ConfigureCol(_viewReject, "SoHd", "Số HĐ", 110, null);
            ConfigureCol(_viewReject, "LoaiHoSo", "Loại hồ sơ", 115, null);
            var colDate = ConfigureCol(_viewReject, "HieuLucTu", "Hiệu lực từ", 95, null);
            colDate.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            colDate.DisplayFormat.FormatString = "dd/MM/yyyy";
            ConfigureCol(_viewReject, "LyDoKhongTao", "Lý do không tạo được", 460, memo);

            _viewReject.OptionsFind.AlwaysVisible = rows.Count > 20;
            DesktopTypography.Grid(_viewReject);
        }

        private static PreviewRow ToRow(ProfileGenerationItem item) => new PreviewRow
        {
            LoaiHoSo = ProfileTypeLabel(item.ProfileType),
            MaNV = item.Manv.ToString("0"),
            HoTen = item.HoTen ?? "",
            SoHd = item.SoHd ?? "",
            HieuLucTu = item.EffectiveFrom,
            GiaTriSeTao = item.Summary ?? "",
            CanhBao = item.Warning ?? "",
            LyDoKhongTao = item.RejectReason ?? "",
            Item = item
        };

        private static string ProfileTypeLabel(string type)
        {
            switch (type)
            {
                case PayrollProfileTypes.Insurance: return T("Hồ sơ bảo hiểm");
                case PayrollProfileTypes.Union: return T("Hồ sơ công đoàn");
                case PayrollProfileTypes.Tax: return T("Hồ sơ thuế TNCN");
                default: return type ?? "";
            }
        }

        private static DevExpress.XtraGrid.Columns.GridColumn ConfigureCol(
            GridView view, string field, string caption, int width, DevExpress.XtraEditors.Repository.RepositoryItem editor)
        {
            var c = view.Columns[field];
            if (c == null) return null;
            c.Visible = true;
            c.Caption = T(caption);
            c.Width = width;
            if (editor != null) c.ColumnEdit = editor;
            return c;
        }

        private void SyncButtons()
        {
            bool canAdd = UserSession.CanAdd("F_CC_BANGLUONG");
            _btnGenerate.Enabled = !_busy && canAdd && _preview != null && _preview.ToCreate.Count > 0;
            _btnGenerate.ToolTip = canAdd
                ? T("Tạo các hồ sơ trong danh sách Sẽ tạo trong một giao dịch.")
                : T("Cần quyền Thêm chức năng Bảng lương (F_CC_BANGLUONG) để sinh hồ sơ.");
            _btnRefresh.Enabled = !_busy;
            _btnExport.Enabled = !_busy && _preview != null && (_preview.ToCreate.Count > 0 || _preview.Rejected.Count > 0);
            _btnClose.Enabled = !_busy;
            SyncCompanyButton();
        }

        private void SyncCompanyButton()
        {
            bool hasRegionReject = _preview != null && _preview.Rejected.Any(IsRegionRejection);
            var focused = (_viewReject.GetFocusedRow() as PreviewRow)?.Item;
            bool showCompany = hasRegionReject && (_tabs.SelectedTabPage == _tabReject || (focused != null && IsRegionRejection(focused)));
            _btnOpenCompany.Visible = showCompany || hasRegionReject;
            _btnOpenCompany.Enabled = !_busy && hasRegionReject && UserSession.CanView("F_DM_CONGTY");
        }

        private static bool IsRegionRejection(ProfileGenerationItem item)
        {
            string reason = item?.RejectReason ?? "";
            return reason.IndexOf("vùng lương", StringComparison.OrdinalIgnoreCase) >= 0
                || reason.IndexOf("VUNG_LUONG", StringComparison.OrdinalIgnoreCase) >= 0
                || reason.IndexOf("Công ty", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private async Task GenerateProfiles()
        {
            if (_preview == null || _preview.ToCreate.Count == 0) return;
            if (!UserSession.CanAdd("F_CC_BANGLUONG"))
            {
                XtraMessageBox.Show(this, T("Cần quyền Thêm chức năng Bảng lương (F_CC_BANGLUONG) để sinh hồ sơ theo hợp đồng."), T("Phân quyền"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int ins = _preview.CountOf(PayrollProfileTypes.Insurance);
            int uni = _preview.CountOf(PayrollProfileTypes.Union);
            int tax = _preview.CountOf(PayrollProfileTypes.Tax);

            string confirmMsg =
                T("Xác nhận tạo hồ sơ theo hợp đồng trong một giao dịch:") + "\r\n\r\n" +
                $"• {T("Hồ sơ bảo hiểm")}: {ins}\r\n" +
                $"• {T("Hồ sơ công đoàn")}: {uni}\r\n" +
                $"• {T("Hồ sơ thuế TNCN")}: {tax}\r\n" +
                $"• {T("Tổng cộng sẽ tạo")}: {_preview.ToCreate.Count}\r\n" +
                (_preview.Rejected.Count > 0 ? $"• {T("Không tạo được (giữ nguyên)")}: {_preview.Rejected.Count}\r\n" : "") +
                "\r\n" + T("Mặc định: Đoàn viên = Không, Ủy quyền quyết toán = Không, Người phụ thuộc = 0, MST lấy từ CCCD.");

            if (XtraMessageBox.Show(this, confirmMsg, T("Xác nhận sinh hồ sơ"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            decimal actorId = UserSession.CurrentUser.IDUSER;
            var snapshot = _preview;
            var result = await FormDataLoader.ReadAsync(this, () =>
                new PayrollProfileGenerationService().Generate(snapshot, actorId));

            LastResult = result;
            if (result.Total > 0) ProfilesCreated = true;

            string doneMsg =
                $"{T("Đã tạo mới")}: {result.Total} {T("hồ sơ")} " +
                $"({T("Bảo hiểm")}: {result.InsuranceCreated}, {T("Công đoàn")}: {result.UnionCreated}, {T("Thuế")}: {result.TaxCreated})." +
                (result.SkippedAlreadyExists > 0
                    ? $"\r\n{T("Đã bỏ qua (đã tồn tại trước đó)")}: {result.SkippedAlreadyExists}."
                    : "");

            XtraMessageBox.Show(this, doneMsg, T("Kết quả sinh hồ sơ"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            await LoadPreview();
        }

        private async Task OpenCompanyForm()
        {
            if (!UserSession.CanView("F_DM_CONGTY"))
            {
                XtraMessageBox.Show(this, T("Cần quyền xem Công ty (F_DM_CONGTY) để khai báo vùng lương."), T("Phân quyền"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            using (var frm = new QLyNSu.FrmCongTy())
                await ChildFormWindow.ShowAsync(this, frm);
            if (!IsDisposed) await LoadPreview();
        }

        private void ExportExcel()
        {
            var grid = _tabs.SelectedTabPage == _tabReject ? _gridReject : _gridCreate;
            string prefix = _tabs.SelectedTabPage == _tabReject ? "HoSoKhongTaoDuoc" : "HoSoSeTao";
            using (var dialog = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"{prefix}_{Period}.xlsx" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                grid.ExportToXlsx(dialog.FileName);
                XtraMessageBox.Show(this, T("Đã xuất danh sách ra") + " " + dialog.FileName, T("Thông báo"));
            }
        }
    }
}

