using DA;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Bu.CLASS_PAYROLL
{
    /// <summary>
    /// Bộ nạp dữ liệu theo lô cho cả kỳ tính lương (Phần 4).
    /// Chạy số lượng truy vấn cố định (~16 truy vấn cấp kỳ, hoặc chia cụm 1.000 MANV khi tính bổ sung),
    /// thay thế hoàn toàn vòng lặp N+1 của <c>LoadEmployeePayrollInput</c> và <c>EmployeeProfileResolver</c>.
    /// Một nguồn công duy nhất: <c>TB_BANGCONG_CHITIET</c> đã công bố (bỏ đọc <c>TB_KYCONGCHITIET</c>).
    /// </summary>
    public sealed class PayrollDataLoader
    {
        private const int MaxInChunk = 1000;

        private sealed class SchemaCapabilities
        {
            public bool HasKtklTrangThai { get; set; }
            public bool HasKtklLoaiKhoan { get; set; }
            public bool HasKtklTaxBhFlags { get; set; }
            public bool HasPhuCapClassification { get; set; }
            public bool HasSalaryPolicyV53 { get; set; }
            public bool HasInsurancePolicyV53 { get; set; }
            public bool HasTaxPolicyV53 { get; set; }
            public bool HasTaxProfileV53 { get; set; }
            public bool HasProfileDataOrigin { get; set; }
        }

        private sealed class PeriodHeaderRow
        {
            public decimal MAKYCONG { get; set; }
            public decimal? KHOA { get; set; }
            public decimal? LUONG_CONGBO_LOCKED { get; set; }
            public decimal INPUT_REV { get; set; }
            public decimal PUBLISH_REV { get; set; }
            public decimal PUBLISHED_SLIPS { get; set; }
            public decimal TOTAL_ATT_DAYS { get; set; }
            public decimal UNPUBLISHED_DAYS { get; set; }
            public decimal ANOMALY_DAYS { get; set; }
            public decimal OT_SLICE_COUNT { get; set; }
        }

        private sealed class EmployeeBaseRow
        {
            public decimal MANV { get; set; }
            public string HOTEN { get; set; }
            public decimal? IDPB { get; set; }
            public decimal? IDCV { get; set; }
            public string SOHD { get; set; }
            public DateTime NGAYBATDAU { get; set; }
            public DateTime? NGAYKETTHUC { get; set; }
            public decimal? LUONG_THOA_THUAN { get; set; }
            public decimal? LOAIHD { get; set; }
        }

        private sealed class AllowanceBatchRow
        {
            public decimal MANV { get; set; }
            public decimal IDPC { get; set; }
            public string TENPC { get; set; }
            public decimal SOTIEN { get; set; }
            public string CACH_TINH { get; set; }
            public DateTime? TU_NGAY { get; set; }
            public DateTime? DEN_NGAY { get; set; }
            public string NHOM { get; set; }
            public int? PC_TINH_BHXH { get; set; }
            public int? PC_TINH_THUE { get; set; }
            public decimal? MUC_MIEN_THUE_THANG { get; set; }
        }

        private sealed class AdvanceBatchRow
        {
            public decimal MANV { get; set; }
            public decimal IDUL { get; set; }
            public decimal? SOTIENUNG { get; set; }
        }

        private sealed class KtklBatchRow
        {
            public decimal MANV { get; set; }
            public string SOQUYETDINH { get; set; }
            public decimal LOAI { get; set; }
            public decimal SOTIEN { get; set; }
            public string LYDO { get; set; }
            public string LOAI_KHOAN { get; set; }
            public int? TINH_BHXH { get; set; }
            public int? TINH_THUE { get; set; }
        }

        private sealed class YtdOtBatchRow
        {
            public decimal MANV { get; set; }
            public decimal? PRIOR_HOURS { get; set; }
        }

        private sealed class ScheduleWorkDaysRow
        {
            public decimal MANV { get; set; }
            public int WORK_DAYS { get; set; }
        }

        private sealed class UnpaidLeaveDaysRow
        {
            public decimal MANV { get; set; }
            public decimal UNPAID_DAYS { get; set; }
        }

        private sealed class TabColRow
        {
            public string TABLE_NAME { get; set; }
            public string COLUMN_NAME { get; set; }
        }

        public PayrollPeriodData Load(int period, IReadOnlyCollection<decimal> onlyEmployees = null)
        {
            using (var db = new MyEntities())
            {
                return Load(db, period, onlyEmployees);
            }
        }

        public PayrollPeriodData Load(MyEntities db, int period, IReadOnlyCollection<decimal> onlyEmployees = null)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            var data = new PayrollPeriodData
            {
                OnlyEmployees = onlyEmployees
            };

            if (!PayrollReadinessService.IsValidPeriod(period))
            {
                data.Header = new PayrollPeriodHeader { Period = period, Exists = false };
                return data;
            }

            int year = period / 100;
            int month = period % 100;
            DateTime periodStart = new DateTime(year, month, 1);
            DateTime periodEnd = periodStart.AddMonths(1).AddDays(-1);
            data.Header = new PayrollPeriodHeader
            {
                Period = period,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd
            };

            // 0. Đọc metadata cột mở rộng một lần duy nhất (tương thích schema trước và sau V1_51/V1_52/V1_53)
            var caps = DetectSchemaCapabilities(db, data);

            // 1. Kỳ công, revision, khóa, công bố, số ngày công/bất thường/OT (1 truy vấn)
            LoadHeader(db, data, period);

            // 2. Chính sách kỳ (lương cuối & đầu kỳ, BHXH + vùng, công đoàn, thuế + bậc, hệ số OT)
            LoadPolicies(db, data, caps, year, periodStart, periodEnd);

            if (!data.Header.Exists)
            {
                data.Fingerprint = ComputeFingerprint(data);
                return data;
            }

            // 3. Nhân viên + toàn bộ hợp đồng giao với kỳ (1 truy vấn)
            var filterList = onlyEmployees == null ? null : onlyEmployees.Distinct().OrderBy(x => x).ToList();
            LoadEmployeesAndContracts(db, data, period, periodStart, periodEnd, filterList);

            var targetManvs = data.Employees.Select(e => e.Manv).ToList();
            var empById = data.Employees.ToDictionary(e => e.Manv);

            if (targetManvs.Count > 0)
            {
                var filterForChildren = filterList != null ? targetManvs : null;

                // 4. TB_LUONG_HIEULUC giao với kỳ (toàn bộ đoạn hiệu lực để hỗ trợ cả mức mới nhất lẫn chia đoạn D2)
                LoadEffectiveSalaries(db, data, empById, periodStart, periodEnd, filterForChildren);

                // 5. TB_BANGCONG_CHITIET + INPUT_REV của lần tính (1 nguồn công duy nhất)
                LoadAttendanceDays(db, data, empById, period, filterForChildren);

                // 6. Bất thường CHO_XU_LY
                LoadAnomalies(db, data, empById, period, filterForChildren);

                // 7. Phân đoạn OT đã công bố (TB_CONG_PHANDOAN)
                LoadOtSlices(db, data, empById, period, filterForChildren);

                // 8. Phụ cấp nhân viên + danh mục
                LoadAllowances(db, data, empById, caps, periodStart, periodEnd, filterForChildren);

                // 9. Tạm ứng lương
                LoadAdvances(db, data, empById, year, month, filterForChildren);

                // 10. Khen thưởng / khấu trừ đã duyệt
                LoadRewardsAndDisciplines(db, data, empById, caps, year, month, periodStart, filterForChildren);

                // 11. Tổng giờ OT từ đầu năm trước kỳ hiện tại (GROUP BY MANV)
                LoadYtdPriorOt(db, data, empById, year, period, filterForChildren);

                // 12–15. Hồ sơ BHXH, Công đoàn, Thuế, Người phụ thuộc & Đăng ký NPT
                LoadProfilesAndDependents(db, data, empById, caps, period, filterForChildren);

                // 16. Dữ liệu bổ sung Phần 6 (D1: số ngày lịch làm việc; D3b: ngày nghỉ không lương/BHXH)
                if (data.Policies?.SalaryPolicy != null &&
                    string.Equals(data.Policies.SalaryPolicy.CACH_TINH_CONG_CHUAN, "THEO_LICH", StringComparison.OrdinalIgnoreCase))
                {
                    LoadScheduledWorkDays(db, data, empById, periodStart, periodEnd, filterForChildren);
                }

                if (data.Policies?.InsurancePolicy != null && data.Policies.InsurancePolicy.AP_DUNG_QUY_TAC_14_NGAY == 1)
                {
                    LoadUnpaidOrBhxhLeaveDays(db, data, empById, periodStart, periodEnd, filterForChildren);
                }
            }

            data.Fingerprint = ComputeFingerprint(data);
            return data;
        }

        private static List<T> Query<T>(MyEntities db, PayrollPeriodData data, string sql, params OracleParameter[] parameters)
        {
            data.QueryCount++;
            return PayrollPreparationSql.Query<T>(db, sql, parameters);
        }

        private static SchemaCapabilities DetectSchemaCapabilities(MyEntities db, PayrollPeriodData data)
        {
            var rows = Query<TabColRow>(db, data, @"
                SELECT TABLE_NAME, COLUMN_NAME
                FROM USER_TAB_COLUMNS
                WHERE TABLE_NAME IN (
                    'TB_KHENTHUONG_KYLUAT', 'TB_PHUCAP', 'TB_CHINH_SACH_LUONG',
                    'TB_CHINH_SACH_BHXH', 'TB_THUE_TNCN_CHINH_SACH', 'TB_NHANVIEN_THUE',
                    'TB_NHANVIEN_BAOHIEM_THAM_GIA'
                )");
            var set = new HashSet<string>(rows.Select(r => r.TABLE_NAME + "." + r.COLUMN_NAME), StringComparer.OrdinalIgnoreCase);
            return new SchemaCapabilities
            {
                HasKtklTrangThai = set.Contains("TB_KHENTHUONG_KYLUAT.TRANG_THAI"),
                HasKtklLoaiKhoan = set.Contains("TB_KHENTHUONG_KYLUAT.LOAI_KHOAN"),
                HasKtklTaxBhFlags = set.Contains("TB_KHENTHUONG_KYLUAT.TINH_BHXH") && set.Contains("TB_KHENTHUONG_KYLUAT.TINH_THUE"),
                HasPhuCapClassification = set.Contains("TB_PHUCAP.NHOM") && set.Contains("TB_PHUCAP.TINH_BHXH") && set.Contains("TB_PHUCAP.TINH_THUE") && set.Contains("TB_PHUCAP.MUC_MIEN_THUE_THANG"),
                HasSalaryPolicyV53 = set.Contains("TB_CHINH_SACH_LUONG.CACH_TINH_CONG_CHUAN") && set.Contains("TB_CHINH_SACH_LUONG.CAN_CU_DON_GIA_OT"),
                HasInsurancePolicyV53 = set.Contains("TB_CHINH_SACH_BHXH.AP_DUNG_QUY_TAC_14_NGAY"),
                HasTaxPolicyV53 = set.Contains("TB_THUE_TNCN_CHINH_SACH.CACH_MIEN_THUE_OT") && set.Contains("TB_THUE_TNCN_CHINH_SACH.THUE_SUAT_KHONG_CU_TRU"),
                HasTaxProfileV53 = set.Contains("TB_NHANVIEN_THUE.PHUONG_PHAP_KHAU_TRU") && set.Contains("TB_NHANVIEN_THUE.CAM_KET_08_NAM"),
                HasProfileDataOrigin = set.Contains("TB_NHANVIEN_BAOHIEM_THAM_GIA.DATA_ORIGIN")
            };
        }

        private static void LoadHeader(MyEntities db, PayrollPeriodData data, int period)
        {
            var row = Query<PeriodHeaderRow>(db, data, @"
                SELECT k.MAKYCONG,
                       k.KHOA,
                       NVL(k.LUONG_CONGBO_LOCKED, 0) AS LUONG_CONGBO_LOCKED,
                       NVL(k.CONG_INPUT_REV, 0) AS INPUT_REV,
                       NVL(k.CONG_PUBLISH_REV, 0) AS PUBLISH_REV,
                       (SELECT COUNT(*) FROM TB_BANGLUONG b
                        WHERE b.MAKYCONG = k.MAKYCONG
                          AND b.TRANG_THAI IN ('PUBLISHED','APPROVED','CONG_BO','DA_DUYET','PAID','DA_CHI_TRA')) AS PUBLISHED_SLIPS,
                       (SELECT COUNT(*) FROM TB_BANGCONG_CHITIET c WHERE c.MAKYCONG = k.MAKYCONG) AS TOTAL_ATT_DAYS,
                       (SELECT COUNT(*) FROM TB_BANGCONG_CHITIET c WHERE c.MAKYCONG = k.MAKYCONG AND c.LANTINH_ID_HIENHANH IS NULL) AS UNPUBLISHED_DAYS,
                       (SELECT COUNT(*) FROM TB_BANGCONG_CHITIET c WHERE c.MAKYCONG = k.MAKYCONG AND c.LANTINH_ID_HIENHANH IS NOT NULL AND NVL(c.DU_DIEUKIEN_CHOT, 0) = 0) AS ANOMALY_DAYS,
                       (SELECT COUNT(*) FROM TB_CONG_PHANDOAN p
                        JOIN TB_BANGCONG_CHITIET b ON b.IDBANGCONGCT = p.IDBANGCONGCT AND b.LANTINH_ID_HIENHANH = p.IDLANTINH
                        WHERE b.MAKYCONG = k.MAKYCONG AND p.GIAY_OT_XAC_NHAN > 0) AS OT_SLICE_COUNT
                FROM TB_KYCONG k
                WHERE k.MAKYCONG = :p0",
                new OracleParameter("p0", (decimal)period)).FirstOrDefault();

            if (row == null)
            {
                data.Header.Exists = false;
                return;
            }

            data.Header.Exists = true;
            data.Header.IsLocked = (row.KHOA ?? 0m) == 1m;
            data.Header.IsFrozen = (row.LUONG_CONGBO_LOCKED ?? 0m) == 1m;
            data.Header.AttendanceInputRev = row.INPUT_REV;
            data.Header.AttendancePublishRev = row.PUBLISH_REV;
            data.Header.PublishedSlipCount = (int)row.PUBLISHED_SLIPS;
            data.Header.TotalAttendanceDaysInPeriod = (int)row.TOTAL_ATT_DAYS;
            data.Header.UnpublishedDaysInPeriod = (int)row.UNPUBLISHED_DAYS;
            data.Header.AnomalyDaysInPeriod = (int)row.ANOMALY_DAYS;
            data.Header.HasOtSlicesInPeriod = row.OT_SLICE_COUNT > 0m;
        }

        private static void LoadPolicies(MyEntities db, PayrollPeriodData data, SchemaCapabilities caps, int year, DateTime periodStart, DateTime periodEnd)
        {
            var ps = new PeriodPolicyInspection();

            string salCols = caps.HasSalaryPolicyV53
                ? @"ID, MA_CHINH_SACH, TEN_CHINH_SACH, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC,
                    SO_CONG_CHUAN_THANG, SO_GIO_CHUAN_NGAY, HE_SO_LAM_DEM, TRANG_THAI,
                    NVL(CACH_TINH_CONG_CHUAN, 'CO_DINH') AS CACH_TINH_CONG_CHUAN,
                    NVL(CAN_CU_DON_GIA_OT, 'LUONG_HD') AS CAN_CU_DON_GIA_OT,
                    CHIA_DOAN_LUONG_GIUA_THANG, DUNG_CHINH_SACH_OT_CUOI_KY,
                    DUNG_NGAY_CONG_CHUAN_DEM, LAM_TRON_DEN_DONG, CHUYEN_AM_SANG_KY_SAU,
                    OT_GIOI_HAN_THANG, OT_GIOI_HAN_NAM, OT_GIOI_HAN_NAM_MO_RONG, BO_TRANG_THAI_TUAN_THU_OT"
                : @"ID, MA_CHINH_SACH, TEN_CHINH_SACH, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC,
                    SO_CONG_CHUAN_THANG, SO_GIO_CHUAN_NGAY, HE_SO_LAM_DEM, TRANG_THAI";

            var allSalary = Query<SalaryPolicyDto>(db, data,
                $"SELECT {salCols} FROM TB_CHINH_SACH_LUONG WHERE TRANG_THAI = 'ACTIVE' AND NGAY_HIEU_LUC <= :p_end AND (NGAY_HET_HIEU_LUC IS NULL OR NGAY_HET_HIEU_LUC >= :p_start)",
                new OracleParameter("p_end", periodEnd), new OracleParameter("p_start", periodStart));

            ps.SalaryEndMatches = allSalary.Where(p => p.NGAY_HIEU_LUC <= periodEnd && (!p.NGAY_HET_HIEU_LUC.HasValue || p.NGAY_HET_HIEU_LUC.Value >= periodEnd)).ToList();
            ps.SalaryStartMatches = allSalary.Where(p => p.NGAY_HIEU_LUC <= periodStart && (!p.NGAY_HET_HIEU_LUC.HasValue || p.NGAY_HET_HIEU_LUC.Value >= periodStart)).ToList();

            string insCols = caps.HasInsurancePolicyV53
                ? @"ID, MA_CHINH_SACH, TEN_CHINH_SACH, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC, MUC_THAM_CHIEU,
                    TY_LE_BHXH_NLD, TY_LE_BHYT_NLD, TY_LE_BHTN_NLD,
                    TY_LE_BHXH_NSDLD, TY_LE_BHYT_NSDLD, TY_LE_BHTN_NSDLD,
                    TY_LE_TNLD_BNN_NSDLD, TY_LE_TNLD_BNN_UU_DAI,
                    AP_DUNG_TRAN_BHXH_BHYT, AP_DUNG_TRAN_BHTN, TRANG_THAI, AP_DUNG_QUY_TAC_14_NGAY"
                : @"ID, MA_CHINH_SACH, TEN_CHINH_SACH, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC, MUC_THAM_CHIEU,
                    TY_LE_BHXH_NLD, TY_LE_BHYT_NLD, TY_LE_BHTN_NLD,
                    TY_LE_BHXH_NSDLD, TY_LE_BHYT_NSDLD, TY_LE_BHTN_NSDLD,
                    TY_LE_TNLD_BNN_NSDLD, TY_LE_TNLD_BNN_UU_DAI,
                    AP_DUNG_TRAN_BHXH_BHYT, AP_DUNG_TRAN_BHTN, TRANG_THAI";

            ps.InsuranceMatches = Query<InsurancePolicyDto>(db, data,
                $"SELECT {insCols} FROM TB_CHINH_SACH_BHXH WHERE TRANG_THAI = 'ACTIVE' AND NGAY_HIEU_LUC <= :p0 AND (NGAY_HET_HIEU_LUC IS NULL OR NGAY_HET_HIEU_LUC >= :p0)",
                new OracleParameter("p0", periodEnd));

            if (ps.InsuranceMatches.Count == 1)
            {
                ps.InsuranceRegions = Query<InsuranceRegionDto>(db, data,
                    "SELECT ID, POLICY_BHXH_ID, VUNG_LUONG, LUONG_TOI_THIEU_THANG, LUONG_TOI_THIEU_GIO, HE_SO_SAN_DOANH_NGHIEP FROM TB_CHINH_SACH_BHXH_VUNG WHERE POLICY_BHXH_ID = :p0 ORDER BY VUNG_LUONG",
                    new OracleParameter("p0", ps.InsuranceMatches[0].ID));
            }

            ps.UnionMatches = Query<UnionPolicyDto>(db, data,
                @"SELECT ID, MA_CHINH_SACH, TEN_CHINH_SACH, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC,
                         TY_LE_DOAN_PHI_NLD, CAP_PERCENT_STATUTORY_BASE_SALARY, KINH_PHI_CONG_DOAN_NSDLD, TRANG_THAI
                  FROM TB_CHINH_SACH_CONG_DOAN
                  WHERE TRANG_THAI = 'ACTIVE' AND NGAY_HIEU_LUC <= :p0 AND (NGAY_HET_HIEU_LUC IS NULL OR NGAY_HET_HIEU_LUC >= :p0)",
                new OracleParameter("p0", periodEnd));

            string taxCols = caps.HasTaxPolicyV53
                ? @"ID, MA_CHINH_SACH, TEN_CHINH_SACH, TAX_YEAR, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC,
                    GIAM_TRU_BAN_THAN_THANG, GIAM_TRU_PHU_THUOC_THANG, GIAM_TRU_BAN_THAN_NAM, GIAM_TRU_PHU_THUOC_NAM, TRANG_THAI,
                    NVL(CACH_MIEN_THUE_OT, 'TOAN_BO_TRONG_GIOI_HAN') AS CACH_MIEN_THUE_OT,
                    NVL(THUE_SUAT_KHONG_CU_TRU, 0.20) AS THUE_SUAT_KHONG_CU_TRU,
                    NVL(NGUONG_KHAU_TRU_10, 2000000) AS NGUONG_KHAU_TRU_10,
                    NVL(THUE_SUAT_KHAU_TRU_10, 0.10) AS THUE_SUAT_KHAU_TRU_10"
                : @"ID, MA_CHINH_SACH, TEN_CHINH_SACH, TAX_YEAR, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC,
                    GIAM_TRU_BAN_THAN_THANG, GIAM_TRU_PHU_THUOC_THANG, GIAM_TRU_BAN_THAN_NAM, GIAM_TRU_PHU_THUOC_NAM, TRANG_THAI";

            ps.TaxMatches = Query<TaxPolicyDto>(db, data,
                $"SELECT {taxCols} FROM TB_THUE_TNCN_CHINH_SACH WHERE TRANG_THAI = 'ACTIVE' AND TAX_YEAR = :p_y AND NGAY_HIEU_LUC <= :p_d AND (NGAY_HET_HIEU_LUC IS NULL OR NGAY_HET_HIEU_LUC >= :p_d)",
                new OracleParameter("p_y", year), new OracleParameter("p_d", periodEnd));

            if (ps.TaxMatches.Count == 1)
            {
                ps.MonthTaxBrackets = Query<TaxBracketDto>(db, data,
                    @"SELECT ID, POLICY_THUE_ID, TAX_YEAR, PERIOD_TYPE, BAC_THUE, CAN_DUOI, CAN_TREN, THUE_SUAT
                      FROM TB_THUE_TNCN_BAC
                      WHERE POLICY_THUE_ID = :p0 AND PERIOD_TYPE = 'MONTH'
                      ORDER BY BAC_THUE",
                    new OracleParameter("p0", ps.TaxMatches[0].ID));
            }

            var otRules = Query<PublishedOtRuleDto>(db, data,
                @"SELECT ID, LOAICONG, LA_BAN_DEM, CO_OT_BAN_NGAY_TRUOC, HESO_CHINHTHUC, TU_NGAY, DEN_NGAY
                  FROM TB_HESO_TANGCA
                  WHERE TRANG_THAI = 'PUBLISHED'");

            data.PolicyState = ps;

            var sal = ps.SalaryEndMatches.Count == 1 ? ps.SalaryEndMatches[0] : null;
            var salStart = ps.SalaryStartMatches.Count == 1 ? ps.SalaryStartMatches[0] : null;
            var ins = ps.InsuranceMatches.Count == 1 ? ps.InsuranceMatches[0] : null;
            var uni = ps.UnionMatches.Count == 1 ? ps.UnionMatches[0] : null;
            var tax = ps.TaxMatches.Count == 1 ? ps.TaxMatches[0] : null;

            data.Policies = BuildPeriodPolicies(sal, salStart, ins, ps.InsuranceRegions, uni, tax, ps.MonthTaxBrackets, otRules);
        }

        public static PeriodPolicies BuildPeriodPolicies(
            SalaryPolicyDto sal,
            SalaryPolicyDto salStart,
            InsurancePolicyDto ins,
            IEnumerable<InsuranceRegionDto> regions,
            UnionPolicyDto uni,
            TaxPolicyDto tax,
            List<TaxBracketDto> monthBrackets,
            List<PublishedOtRuleDto> otRules)
        {
            bool useEndForNight = sal != null && sal.DUNG_NGAY_CONG_CHUAN_DEM == 1 && sal.SO_GIO_CHUAN_NGAY > 0m;
            bool roundToDong = sal != null && sal.LAM_TRON_DEN_DONG == 1;
            return new PeriodPolicies
            {
                SalaryPolicy = sal,
                PeriodStartSalaryPolicy = (sal != null && sal.DUNG_CHINH_SACH_OT_CUOI_KY == 1) ? sal : (salStart ?? sal),
                InsurancePolicy = ins,
                InsuranceRegions = (regions ?? Enumerable.Empty<InsuranceRegionDto>())
                    .GroupBy(r => r.VUNG_LUONG)
                    .ToDictionary(g => g.Key, g => g.First()),
                UnionPolicy = uni,
                TaxPolicy = tax,
                MonthTaxBrackets = monthBrackets ?? new List<TaxBracketDto>(),
                PublishedOtRules = otRules ?? new List<PublishedOtRuleDto>(),
                NonResidentTaxRate = tax?.THUE_SUAT_KHONG_CU_TRU ?? 0.20m,
                NightShiftStandardSeconds = useEndForNight ? sal.SO_GIO_CHUAN_NGAY * 3600m : 28800m,
                OtLimits = OtLimits.FromPolicy(sal),
                RoundingDecimals = roundToDong ? 0 : 2,
                RoundingMode = roundToDong ? MidpointRounding.AwayFromZero : MidpointRounding.ToEven
            };
        }

        private static void LoadEmployeesAndContracts(MyEntities db, PayrollPeriodData data, int period, DateTime periodStart, DateTime periodEnd, List<decimal> filterList)
        {
            var rows = Query<EmployeeBaseRow>(db, data, @"
                SELECT nv.MANV, nv.HOTEN, nv.IDPB, nv.IDCV,
                       hd.SOHD, hd.NGAYBATDAU, hd.NGAYKETTHUC, hd.LUONG_THOA_THUAN, hd.LOAIHD
                FROM TB_NHANVIEN nv
                JOIN TB_HOPDONG hd ON hd.MANV = nv.MANV
                WHERE (nv.DELETED_DATE IS NULL OR nv.DELETED_DATE >= :p_start)
                  AND hd.DEL_DATE IS NULL
                  AND hd.NGAYBATDAU <= :p_end
                  AND (hd.NGAYKETTHUC IS NULL OR hd.NGAYKETTHUC >= :p_start)
                ORDER BY nv.MANV, hd.NGAYBATDAU DESC, hd.SOHD DESC",
                new OracleParameter("p_start", periodStart),
                new OracleParameter("p_end", periodEnd));

            var eligibleSet = new HashSet<decimal>(rows.Select(r => r.MANV));
            HashSet<decimal> filterSet = filterList == null ? null : new HashSet<decimal>(filterList);

            foreach (var grp in rows.GroupBy(r => r.MANV))
            {
                if (filterSet != null && !filterSet.Contains(grp.Key)) continue;
                var latest = grp.First(); // đã sắp xếp theo NGAYBATDAU DESC, SOHD DESC giống PayrollSql.EligibleEmployees
                DateTime profileDate = latest.NGAYBATDAU > periodEnd ? latest.NGAYBATDAU : periodEnd;
                if (latest.NGAYKETTHUC.HasValue && latest.NGAYKETTHUC.Value < profileDate)
                    profileDate = latest.NGAYKETTHUC.Value;

                data.Employees.Add(new EmployeePeriodData
                {
                    Manv = grp.Key,
                    HoTen = latest.HOTEN,
                    IdPb = latest.IDPB,
                    IdCv = latest.IDCV,
                    BaseSalary = latest.LUONG_THOA_THUAN,
                    ContractStart = latest.NGAYBATDAU,
                    ContractEnd = latest.NGAYKETTHUC,
                    ContractTypeId = latest.LOAIHD,
                    ProfileDate = profileDate,
                    Contracts = grp.Select(c => new ContractPeriodRow
                    {
                        MANV = c.MANV,
                        SOHD = c.SOHD,
                        NGAYBATDAU = c.NGAYBATDAU,
                        NGAYKETTHUC = c.NGAYKETTHUC,
                        LUONG_THOA_THUAN = c.LUONG_THOA_THUAN,
                        LOAIHD = c.LOAIHD
                    }).OrderBy(c => c.NGAYBATDAU).ThenBy(c => c.SOHD).ToList()
                });
            }

            // Nhân viên không còn hợp đồng trong kỳ nhưng có phiếu cũ (full) hoặc nằm trong danh sách tính bổ sung (partial)
            List<decimal> candidateNoContract;
            if (filterSet != null)
            {
                candidateNoContract = filterSet.Where(m => !eligibleSet.Contains(m)).OrderBy(m => m).ToList();
            }
            else
            {
                var slipHolders = Query<decimal>(db, data,
                    "SELECT MANV FROM TB_BANGLUONG WHERE MAKYCONG = :p0",
                    new OracleParameter("p0", (decimal)period));
                candidateNoContract = slipHolders.Where(m => !eligibleSet.Contains(m)).Distinct().OrderBy(m => m).ToList();
            }

            if (candidateNoContract.Count > 0)
            {
                var names = new Dictionary<decimal, string>();
                foreach (var chunk in Chunk(candidateNoContract, MaxInChunk))
                {
                    string inSql = BuildInList(chunk, "m", out var parms);
                    var nameRows = Query<NoContractEmployeeRow>(db, data,
                        $"SELECT MANV, HOTEN FROM TB_NHANVIEN WHERE MANV IN ({inSql})", parms);
                    foreach (var r in nameRows) names[r.MANV] = r.HOTEN;
                }
                foreach (var m in candidateNoContract)
                {
                    data.NoContractEmployees.Add(new NoContractEmployeeRow
                    {
                        MANV = m,
                        HOTEN = names.TryGetValue(m, out var n) ? n : null
                    });
                }
            }
        }

        private static void LoadEffectiveSalaries(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, DateTime periodStart, DateTime periodEnd, List<decimal> filterManvs)
        {
            var allRows = QueryChunked<EffectiveSalaryRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND MANV IN ({inClause})";
                    var parms = new List<OracleParameter>
                    {
                        new OracleParameter("p_end", periodEnd),
                        new OracleParameter("p_start", periodStart)
                    };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT ID, MANV, LUONG_THANG, TU_NGAY, DEN_NGAY
                        FROM TB_LUONG_HIEULUC
                        WHERE TU_NGAY <= :p_end AND (DEN_NGAY IS NULL OR DEN_NGAY >= :p_start){whereManv}
                        ORDER BY MANV, TU_NGAY DESC, ID DESC", parms.ToArray());
                });

            foreach (var grp in allRows.GroupBy(r => r.MANV))
            {
                if (!empById.TryGetValue(grp.Key, out var emp)) continue;
                var list = grp.ToList();
                emp.EffectiveSalaries = list.OrderBy(x => x.TU_NGAY).ThenBy(x => x.ID).ToList();
                // Giữ đúng quy tắc PayrollSql.EligibleEmployees: NVL(lh.LUONG_THANG mới nhất giao với kỳ, hd.LUONG_THOA_THUAN)
                emp.BaseSalary = list[0].LUONG_THANG;
            }
        }

        private static void LoadAttendanceDays(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, int period, List<decimal> filterManvs)
        {
            var rows = QueryChunked<AttendanceDayRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND b.MANV IN ({inClause})";
                    var parms = new List<OracleParameter> { new OracleParameter("p0", (decimal)period) };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT b.IDBANGCONGCT, b.MANV, NVL(n.HOTEN, b.HOTEN) AS HOTEN, b.NGAY,
                               b.LANTINH_ID_HIENHANH, r.INPUT_REV AS LANTINH_INPUT_REV,
                               NVL(b.DU_DIEUKIEN_CHOT, 0) AS DU_DIEUKIEN_CHOT,
                               NVL(b.NGAYCONG, 0) AS NGAYCONG,
                               NVL(b.NGAYPHEP, 0) AS NGAYPHEP,
                               NVL(b.GIAY_OT_XAC_NHAN, 0) AS GIAY_OT_XAC_NHAN,
                               NVL(b.GIAY_DEM_TRONG_GIO_THUONG, 0) AS GIAY_DEM_TRONG_GIO_THUONG
                        FROM TB_BANGCONG_CHITIET b
                        LEFT JOIN TB_CHAMCONG_LANTINH r ON r.IDLANTINH = b.LANTINH_ID_HIENHANH
                        LEFT JOIN TB_NHANVIEN n ON n.MANV = b.MANV
                        WHERE b.MAKYCONG = :p0{whereManv}
                        ORDER BY b.MANV, b.NGAY", parms.ToArray());
                });

            foreach (var r in rows)
            {
                if (empById.TryGetValue(r.MANV, out var emp))
                    emp.AttendanceDays.Add(r);
            }
        }

        private static void LoadAnomalies(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, int period, List<decimal> filterManvs)
        {
            var rows = QueryChunked<AttendanceAnomalyRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND b.MANV IN ({inClause})";
                    var parms = new List<OracleParameter> { new OracleParameter("p0", (decimal)period) };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT a.MANV, a.NGAY, a.MA_LOI, a.MO_TA
                        FROM TB_CHAMCONG_BATTHUONG a
                        JOIN TB_BANGCONG_CHITIET b ON b.IDBANGCONGCT = a.IDBANGCONGCT
                        WHERE b.MAKYCONG = :p0 AND NVL(b.DU_DIEUKIEN_CHOT, 0) = 0 AND a.TRANG_THAI = 'CHO_XU_LY'{whereManv}
                        ORDER BY a.MANV, a.NGAY", parms.ToArray());
                });

            foreach (var r in rows)
            {
                if (empById.TryGetValue(r.MANV, out var emp))
                    emp.Anomalies.Add(r);
            }
        }

        private static void LoadOtSlices(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, int period, List<decimal> filterManvs)
        {
            var rows = QueryChunked<PublishedOtSliceRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND b.MANV IN ({inClause})";
                    var parms = new List<OracleParameter> { new OracleParameter("p0", (decimal)period) };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT b.MANV, p.IDBANGCONGCT, p.IDLANTINH, b.NGAY, p.BATDAU_LUC,
                               p.LOAI_NGAY, p.LA_BAN_DEM, p.CO_OT_BAN_NGAY_TRUOC, p.GIAY_OT_XAC_NHAN
                        FROM TB_CONG_PHANDOAN p
                        JOIN TB_BANGCONG_CHITIET b
                          ON b.IDBANGCONGCT = p.IDBANGCONGCT AND b.MANV = p.MANV AND b.LANTINH_ID_HIENHANH = p.IDLANTINH
                        WHERE b.MAKYCONG = :p0 AND p.GIAY_OT_XAC_NHAN > 0{whereManv}
                        ORDER BY b.MANV, p.BATDAU_LUC", parms.ToArray());
                });

            foreach (var r in rows)
            {
                if (empById.TryGetValue(r.MANV, out var emp))
                    emp.OtSlices.Add(r);
            }
        }

        private static void LoadAllowances(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, SchemaCapabilities caps, DateTime periodStart, DateTime periodEnd, List<decimal> filterManvs)
        {
            string extraCols = caps.HasPhuCapClassification
                ? ", p.NHOM, p.TINH_BHXH AS PC_TINH_BHXH, p.TINH_THUE AS PC_TINH_THUE, p.MUC_MIEN_THUE_THANG"
                : "";

            var rows = QueryChunked<AllowanceBatchRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND np.MANV IN ({inClause})";
                    var parms = new List<OracleParameter>
                    {
                        new OracleParameter("p_end", periodEnd),
                        new OracleParameter("p_start", periodStart)
                    };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT np.MANV, np.IDPC, p.TENPC, np.SOTIEN, np.CACH_TINH, np.TU_NGAY, np.DEN_NGAY{extraCols}
                        FROM TB_NHANVIEN_PHUCAP np
                        JOIN TB_PHUCAP p ON np.IDPC = p.IDPC
                        WHERE np.SOTIEN > 0
                          AND np.DELETED_DATE IS NULL
                          AND (np.TU_NGAY IS NULL OR np.TU_NGAY <= :p_end)
                          AND (np.DEN_NGAY IS NULL OR np.DEN_NGAY >= :p_start){whereManv}
                        ORDER BY np.MANV, np.IDPC", parms.ToArray());
                });

            decimal mealExemptionCap = data.Policies?.TaxPolicy?.MUC_MIEN_THUE_AN_CA ?? 730000m;

            foreach (var r in rows)
            {
                if (!empById.TryGetValue(r.MANV, out var emp)) continue;
                var item = AllowanceClassifier.CreateInput(
                    r.IDPC, r.TENPC, r.SOTIEN, r.CACH_TINH,
                    r.NHOM, r.PC_TINH_BHXH, r.PC_TINH_THUE, r.MUC_MIEN_THUE_THANG,
                    mealExemptionCap, r.TU_NGAY, r.DEN_NGAY);
                emp.Allowances.Add(item);
            }
        }

        private static void LoadAdvances(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, int year, int month, List<decimal> filterManvs)
        {
            var rows = QueryChunked<AdvanceBatchRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND MANV IN ({inClause})";
                    var parms = new List<OracleParameter>
                    {
                        new OracleParameter("p_y", year),
                        new OracleParameter("p_m", month)
                    };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT MANV, IDUL, SOTIENUNG
                        FROM TB_UNGLUONG
                        WHERE NAM = :p_y AND THANG = :p_m AND DELETED_DATE IS NULL{whereManv}
                        ORDER BY MANV, IDUL", parms.ToArray());
                });

            foreach (var r in rows)
            {
                if (empById.TryGetValue(r.MANV, out var emp))
                    emp.Advances.Add(new AdvanceSalaryInput { IDUL = r.IDUL, SOTIENUNG = r.SOTIENUNG ?? 0m });
            }
        }

        private static void LoadRewardsAndDisciplines(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, SchemaCapabilities caps, int year, int month, DateTime periodStart, List<decimal> filterManvs)
        {
            string extraCols = (caps.HasKtklLoaiKhoan ? ", k.LOAI_KHOAN" : "")
                             + (caps.HasKtklTaxBhFlags ? ", k.TINH_BHXH, k.TINH_THUE" : "");

            // Sau V1_51, TB_KHENTHUONG_KYLUAT có cột TRANG_THAI trực tiếp; giữ nhánh đọc tương thích chỉ khi chưa chạy V1_51.
            string approvalCond = caps.HasKtklTrangThai
                ? "AND k.TRANG_THAI = 'APPROVED'"
                : @"AND EXISTS (
                        SELECT 1 FROM (
                            SELECT ID_BAN_GHI, HANHDONG, ROW_NUMBER() OVER (PARTITION BY ID_BAN_GHI ORDER BY THOIGIAN DESC, ID_LOG DESC) AS rn
                            FROM TB_SYS_LOG
                            WHERE TEN_BANG = 'TB_KHENTHUONG_KYLUAT'
                              AND HANHDONG IN ('DUYET_PHATSINH', 'THU_HOI_PHATSINH', 'THEM_PHATSINH_NHAP', 'SUA_PHATSINH_NHAP')
                        ) sl
                        WHERE sl.rn = 1 AND sl.HANHDONG = 'DUYET_PHATSINH' AND sl.ID_BAN_GHI = k.SOQUYETDINH
                   )";

            var rows = QueryChunked<KtklBatchRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND k.MANV IN ({inClause})";
                    var parms = new List<OracleParameter>
                    {
                        new OracleParameter("p_y", year),
                        new OracleParameter("p_m", month),
                        new OracleParameter("p_s", periodStart),
                        new OracleParameter("p_n", periodStart.AddMonths(1))
                    };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT k.MANV, k.SOQUYETDINH, k.LOAI, NVL(k.SOTIEN, 0) AS SOTIEN, k.LYDO{extraCols}
                        FROM TB_KHENTHUONG_KYLUAT k
                        WHERE k.DELETED_DATE IS NULL
                          {approvalCond}
                          AND (
                              (k.NAM_APDUNG = :p_y AND k.THANG_APDUNG = :p_m)
                              OR (k.NAM_APDUNG IS NULL AND k.THANG_APDUNG IS NULL AND k.NGAY >= :p_s AND k.NGAY < :p_n)
                          ){whereManv}
                        ORDER BY k.MANV, k.SOQUYETDINH", parms.ToArray());
                });

            foreach (var r in rows)
            {
                if (empById.TryGetValue(r.MANV, out var emp))
                {
                    emp.RewardsAndDisciplines.Add(new RewardDisciplineInput
                    {
                        SOQUYETDINH = r.SOQUYETDINH,
                        LOAI = r.LOAI,
                        SOTIEN = r.SOTIEN,
                        LYDO = r.LYDO,
                        LOAI_KHOAN = r.LOAI_KHOAN,
                        TINH_BHXH = r.TINH_BHXH,
                        TINH_THUE = r.TINH_THUE
                    });
                }
            }
        }

        private static void LoadYtdPriorOt(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, int year, int period, List<decimal> filterManvs)
        {
            decimal priorStart = year * 100 + 1;
            var rows = QueryChunked<YtdOtBatchRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND MANV IN ({inClause})";
                    var parms = new List<OracleParameter>
                    {
                        new OracleParameter("p_start", priorStart),
                        new OracleParameter("p_cur", (decimal)period)
                    };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT MANV, NVL(SUM(NVL(GIAY_OT_XAC_NHAN, 0)), 0) / 3600.0 AS PRIOR_HOURS
                        FROM TB_BANGCONG_CHITIET
                        WHERE MAKYCONG >= :p_start AND MAKYCONG < :p_cur
                          AND LANTINH_ID_HIENHANH IS NOT NULL{whereManv}
                        GROUP BY MANV", parms.ToArray());
                });

            foreach (var r in rows)
            {
                if (empById.TryGetValue(r.MANV, out var emp))
                    emp.YtdOvertimeHoursPrior = Math.Round(r.PRIOR_HOURS ?? 0m, 2);
            }
        }

        private static void LoadProfilesAndDependents(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, SchemaCapabilities caps, int period, List<decimal> filterManvs)
        {
            string originCol = caps.HasProfileDataOrigin ? ", DATA_ORIGIN" : "";

            // 12. Hồ sơ BHXH
            var insRows = QueryChunked<EmployeeInsuranceProfileDto>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND MANV IN ({inClause})";
                    return Tuple.Create($@"
                        SELECT ID, MANV, VUNG_LUONG, THAM_GIA_BHXH, THAM_GIA_BHYT, THAM_GIA_BHTN,
                               THAM_GIA_TNLD_BNN, HUONG_TY_LE_TNLD_UU_DAI, LUONG_DONG_BHXH_RIENG,
                               NGAY_BAT_DAU, NGAY_KET_THUC, TRANG_THAI{originCol}
                        FROM TB_NHANVIEN_BAOHIEM_THAM_GIA
                        WHERE TRANG_THAI = 'ACTIVE'{whereManv}
                        ORDER BY MANV, ID", extraParams.ToArray());
                });
            foreach (var r in insRows)
            {
                if (empById.TryGetValue(r.MANV, out var emp)
                    && r.NGAY_BAT_DAU <= emp.ProfileDate
                    && (!r.NGAY_KET_THUC.HasValue || r.NGAY_KET_THUC.Value >= emp.ProfileDate))
                {
                    emp.InsuranceProfiles.Add(r);
                }
            }

            // 13. Hồ sơ Công đoàn
            var unionRows = QueryChunked<EmployeeUnionProfileDto>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND MANV IN ({inClause})";
                    return Tuple.Create($@"
                        SELECT ID, MANV, LA_DOAN_VIEN, NGAY_GIA_NHAP, NGAY_KET_THUC, TRANG_THAI{originCol}
                        FROM TB_NHANVIEN_CONG_DOAN_THAM_GIA
                        WHERE TRANG_THAI = 'ACTIVE'{whereManv}
                        ORDER BY MANV, ID", extraParams.ToArray());
                });
            foreach (var r in unionRows)
            {
                if (empById.TryGetValue(r.MANV, out var emp)
                    && r.NGAY_GIA_NHAP <= emp.ProfileDate
                    && (!r.NGAY_KET_THUC.HasValue || r.NGAY_KET_THUC.Value >= emp.ProfileDate))
                {
                    emp.UnionProfiles.Add(r);
                }
            }

            // 14. Hồ sơ Thuế
            string taxExtra = (caps.HasTaxProfileV53 ? ", PHUONG_PHAP_KHAU_TRU, CAM_KET_08_NAM" : "") + originCol;
            var taxRows = QueryChunked<EmployeeTaxProfileDto>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND MANV IN ({inClause})";
                    return Tuple.Create($@"
                        SELECT ID, MANV, MA_SO_THUE,
                               NVL(LOAI_DINH_DANH, 'CCCD') AS LOAI_DINH_DANH, SO_HO_CHIEU,
                               NVL(IS_CU_TRU, 1) AS IS_CU_TRU,
                               NVL(CAN_CU_CU_TRU, 'CHUA_XAC_MINH') AS CAN_CU_CU_TRU,
                               NVL(CO_UY_QUYEN_QUYET_TOAN, 0) AS CO_UY_QUYEN_QUYET_TOAN,
                               NVL(TRANG_THAI_HO_SO, 'CHO_XAC_MINH') AS TRANG_THAI_HO_SO,
                               NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC, TRANG_THAI{taxExtra}
                        FROM TB_NHANVIEN_THUE
                        WHERE TRANG_THAI = 'ACTIVE'{whereManv}
                        ORDER BY MANV, ID", extraParams.ToArray());
                });
            foreach (var r in taxRows)
            {
                if (empById.TryGetValue(r.MANV, out var emp)
                    && r.NGAY_HIEU_LUC <= emp.ProfileDate
                    && (!r.NGAY_HET_HIEU_LUC.HasValue || r.NGAY_HET_HIEU_LUC.Value >= emp.ProfileDate))
                {
                    emp.TaxProfiles.Add(r);
                }
            }

            // 15. Người phụ thuộc & đăng ký giảm trừ (đọc toàn kỳ để đồng thời phát hiện trùng liên NV)
            var deps = Query<DependentDto>(db, data, @"
                SELECT n.ID, r.MANV, n.HO_TEN, n.MOI_QUAN_HE, n.CCCD, n.MA_SO_THUE_NPT, n.NGAY_SINH,
                       r.THANG_BAT_DAU AS THANG_BAT_DAU_GIAM_TRU, r.THANG_KET_THUC AS THANG_KET_THUC_GIAM_TRU, r.TRANG_THAI,
                       NVL(n.LOAI_GIAY_TO, 'CHUA_XAC_MINH') AS LOAI_GIAY_TO, n.SO_GIAY_TO, n.MA_DINH_DANH_CA_NHAN,
                       n.CAN_CU_GIAM_TRU, NVL(n.TRANG_THAI_DANG_KY, 'CHO_XAC_MINH') AS TRANG_THAI_DANG_KY,
                       NVL(n.TINH_TRANG_HO_SO_CHUNG_MINH, 'CHUA_NOP') AS TINH_TRANG_HO_SO_CHUNG_MINH
                FROM TB_DANG_KY_GIAM_TRU_NPT r
                JOIN TB_NGUOI_PHU_THUOC n ON n.ID = r.ID_NPT
                WHERE r.TRANG_THAI = 'ACTIVE'
                  AND r.THANG_BAT_DAU <= :p0
                  AND (r.THANG_KET_THUC IS NULL OR r.THANG_KET_THUC >= :p0)
                UNION
                SELECT n.ID, n.MANV, n.HO_TEN, n.MOI_QUAN_HE, n.CCCD, n.MA_SO_THUE_NPT, n.NGAY_SINH,
                       n.THANG_BAT_DAU_GIAM_TRU, n.THANG_KET_THUC_GIAM_TRU, n.TRANG_THAI,
                       NVL(n.LOAI_GIAY_TO, 'CHUA_XAC_MINH') AS LOAI_GIAY_TO, n.SO_GIAY_TO, n.MA_DINH_DANH_CA_NHAN,
                       n.CAN_CU_GIAM_TRU, NVL(n.TRANG_THAI_DANG_KY, 'CHO_XAC_MINH') AS TRANG_THAI_DANG_KY,
                       NVL(n.TINH_TRANG_HO_SO_CHUNG_MINH, 'CHUA_NOP') AS TINH_TRANG_HO_SO_CHUNG_MINH
                FROM TB_NGUOI_PHU_THUOC n
                WHERE n.TRANG_THAI = 'ACTIVE'
                  AND n.THANG_BAT_DAU_GIAM_TRU <= :p0
                  AND (n.THANG_KET_THUC_GIAM_TRU IS NULL OR n.THANG_KET_THUC_GIAM_TRU >= :p0)
                  AND NOT EXISTS (
                      SELECT 1 FROM TB_DANG_KY_GIAM_TRU_NPT r2
                      WHERE r2.ID_NPT = n.ID
                        AND r2.TRANG_THAI = 'ACTIVE'
                        AND r2.THANG_BAT_DAU <= :p0
                        AND (r2.THANG_KET_THUC IS NULL OR r2.THANG_KET_THUC >= :p0)
                  )",
                new OracleParameter("p0", period));

            data.AllPeriodDependents = deps;
            foreach (var d in deps)
            {
                if (empById.TryGetValue(d.MANV, out var emp))
                    emp.ActiveDependents.Add(d);
            }

            data.AllPeriodDependentRegistrations = Query<DependentRegistrationPeriodRow>(db, data, @"
                SELECT ID, ID_NPT, MANV, THANG_BAT_DAU, THANG_KET_THUC, TRANG_THAI
                FROM TB_DANG_KY_GIAM_TRU_NPT
                WHERE TRANG_THAI = 'ACTIVE'
                  AND THANG_BAT_DAU <= :p0
                  AND (THANG_KET_THUC IS NULL OR THANG_KET_THUC >= :p0)",
                new OracleParameter("p0", period));
        }

        private static void LoadScheduledWorkDays(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, DateTime periodStart, DateTime periodEnd, List<decimal> filterManvs)
        {
            var rows = QueryChunked<ScheduleWorkDaysRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND MANV IN ({inClause})";
                    var parms = new List<OracleParameter>
                    {
                        new OracleParameter("p_s", periodStart),
                        new OracleParameter("p_e", periodEnd)
                    };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT MANV, COUNT(DISTINCT TRUNC(NGAY)) AS WORK_DAYS
                        FROM TB_LICH_LAMVIEC
                        WHERE TRANG_THAI = 'PUBLISHED'
                          AND TRANG_THAI_PHAN_CONG = 'LAM_VIEC'
                          AND NGAY >= :p_s AND NGAY <= :p_e{whereManv}
                        GROUP BY MANV", parms.ToArray());
                });

            foreach (var r in rows)
            {
                if (empById.TryGetValue(r.MANV, out var emp))
                    emp.ScheduledWorkDaysInPeriod = r.WORK_DAYS;
            }
        }

        private static void LoadUnpaidOrBhxhLeaveDays(MyEntities db, PayrollPeriodData data, Dictionary<decimal, EmployeePeriodData> empById, DateTime periodStart, DateTime periodEnd, List<decimal> filterManvs)
        {
            var rows = QueryChunked<UnpaidLeaveDaysRow>(db, data, filterManvs,
                (inClause, extraParams) =>
                {
                    string whereManv = string.IsNullOrEmpty(inClause) ? "" : $" AND MANV IN ({inClause})";
                    var parms = new List<OracleParameter>
                    {
                        new OracleParameter("p_s", periodStart),
                        new OracleParameter("p_e", periodEnd)
                    };
                    parms.AddRange(extraParams);
                    return Tuple.Create($@"
                        SELECT MANV,
                               SUM(GREATEST(0, LEAST(TRUNC(DENNGAY), :p_e) - GREATEST(TRUNC(TUNGAY), :p_s) + 1)) AS UNPAID_DAYS
                        FROM TB_YEUCAU_NGHIPHEP
                        WHERE TRANGTHAI = 'APPROVED'
                          AND TUNGAY <= :p_e AND DENNGAY >= :p_s
                          AND (UPPER(NVL(NGUON_CHI_TRA, '')) IN ('KHONG_LUONG', 'BHXH')
                               OR UPPER(NVL(LOAI_HUONG_CONG, '')) = 'KHONG_HUONG_CONG'){whereManv}
                        GROUP BY MANV", parms.ToArray());
                });

            foreach (var r in rows)
            {
                if (empById.TryGetValue(r.MANV, out var emp))
                    emp.UnpaidOrBhxhLeaveDays = r.UNPAID_DAYS;
            }
        }

        private static List<T> QueryChunked<T>(
            MyEntities db,
            PayrollPeriodData data,
            List<decimal> filterManvs,
            Func<string, List<OracleParameter>, Tuple<string, OracleParameter[]>> build)
        {
            if (filterManvs == null)
            {
                var q = build(null, new List<OracleParameter>());
                return Query<T>(db, data, q.Item1, q.Item2);
            }

            var result = new List<T>();
            foreach (var chunk in Chunk(filterManvs, MaxInChunk))
            {
                string inSql = BuildInList(chunk, "m", out var extra);
                var q = build(inSql, extra.ToList());
                result.AddRange(Query<T>(db, data, q.Item1, q.Item2));
            }
            return result;
        }

        private static IEnumerable<List<T>> Chunk<T>(IList<T> items, int size)
        {
            for (int i = 0; i < items.Count; i += size)
            {
                int count = Math.Min(size, items.Count - i);
                var list = new List<T>(count);
                for (int j = 0; j < count; j++) list.Add(items[i + j]);
                yield return list;
            }
        }

        private static string BuildInList(IList<decimal> ids, string prefix, out OracleParameter[] parameters)
        {
            var sb = new StringBuilder();
            parameters = new OracleParameter[ids.Count];
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) sb.Append(',');
                string name = prefix + i;
                sb.Append(':').Append(name);
                parameters[i] = new OracleParameter(name, ids[i]);
            }
            return sb.ToString();
        }

        /// <summary>Tính mã băm SHA-256 cho từng nhóm dữ liệu đầu vào (phục vụ kiểm tra lại trước khi ghi - P11).</summary>
        public static PayrollInputFingerprint ComputeFingerprint(PayrollPeriodData data)
        {
            var inv = CultureInfo.InvariantCulture;

            var sbPol = new StringBuilder();
            var p = data.Policies;
            if (p != null)
            {
                if (p.SalaryPolicy != null)
                    sbPol.AppendFormat(inv, "SAL:{0}|{1}|{2}|{3}|{4}|{5}|{6}|", p.SalaryPolicy.ID, p.SalaryPolicy.SO_CONG_CHUAN_THANG, p.SalaryPolicy.SO_GIO_CHUAN_NGAY, p.SalaryPolicy.HE_SO_LAM_DEM, p.SalaryPolicy.CACH_TINH_CONG_CHUAN, p.SalaryPolicy.CAN_CU_DON_GIA_OT, p.SalaryPolicy.LAM_TRON_DEN_DONG);
                if (p.PeriodStartSalaryPolicy != null)
                    sbPol.AppendFormat(inv, "SALS:{0}|{1}|{2}|", p.PeriodStartSalaryPolicy.ID, p.PeriodStartSalaryPolicy.SO_CONG_CHUAN_THANG, p.PeriodStartSalaryPolicy.SO_GIO_CHUAN_NGAY);
                if (p.InsurancePolicy != null)
                    sbPol.AppendFormat(inv, "INS:{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}|{10}|{11}|", p.InsurancePolicy.ID, p.InsurancePolicy.MUC_THAM_CHIEU, p.InsurancePolicy.TY_LE_BHXH_NLD, p.InsurancePolicy.TY_LE_BHYT_NLD, p.InsurancePolicy.TY_LE_BHTN_NLD, p.InsurancePolicy.TY_LE_BHXH_NSDLD, p.InsurancePolicy.TY_LE_BHYT_NSDLD, p.InsurancePolicy.TY_LE_BHTN_NSDLD, p.InsurancePolicy.TY_LE_TNLD_BNN_NSDLD, p.InsurancePolicy.TY_LE_TNLD_BNN_UU_DAI, p.InsurancePolicy.AP_DUNG_TRAN_BHXH_BHYT, p.InsurancePolicy.AP_DUNG_TRAN_BHTN);
                foreach (var r in p.InsuranceRegions.OrderBy(k => k.Key).Select(k => k.Value))
                    sbPol.AppendFormat(inv, "REG:{0}|{1}|{2}|", r.VUNG_LUONG, r.LUONG_TOI_THIEU_THANG, r.HE_SO_SAN_DOANH_NGHIEP);
                if (p.UnionPolicy != null)
                    sbPol.AppendFormat(inv, "UNI:{0}|{1}|{2}|{3}|", p.UnionPolicy.ID, p.UnionPolicy.TY_LE_DOAN_PHI_NLD, p.UnionPolicy.CAP_PERCENT_STATUTORY_BASE_SALARY, p.UnionPolicy.KINH_PHI_CONG_DOAN_NSDLD);
                if (p.TaxPolicy != null)
                    sbPol.AppendFormat(inv, "TAX:{0}|{1}|{2}|{3}|{4}|{5}|", p.TaxPolicy.ID, p.TaxPolicy.GIAM_TRU_BAN_THAN_THANG, p.TaxPolicy.GIAM_TRU_PHU_THUOC_THANG, p.TaxPolicy.CACH_MIEN_THUE_OT, p.TaxPolicy.THUE_SUAT_KHONG_CU_TRU, p.TaxPolicy.NGUONG_KHAU_TRU_10);
                foreach (var b in p.MonthTaxBrackets.OrderBy(x => x.BAC_THUE))
                    sbPol.AppendFormat(inv, "BRK:{0}|{1}|{2}|{3}|", b.BAC_THUE, b.CAN_DUOI, b.CAN_TREN, b.THUE_SUAT);
                foreach (var ot in p.PublishedOtRules.OrderBy(x => x.ID))
                    sbPol.AppendFormat(inv, "OTR:{0}|{1}|{2}|{3}|{4}|", ot.ID, ot.LOAICONG, ot.LA_BAN_DEM, ot.CO_OT_BAN_NGAY_TRUOC, ot.HESO_CHINHTHUC);
            }

            var sbCon = new StringBuilder();
            var sbPro = new StringBuilder();
            var sbAtt = new StringBuilder();
            var sbOcc = new StringBuilder();

            sbAtt.AppendFormat(inv, "REV:{0}|{1}|", data.Header.AttendanceInputRev, data.Header.AttendancePublishRev);

            foreach (var e in data.Employees.OrderBy(x => x.Manv))
            {
                sbCon.AppendFormat(inv, "E:{0}|{1}|{2:yyyyMMdd}|{3:yyyyMMdd}|", e.Manv, e.BaseSalary, e.ContractStart, e.ContractEnd ?? DateTime.MinValue);
                foreach (var c in e.Contracts)
                    sbCon.AppendFormat(inv, "C:{0}|{1:yyyyMMdd}|{2:yyyyMMdd}|{3}|", c.SOHD, c.NGAYBATDAU, c.NGAYKETTHUC ?? DateTime.MinValue, c.LUONG_THOA_THUAN);
                foreach (var s in e.EffectiveSalaries)
                    sbCon.AppendFormat(inv, "S:{0}|{1}|{2:yyyyMMdd}|{3:yyyyMMdd}|", s.ID, s.LUONG_THANG, s.TU_NGAY, s.DEN_NGAY ?? DateTime.MinValue);

                sbPro.AppendFormat(inv, "E:{0}|", e.Manv);
                foreach (var ip in e.InsuranceProfiles.OrderBy(x => x.ID))
                    sbPro.AppendFormat(inv, "I:{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|", ip.ID, ip.VUNG_LUONG, ip.THAM_GIA_BHXH, ip.THAM_GIA_BHYT, ip.THAM_GIA_BHTN, ip.THAM_GIA_TNLD_BNN, ip.HUONG_TY_LE_TNLD_UU_DAI, ip.LUONG_DONG_BHXH_RIENG);
                foreach (var up in e.UnionProfiles.OrderBy(x => x.ID))
                    sbPro.AppendFormat(inv, "U:{0}|{1}|", up.ID, up.LA_DOAN_VIEN);
                foreach (var tp in e.TaxProfiles.OrderBy(x => x.ID))
                    sbPro.AppendFormat(inv, "T:{0}|{1}|{2}|{3}|{4}|", tp.ID, tp.IS_CU_TRU, tp.CO_UY_QUYEN_QUYET_TOAN, tp.PHUONG_PHAP_KHAU_TRU, tp.CAM_KET_08_NAM);
                sbPro.AppendFormat(inv, "D:{0}|", string.Join(",", e.ActiveDependents.Select(d => d.ID).OrderBy(id => id)));

                sbAtt.AppendFormat(inv, "E:{0}|{1}|{2}|", e.Manv, e.AttendanceDays.Count, e.YtdOvertimeHoursPrior);
                foreach (var d in e.AttendanceDays)
                    sbAtt.AppendFormat(inv, "A:{0}|{1}|{2}|{3}|{4}|{5}|{6}|", d.IDBANGCONGCT, d.LANTINH_ID_HIENHANH, d.DU_DIEUKIEN_CHOT, d.NGAYCONG, d.NGAYPHEP, d.GIAY_OT_XAC_NHAN, d.GIAY_DEM_TRONG_GIO_THUONG);
                foreach (var sl in e.OtSlices)
                    sbAtt.AppendFormat(inv, "O:{0}|{1}|{2}|", sl.IDBANGCONGCT, sl.IDLANTINH, sl.GIAY_OT_XAC_NHAN);

                sbOcc.AppendFormat(inv, "E:{0}|", e.Manv);
                foreach (var a in e.Allowances.OrderBy(x => x.IDPC))
                    sbOcc.AppendFormat(inv, "PC:{0}|{1}|{2}|{3}|{4}|{5}|", a.IDPC, a.SOTIEN, a.CACH_TINH, a.TINH_BHXH, a.TINH_THUE, a.SO_TIEN_MIEN_THUE);
                foreach (var adv in e.Advances.OrderBy(x => x.IDUL))
                    sbOcc.AppendFormat(inv, "UL:{0}|{1}|", adv.IDUL, adv.SOTIENUNG);
                foreach (var r in e.RewardsAndDisciplines.OrderBy(x => x.SOQUYETDINH))
                    sbOcc.AppendFormat(inv, "KT:{0}|{1}|{2}|{3}|", r.SOQUYETDINH, r.LOAI, r.SOTIEN, r.LOAI_KHOAN);
            }

            return new PayrollInputFingerprint
            {
                PoliciesHash = Sha256(sbPol.ToString()),
                ContractsHash = Sha256(sbCon.ToString()),
                ProfilesHash = Sha256(sbPro.ToString()),
                AttendanceHash = Sha256(sbAtt.ToString()),
                OccurrencesHash = Sha256(sbOcc.ToString())
            };
        }

        private static string Sha256(string input)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? ""));
                var sb = new StringBuilder(bytes.Length * 2);
                foreach (byte b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}

