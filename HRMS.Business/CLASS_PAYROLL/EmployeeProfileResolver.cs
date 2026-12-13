using DA;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bu.CLASS_PAYROLL
{
    public interface IEmployeeProfileResolver
    {
        EmployeeInsuranceProfileDto GetInsuranceProfile(decimal manv, DateTime effectiveDate);
        EmployeeUnionProfileDto GetUnionProfile(decimal manv, DateTime effectiveDate);
        EmployeeTaxProfileDto GetTaxProfile(decimal manv, DateTime effectiveDate);
        List<DependentDto> GetActiveDependents(decimal manv, int kyCong);
    }

    public class EmployeeProfileResolver : IEmployeeProfileResolver
    {
        public EmployeeInsuranceProfileDto GetInsuranceProfile(decimal manv, DateTime effectiveDate)
        {
            using (var db = new MyEntities())
            {
                var rows = db.Database.SqlQuery<EmployeeInsuranceProfileDto>(@"
                    SELECT ID, MANV, VUNG_LUONG, THAM_GIA_BHXH, THAM_GIA_BHYT, THAM_GIA_BHTN,
                           THAM_GIA_TNLD_BNN, HUONG_TY_LE_TNLD_UU_DAI, LUONG_DONG_BHXH_RIENG,
                           NGAY_BAT_DAU, NGAY_KET_THUC, TRANG_THAI
                    FROM TB_NHANVIEN_BAOHIEM_THAM_GIA
                    WHERE MANV = :p0 AND TRANG_THAI = 'ACTIVE'
                      AND NGAY_BAT_DAU <= :p1
                      AND (NGAY_KET_THUC IS NULL OR NGAY_KET_THUC >= :p1)",
                    new OracleParameter("p0", manv),
                    new OracleParameter("p1", effectiveDate)
                ).ToList();
                return Single(rows, r => r.ID, PayrollProfileTypes.Insurance, effectiveDate);
            }
        }

        public EmployeeUnionProfileDto GetUnionProfile(decimal manv, DateTime effectiveDate)
        {
            using (var db = new MyEntities())
            {
                var rows = db.Database.SqlQuery<EmployeeUnionProfileDto>(@"
                    SELECT ID, MANV, LA_DOAN_VIEN, NGAY_GIA_NHAP, NGAY_KET_THUC, TRANG_THAI
                    FROM TB_NHANVIEN_CONG_DOAN_THAM_GIA
                    WHERE MANV = :p0 AND TRANG_THAI = 'ACTIVE'
                      AND NGAY_GIA_NHAP <= :p1
                      AND (NGAY_KET_THUC IS NULL OR NGAY_KET_THUC >= :p1)",
                    new OracleParameter("p0", manv),
                    new OracleParameter("p1", effectiveDate)
                ).ToList();
                return Single(rows, r => r.ID, PayrollProfileTypes.Union, effectiveDate);
            }
        }

        public EmployeeTaxProfileDto GetTaxProfile(decimal manv, DateTime effectiveDate)
        {
            using (var db = new MyEntities())
            {
                var rows = db.Database.SqlQuery<EmployeeTaxProfileDto>(@"
                    SELECT ID, MANV, MA_SO_THUE, IS_CU_TRU, CO_UY_QUYEN_QUYET_TOAN,
                           NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC, TRANG_THAI
                    FROM TB_NHANVIEN_THUE
                    WHERE MANV = :p0 AND TRANG_THAI = 'ACTIVE'
                      AND NGAY_HIEU_LUC <= :p1
                      AND (NGAY_HET_HIEU_LUC IS NULL OR NGAY_HET_HIEU_LUC >= :p1)",
                    new OracleParameter("p0", manv),
                    new OracleParameter("p1", effectiveDate)
                ).ToList();
                return Single(rows, r => r.ID, PayrollProfileTypes.Tax, effectiveDate);
            }
        }

        /// <summary>
        /// Đúng một hồ sơ hiệu lực: trả hồ sơ đó; không có: null (engine báo E11 và bỏ qua NV);
        /// nhiều hơn một: báo E12 (bỏ qua NV). Không bao giờ tự tạo hồ sơ – việc đó thuộc PayrollProfileGenerationService.
        /// </summary>
        private static T Single<T>(List<T> rows, Func<T, decimal> id, string profileType, DateTime effectiveDate) where T : class
        {
            if (rows.Count == 0) return null;
            if (rows.Count > 1) throw new PayrollIssueException(PayrollIssueCatalog.DuplicateProfile(profileType, effectiveDate, rows.Select(id)));
            return rows[0];
        }

        public List<DependentDto> GetActiveDependents(decimal manv, int kyCong)
        {
            try
            {
                using (var db = new MyEntities())
                {
                    return db.Database.SqlQuery<DependentDto>(@"
                        SELECT n.ID, r.MANV, n.HO_TEN, n.MOI_QUAN_HE, n.CCCD, n.MA_SO_THUE_NPT, n.NGAY_SINH,
                               r.THANG_BAT_DAU AS THANG_BAT_DAU_GIAM_TRU, r.THANG_KET_THUC AS THANG_KET_THUC_GIAM_TRU, r.TRANG_THAI
                        FROM TB_DANG_KY_GIAM_TRU_NPT r
                        JOIN TB_NGUOI_PHU_THUOC n ON n.ID = r.ID_NPT
                        WHERE r.MANV = :p0 AND r.TRANG_THAI = 'ACTIVE'
                          AND r.THANG_BAT_DAU <= :p1
                          AND (r.THANG_KET_THUC IS NULL OR r.THANG_KET_THUC >= :p1)
                        UNION
                        SELECT n.ID, n.MANV, n.HO_TEN, n.MOI_QUAN_HE, n.CCCD, n.MA_SO_THUE_NPT, n.NGAY_SINH,
                               n.THANG_BAT_DAU_GIAM_TRU, n.THANG_KET_THUC_GIAM_TRU, n.TRANG_THAI
                        FROM TB_NGUOI_PHU_THUOC n
                        WHERE n.MANV = :p0 AND n.TRANG_THAI = 'ACTIVE'
                          AND n.THANG_BAT_DAU_GIAM_TRU <= :p1
                          AND (n.THANG_KET_THUC_GIAM_TRU IS NULL OR n.THANG_KET_THUC_GIAM_TRU >= :p1)
                          AND NOT EXISTS (
                              SELECT 1 FROM TB_DANG_KY_GIAM_TRU_NPT r2
                              WHERE r2.ID_NPT = n.ID
                                AND r2.TRANG_THAI = 'ACTIVE'
                                AND r2.THANG_BAT_DAU <= :p1
                                AND (r2.THANG_KET_THUC IS NULL OR r2.THANG_KET_THUC >= :p1)
                          )",
                        new OracleParameter("p0", manv),
                        new OracleParameter("p1", kyCong)
                    ).ToList();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError($"GetActiveDependents failed: {ex.Message}");
                throw new PayrollIssueException(PayrollIssueCatalog.DependentsUnreadable(
                    Bu.CLASS_SYSTEM.ErrorHelper.ResolveUserFriendlyMessage(ex, "đọc người phụ thuộc")), ex);
            }
        }
    }
}
