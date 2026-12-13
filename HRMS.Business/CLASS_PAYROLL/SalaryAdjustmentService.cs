using Bu.CLASS_CHAMCONG;
using Bu.CLASS_SYSTEM;
using Bu.DTO;
using DA;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Bu.CLASS_PAYROLL
{
    public class SalaryAdjustmentItemDto
    {
        public string KhoanMuc { get; set; }
        public bool IsDeduction { get; set; }
        public decimal GiaTriCu { get; set; }
        public decimal GiaTriMoi { get; set; }
        public decimal ChenhLech => GiaTriMoi - GiaTriCu;
        public decimal AnhHuongThucLinh => IsDeduction ? -ChenhLech : ChenhLech;
        public string GhiChu { get; set; }
    }

    public class SalaryAdjustmentPreviewDto
    {
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public decimal MAKYCONG { get; set; }
        public int TargetPeriod { get; set; }
        public bool IsRetroToNextPeriod { get; set; }
        public decimal OldTongCong { get; set; }
        public decimal NewTongCong { get; set; }
        public decimal DeltaTongCong => NewTongCong - OldTongCong;
        public decimal OldTongKhauTru { get; set; }
        public decimal NewTongKhauTru { get; set; }
        public decimal DeltaTongKhauTru => NewTongKhauTru - OldTongKhauTru;
        public decimal OldThueTncn { get; set; }
        public decimal NewThueTncn { get; set; }
        public decimal DeltaThueTncn => NewThueTncn - OldThueTncn;
        public decimal OldThucLinh { get; set; }
        public decimal NewThucLinh { get; set; }
        public decimal DeltaThucLinh => NewThucLinh - OldThucLinh;
        public decimal GrossTaxableIncome { get; set; }
        public decimal TaxableAssessableIncome { get; set; }
        public decimal PersonalDeduction { get; set; }
        public decimal DependentDeduction { get; set; }
        public decimal InsuranceDeduction { get; set; }
        public string DataVersionToken { get; set; }
        public List<SalaryAdjustmentItemDto> Items { get; set; } = new List<SalaryAdjustmentItemDto>();
        public List<PayrollTaxTraceDto> TaxBracketTraces { get; set; } = new List<PayrollTaxTraceDto>();
    }

    public class SalaryAdjustmentResultDto
    {
        public bool Success { get; set; }
        public decimal IDBL { get; set; }
        public int TargetPeriod { get; set; }
        public int? SourcePeriod { get; set; }
        public bool IsRetroToNextPeriod { get; set; }
        public decimal NewThucLinh { get; set; }
        public decimal NewTongCong { get; set; }
        public string SoChungTu { get; set; }
        public string DataVersionToken { get; set; }
        public string Message { get; set; }
        public BANGLUONG_DTO UpdatedBangLuong { get; set; }
    }

    public class TaxSnapshotRow
    {
        public decimal TONG_THU_NHAP_CHIU_THUE { get; set; }
        public decimal GIAM_TRU_BAO_HIEM { get; set; }
        public decimal SO_NGUOI_PHU_THUOC { get; set; }
    }

    public class BangLuongCtRow
    {
        public decimal IDBLCT { get; set; }
        public decimal IDBL { get; set; }
        public string MA_KHOAN_MUC { get; set; }
        public string TEN_KHOAN_MUC { get; set; }
        public string NHOM_KHOAN_MUC { get; set; }
        public decimal? THANH_TIEN { get; set; }
        public decimal? DON_GIA { get; set; }
        public decimal? SO_LUONG { get; set; }
        public decimal? HE_SO { get; set; }
        public decimal? TINH_THUE_TNCN { get; set; }
        public decimal? SO_TIEN_CHIU_THUE { get; set; }
        public decimal? SO_TIEN_MIEN_THUE { get; set; }
    }

    public class PayrollStatusCheckRow
    {
        public string TRANG_THAI { get; set; }
        public string TRANGTHAI_CHITRA { get; set; }
    }

    /// <summary>
    /// Dịch vụ điều chỉnh lương (Phần 7):
    /// - Không còn sửa thẳng <c>TB_BANGLUONG</c> / <c>TB_BANGLUONG_CT</c> hay tự tính thuế theo đường riêng.
    /// - Xem trước chạy đúng <see cref="PayrollCalculator"/> trong bộ nhớ (không ghi DB).
    /// - Kỳ chưa công bố: ghi nhận khoản phát sinh đã duyệt vào <c>TB_KHENTHUONG_KYLUAT</c>, rồi tính bổ sung
    ///   qua <see cref="PayrollEngine"/> cho riêng nhân viên đó (tính lại cả kỳ không bao giờ mất điều chỉnh).
    /// - Kỳ đã công bố (bất biến V1_45): ghi nhận khoản truy lĩnh / truy thu vào KỲ SAU với cột <c>KY_GOC</c>.
    /// </summary>
    public class SalaryAdjustmentService
    {
        private readonly PayrollDataLoader _loader = new PayrollDataLoader();
        private readonly PayrollCalculator _calculator = new PayrollCalculator();

        public SalaryAdjustmentService(IPolicyResolver policyResolver = null)
        {
            // Giữ constructor tương thích với code gọi cũ.
        }

        public static int NextPeriod(int period)
        {
            int year = period / 100;
            int month = period % 100;
            if (month >= 12) return (year + 1) * 100 + 1;
            return year * 100 + (month + 1);
        }

        public static string ComputeDataVersionToken(TB_BANGLUONG bl)
        {
            if (bl == null) return string.Empty;
            return $"{bl.IDBL}_{bl.TONG_CONG ?? 0m}_{bl.THUC_LINH ?? 0m}_{bl.THUE_TNCN ?? 0m}_{bl.KHOAN_TRU_KHAC ?? 0m}_{bl.LUONG_CONG_THUCTE ?? 0m}_{bl.PHUCAP_CONG_THUCTE ?? 0m}_{bl.TIEN_TANGCA ?? 0m}_{bl.TIEN_AN_CA ?? 0m}_{bl.KHOAN_CONG_KHAC ?? 0m}";
        }

        /// <summary>
        /// Chuyển đổi danh sách chênh lệch từ form điều chỉnh sang các khoản phát sinh (thu nhập / khấu trừ).
        /// Hàm thuần để dễ kiểm thử đơn vị.
        /// </summary>
        public static List<RewardDisciplineInput> BuildOccurrenceInputs(
            IList<SalaryAdjustmentItemDto> items,
            string soChungTuPrefix,
            string lyDo,
            bool isRetro)
        {
            var result = new List<RewardDisciplineInput>();
            if (items == null) return result;

            int idx = 1;
            foreach (var it in items)
            {
                if (it == null || it.ChenhLech == 0m) continue;
                decimal deltaNet = it.AnhHuongThucLinh; // dương = cộng thêm cho NV, âm = trừ của NV
                if (deltaNet == 0m) continue;

                bool isEarning = deltaNet > 0m;
                decimal amount = Math.Abs(deltaNet);
                string loaiKhoan = isRetro
                    ? (isEarning ? DeductionClassifier.TypeTruyLinh : DeductionClassifier.TypeTruyThu)
                    : (isEarning ? DeductionClassifier.TypeKhenThuong : DeductionClassifier.TypeKhauTru);

                result.Add(new RewardDisciplineInput
                {
                    SOQUYETDINH = $"{soChungTuPrefix}-{idx:00}",
                    LOAI = isEarning ? 1m : 2m,
                    SOTIEN = amount,
                    LYDO = $"[Điều chỉnh {it.KhoanMuc}] {lyDo}".Trim(),
                    LOAI_KHOAN = loaiKhoan,
                    TINH_BHXH = 0,
                    TINH_THUE = isEarning ? 1 : 0
                });
                idx++;
            }
            return result;
        }

        /// <summary>
        /// Xem trước ảnh hưởng điều chỉnh bằng chính <see cref="PayrollCalculator"/> trong bộ nhớ (không ghi DB).
        /// </summary>
        public SalaryAdjustmentPreviewDto PreviewAdjustment(decimal idbl, List<SalaryAdjustmentItemDto> items)
        {
            if (idbl <= 0)
                throw new BusinessException("INVALID_ID", "Mã bảng lương không hợp lệ.");
            if (items == null || items.Count == 0)
                throw new BusinessException("EMPTY_ITEMS", "Danh sách khoản mục điều chỉnh không được để trống.");

            using (var db = new MyEntities())
            {
                var bl = db.TB_BANGLUONG.AsNoTracking().FirstOrDefault(x => x.IDBL == idbl);
                if (bl == null)
                    throw new BusinessException("NOT_FOUND", $"Không tìm thấy bảng lương mã {idbl}.");

                int period = (int)bl.MAKYCONG;
                bool isPublished = IsSlipOrPeriodPublished(db, bl);
                int targetPeriod = isPublished ? NextPeriod(period) : period;

                decimal oldTongCong = bl.TONG_CONG ?? 0m;
                decimal oldThue = bl.THUE_TNCN ?? 0m;
                decimal oldKhauTru = (bl.TIEN_BHXH_TRICH ?? 0m) + (bl.TIEN_CONG_DOAN ?? 0m)
                                   + (bl.TIEN_TAMUNG ?? 0m) + oldThue + (bl.KHOAN_TRU_KHAC ?? 0m);
                decimal oldThucLinh = bl.THUC_LINH ?? 0m;

                var periodData = _loader.Load(db, period, new[] { bl.MANV });
                var emp = periodData.Employees.FirstOrDefault(e => e.Manv == bl.MANV);
                if (emp == null || periodData.Policies?.SalaryPolicy == null || periodData.Policies?.TaxPolicy == null
                    || emp.SingleInsuranceProfile == null || emp.SingleUnionProfile == null || emp.SingleTaxProfile == null)
                {
                    throw new BusinessException("PREVIEW_DATA_INCOMPLETE",
                        $"Không đủ dữ liệu hồ sơ/chính sách của NV {bl.MANV:0} kỳ {period} để xem trước qua bộ tính lương chuẩn.");
                }

                // Chạy thử PayrollCalculator với các khoản phát sinh điều chỉnh gắn thêm trong bộ nhớ
                var syntheticOccurrences = BuildOccurrenceInputs(items, "PREVIEW", "Xem trước điều chỉnh", isPublished);
                foreach (var occ in syntheticOccurrences)
                    emp.RewardsAndDisciplines.Add(occ);

                var sim = _calculator.Calculate(emp, periodData.Policies, period);
                decimal newKhauTru = sim.InsuranceEmployee + sim.UnionEmployee + sim.TienTamUng + sim.TaxWithheld + sim.KhoanTruKhac;

                return new SalaryAdjustmentPreviewDto
                {
                    IDBL = bl.IDBL,
                    MANV = bl.MANV,
                    MAKYCONG = bl.MAKYCONG,
                    TargetPeriod = targetPeriod,
                    IsRetroToNextPeriod = isPublished,
                    OldTongCong = oldTongCong,
                    NewTongCong = sim.GrossEarnings,
                    OldTongKhauTru = oldKhauTru,
                    NewTongKhauTru = newKhauTru,
                    OldThueTncn = oldThue,
                    NewThueTncn = sim.TaxWithheld,
                    OldThucLinh = oldThucLinh,
                    NewThucLinh = sim.NetPay,
                    GrossTaxableIncome = sim.TaxTrace?.GrossTaxableIncome ?? sim.GrossEarnings,
                    TaxableAssessableIncome = sim.TaxTrace?.TaxableAssessableIncome ?? 0m,
                    PersonalDeduction = sim.TaxTrace?.PersonalDeduction ?? 0m,
                    DependentDeduction = sim.TaxTrace?.DependentDeduction ?? 0m,
                    InsuranceDeduction = sim.TaxTrace?.InsuranceDeduction ?? sim.InsuranceEmployee,
                    DataVersionToken = ComputeDataVersionToken(bl),
                    Items = items,
                    TaxBracketTraces = sim.TaxTraces ?? new List<PayrollTaxTraceDto>()
                };
            }
        }

        /// <summary>
        /// Ghi nhận điều chỉnh lương dưới dạng khoản phát sinh (Phần 7).
        /// Giữ nguyên chữ ký <c>ApplyAdjustment</c> để form <c>FrmDieuChinhLuong</c> tương thích trực tiếp.
        /// </summary>
        public SalaryAdjustmentResultDto ApplyAdjustment(
            decimal idbl,
            List<SalaryAdjustmentItemDto> items,
            string lyDo,
            string soChungTu,
            int userId,
            string expectedDataVersionToken = null)
        {
            if (UserSession.CurrentUser == null || UserSession.CurrentUser.IDUSER <= 0)
                throw new BusinessException("UNAUTHENTICATED", "Người dùng chưa đăng nhập hoặc phiên làm việc đã hết hạn.");

            int effectiveUserId = (int)UserSession.CurrentUser.IDUSER;
            string executedBy = UserSession.CurrentUser.USERNAME ?? ("USER#" + effectiveUserId);

            if (!UserSession.CanEdit("F_CC_BANGLUONG"))
                throw new BusinessException("PERMISSION_DENIED", "Bạn không có quyền thực hiện điều chỉnh bảng lương (F_CC_BANGLUONG).");

            if (string.IsNullOrWhiteSpace(lyDo))
                throw new BusinessException("VALIDATION_ERROR", "Vui lòng nhập lý do điều chỉnh lương bắt buộc.", "LyDo");

            if (string.IsNullOrWhiteSpace(expectedDataVersionToken))
                throw new BusinessException("VERSION_TOKEN_REQUIRED", "Mã kiểm soát phiên bản (DataVersionToken) là bắt buộc.");

            if (items == null || !items.Any(i => i != null && i.ChenhLech != 0m))
                throw new BusinessException("EMPTY_ITEMS", "Không có khoản mục nào thay đổi giá trị.");

            int sourcePeriod;
            decimal manv;
            bool isPublished;
            bool periodLocked;
            int targetPeriod;
            string actualSoChungTu;

            using (var db = new MyEntities())
            using (var tx = db.Database.BeginTransaction())
            {
                try
                {
                    var bl = db.TB_BANGLUONG.SqlQuery(
                        "SELECT * FROM TB_BANGLUONG WHERE IDBL = :p0 FOR UPDATE",
                        new OracleParameter("p0", idbl)).FirstOrDefault();

                    if (bl == null)
                        throw new BusinessException("NOT_FOUND", $"Không tìm thấy bảng lương mã {idbl}.");

                    string currentToken = ComputeDataVersionToken(bl);
                    if (!string.Equals(expectedDataVersionToken, currentToken, StringComparison.Ordinal))
                        throw new BusinessException("CONCURRENCY_CONFLICT", "Dữ liệu bảng lương đã thay đổi kể từ khi mở xem trước. Vui lòng tải lại.");

                    sourcePeriod = (int)bl.MAKYCONG;
                    manv = bl.MANV;
                    isPublished = IsSlipOrPeriodPublished(db, bl);
                    var kc = db.TB_KYCONG.AsNoTracking().FirstOrDefault(x => x.MAKYCONG == bl.MAKYCONG);
                    periodLocked = kc != null && (kc.KHOA ?? 0) == 1;
                    targetPeriod = isPublished ? NextPeriod(sourcePeriod) : sourcePeriod;

                    actualSoChungTu = string.IsNullOrWhiteSpace(soChungTu)
                        ? $"ADJ-{sourcePeriod}-{manv:0}-{DateTime.Now:yyyyMMddHHmmss}"
                        : soChungTu.Trim();

                    var occurrences = BuildOccurrenceInputs(items, actualSoChungTu, lyDo.Trim(), isPublished);
                    if (occurrences.Count == 0)
                        throw new BusinessException("EMPTY_ITEMS", "Không có khoản chênh lệch hợp lệ để tạo phát sinh.");

                    InsertApprovedOccurrences(db, manv, targetPeriod, isPublished ? (int?)sourcePeriod : null, occurrences, effectiveUserId);

                    // Ghi log kiểm toán
                    decimal logId = db.Database.SqlQuery<decimal>("SELECT NVL(MAX(ID_LOG), 0) + 1 FROM TB_SYS_LOG").FirstOrDefault();
                    string detail = Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        SourcePeriod = sourcePeriod,
                        TargetPeriod = targetPeriod,
                        IsRetro = isPublished,
                        SoChungTu = actualSoChungTu,
                        LyDo = lyDo.Trim(),
                        Occurrences = occurrences.Select(o => new { o.SOQUYETDINH, o.LOAI, o.LOAI_KHOAN, o.SOTIEN })
                    });
                    db.Database.ExecuteSqlCommand(@"
                        INSERT INTO TB_SYS_LOG (ID_LOG, IDUSER, THOIGIAN, TEN_BANG, ID_BAN_GHI, HANHDONG, DU_LIEU_MOI)
                        VALUES (:p0, :p1, SYSDATE, 'TB_KHENTHUONG_KYLUAT', :p2, :p3, :p4)",
                        new OracleParameter("p0", logId),
                        new OracleParameter("p1", (decimal)effectiveUserId),
                        new OracleParameter("p2", actualSoChungTu),
                        new OracleParameter("p3", isPublished ? "DIEU_CHINH_TRUY_KY_SAU" : "DIEU_CHINH_PHAT_SINH"),
                        new OracleParameter("p4", detail.Length > 3800 ? detail.Substring(0, 3800) : detail));

                    tx.Commit();
                }
                catch
                {
                    try { tx.Rollback(); } catch { }
                    throw;
                }
            }

            // Nếu kỳ CHƯA công bố và kỳ công đã khóa: tự chạy tính bổ sung cho riêng nhân viên này bằng PayrollEngine
            BANGLUONG_DTO updatedDto = null;
            decimal newThucLinh = 0m;
            decimal newTongCong = 0m;
            string newToken = null;

            if (!isPublished && periodLocked)
            {
                var engine = new PayrollEngine();
                engine.ExecutePayroll(sourcePeriod / 100, sourcePeriod % 100, executedBy, new[] { manv }, null, CancellationToken.None);

                using (var db = new MyEntities())
                {
                    var refreshed = db.TB_BANGLUONG.AsNoTracking().FirstOrDefault(x => x.MAKYCONG == sourcePeriod && x.MANV == manv);
                    if (refreshed != null)
                    {
                        newThucLinh = refreshed.THUC_LINH ?? 0m;
                        newTongCong = refreshed.TONG_CONG ?? 0m;
                        newToken = ComputeDataVersionToken(refreshed);
                        var blService = new BANGLUONG();
                        updatedDto = blService.getList(sourcePeriod).FirstOrDefault(x => x.MANV == manv);
                    }
                }
            }

            string msg = isPublished
                ? $"Kỳ {sourcePeriod} đã công bố bất biến. Đã tạo khoản truy lĩnh/truy thu ({actualSoChungTu}) sang kỳ {targetPeriod} (kỳ gốc {sourcePeriod})."
                : (periodLocked
                    ? $"Đã ghi nhận khoản phát sinh ({actualSoChungTu}) và tính lại bảng lương NV {manv:0} kỳ {sourcePeriod} qua bộ tính lương chuẩn."
                    : $"Đã ghi nhận khoản phát sinh ({actualSoChungTu}) vào kỳ {sourcePeriod}. Khóa sổ bảng công và tính lương để cập nhật phiếu.");

            return new SalaryAdjustmentResultDto
            {
                Success = true,
                IDBL = idbl,
                TargetPeriod = targetPeriod,
                SourcePeriod = isPublished ? (int?)sourcePeriod : null,
                IsRetroToNextPeriod = isPublished,
                NewThucLinh = newThucLinh,
                NewTongCong = newTongCong,
                SoChungTu = actualSoChungTu,
                DataVersionToken = newToken,
                Message = msg,
                UpdatedBangLuong = updatedDto
            };
        }

        private static bool IsSlipOrPeriodPublished(MyEntities db, TB_BANGLUONG bl)
        {
            var frozen = db.Database.SqlQuery<decimal>(
                "SELECT NVL(LUONG_CONGBO_LOCKED, 0) FROM TB_KYCONG WHERE MAKYCONG = :p0",
                new OracleParameter("p0", bl.MAKYCONG)).FirstOrDefault() == 1m;
            if (frozen) return true;

            var st = db.Database.SqlQuery<PayrollStatusCheckRow>(
                "SELECT NVL(TRANG_THAI, 'DRAFT') AS TRANG_THAI, NVL(TRANGTHAI_CHITRA, 'CHUA_CHI_TRA') AS TRANGTHAI_CHITRA FROM TB_BANGLUONG WHERE IDBL = :p0",
                new OracleParameter("p0", bl.IDBL)).FirstOrDefault();
            if (st == null) return false;

            string s = (st.TRANG_THAI ?? "").Trim().ToUpperInvariant();
            return s == "PUBLISHED" || s == "APPROVED" || s == "CONG_BO" || s == "DA_DUYET" || s == "PAID" || s == "DA_CHI_TRA"
                || string.Equals(st.TRANGTHAI_CHITRA, "DA_CHI_TRA", StringComparison.OrdinalIgnoreCase);
        }

        private static void InsertApprovedOccurrences(
            MyEntities db,
            decimal manv,
            int targetPeriod,
            int? sourcePeriod,
            List<RewardDisciplineInput> occurrences,
            int userId)
        {
            var cols = new HashSet<string>(
                db.Database.SqlQuery<string>("SELECT COLUMN_NAME FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_KHENTHUONG_KYLUAT'").ToList(),
                StringComparer.OrdinalIgnoreCase);

            bool hasTrangThai = cols.Contains("TRANG_THAI");
            bool hasLoaiKhoan = cols.Contains("LOAI_KHOAN");
            bool hasKyGoc = cols.Contains("KY_GOC");
            bool hasTaxBh = cols.Contains("TINH_BHXH") && cols.Contains("TINH_THUE");

            int targetYear = targetPeriod / 100;
            int targetMonth = targetPeriod % 100;
            DateTime targetDate = new DateTime(targetYear, targetMonth, 1);

            foreach (var occ in occurrences)
            {
                var colNames = new List<string> { "SOQUYETDINH", "MANV", "LOAI", "SOTIEN", "NOIDUNG", "LYDO", "NGAY", "THANG_APDUNG", "NAM_APDUNG", "CREATED_BY", "CREATED_DATE" };
                var valSlots = new List<string> { ":p0", ":p1", ":p2", ":p3", ":p4", ":p5", ":p6", ":p7", ":p8", ":p9", "SYSDATE" };
                var parms = new List<object>
                {
                    new OracleParameter("p0", occ.SOQUYETDINH),
                    new OracleParameter("p1", manv),
                    new OracleParameter("p2", occ.LOAI),
                    new OracleParameter("p3", occ.SOTIEN),
                    new OracleParameter("p4", occ.LYDO),
                    new OracleParameter("p5", occ.LYDO),
                    new OracleParameter("p6", targetDate),
                    new OracleParameter("p7", targetMonth),
                    new OracleParameter("p8", targetYear),
                    new OracleParameter("p9", (decimal)userId)
                };

                int nextIdx = 10;
                if (hasTrangThai)
                {
                    colNames.Add("TRANG_THAI");
                    valSlots.Add($":p{nextIdx}");
                    parms.Add(new OracleParameter($"p{nextIdx}", "APPROVED"));
                    nextIdx++;
                }
                if (hasLoaiKhoan)
                {
                    colNames.Add("LOAI_KHOAN");
                    valSlots.Add($":p{nextIdx}");
                    parms.Add(new OracleParameter($"p{nextIdx}", occ.LOAI_KHOAN ?? (occ.LOAI == 1 ? DeductionClassifier.TypeKhenThuong : DeductionClassifier.TypeKhauTru)));
                    nextIdx++;
                }
                if (hasKyGoc)
                {
                    colNames.Add("KY_GOC");
                    valSlots.Add($":p{nextIdx}");
                    parms.Add(new OracleParameter($"p{nextIdx}", sourcePeriod.HasValue ? (object)sourcePeriod.Value : DBNull.Value));
                    nextIdx++;
                }
                if (hasTaxBh)
                {
                    colNames.Add("TINH_BHXH");
                    valSlots.Add($":p{nextIdx}");
                    parms.Add(new OracleParameter($"p{nextIdx}", occ.TINH_BHXH ?? 0));
                    nextIdx++;
                    colNames.Add("TINH_THUE");
                    valSlots.Add($":p{nextIdx}");
                    parms.Add(new OracleParameter($"p{nextIdx}", occ.TINH_THUE ?? 1));
                    nextIdx++;
                }

                db.Database.ExecuteSqlCommand(
                    $"INSERT INTO TB_KHENTHUONG_KYLUAT ({string.Join(", ", colNames)}) VALUES ({string.Join(", ", valSlots)})",
                    parms.ToArray());

                if (!hasTrangThai)
                {
                    decimal logId = db.Database.SqlQuery<decimal>("SELECT NVL(MAX(ID_LOG), 0) + 1 FROM TB_SYS_LOG").FirstOrDefault();
                    db.Database.ExecuteSqlCommand(@"
                        INSERT INTO TB_SYS_LOG (ID_LOG, IDUSER, THOIGIAN, TEN_BANG, ID_BAN_GHI, HANHDONG, DU_LIEU_MOI)
                        VALUES (:p0, :p1, SYSDATE, 'TB_KHENTHUONG_KYLUAT', :p2, 'DUYET_PHATSINH', :p3)",
                        new OracleParameter("p0", logId),
                        new OracleParameter("p1", (decimal)userId),
                        new OracleParameter("p2", occ.SOQUYETDINH),
                        new OracleParameter("p3", occ.LYDO));
                }
            }
        }
    }
}
