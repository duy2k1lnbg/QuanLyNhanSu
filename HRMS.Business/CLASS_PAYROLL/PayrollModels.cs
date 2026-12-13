using System;
using System.Collections.Generic;

namespace Bu.CLASS_PAYROLL
{
    public class SalaryPolicyDto
    {
        public decimal ID { get; set; }
        public string MA_CHINH_SACH { get; set; }
        public string TEN_CHINH_SACH { get; set; }
        public DateTime NGAY_HIEU_LUC { get; set; }
        public DateTime? NGAY_HET_HIEU_LUC { get; set; }
        public decimal SO_CONG_CHUAN_THANG { get; set; }
        public decimal SO_GIO_CHUAN_NGAY { get; set; }
        public decimal HE_SO_LAM_DEM { get; set; }
        public string TRANG_THAI { get; set; }
        // Phần 6 (V1_53) — mặc định giữ nguyên hành vi cũ
        public string CACH_TINH_CONG_CHUAN { get; set; } = "CO_DINH";
        public string CAN_CU_DON_GIA_OT { get; set; } = "LUONG_HD";
        public int? CHIA_DOAN_LUONG_GIUA_THANG { get; set; }
        public int? DUNG_CHINH_SACH_OT_CUOI_KY { get; set; }
        public int? DUNG_NGAY_CONG_CHUAN_DEM { get; set; }
        public int? LAM_TRON_DEN_DONG { get; set; }
        public int? CHUYEN_AM_SANG_KY_SAU { get; set; }
        public decimal? OT_GIOI_HAN_THANG { get; set; }
        public decimal? OT_GIOI_HAN_NAM { get; set; }
        public decimal? OT_GIOI_HAN_NAM_MO_RONG { get; set; }
        public int? BO_TRANG_THAI_TUAN_THU_OT { get; set; }
    }

    public class InsurancePolicyDto
    {
        public decimal ID { get; set; }
        public string MA_CHINH_SACH { get; set; }
        public string TEN_CHINH_SACH { get; set; }
        public DateTime NGAY_HIEU_LUC { get; set; }
        public DateTime? NGAY_HET_HIEU_LUC { get; set; }
        public decimal MUC_THAM_CHIEU { get; set; }
        public decimal TY_LE_BHXH_NLD { get; set; }
        public decimal TY_LE_BHYT_NLD { get; set; }
        public decimal TY_LE_BHTN_NLD { get; set; }
        public decimal TY_LE_BHXH_NSDLD { get; set; }
        public decimal TY_LE_BHYT_NSDLD { get; set; }
        public decimal TY_LE_BHTN_NSDLD { get; set; }
        public decimal TY_LE_TNLD_BNN_NSDLD { get; set; }
        public decimal TY_LE_TNLD_BNN_UU_DAI { get; set; }
        public int AP_DUNG_TRAN_BHXH_BHYT { get; set; }
        public int AP_DUNG_TRAN_BHTN { get; set; }
        public string TRANG_THAI { get; set; }
        // Phần 6 (D3b) — mặc định 0 giữ nguyên hành vi cũ cho tới khi kế toán bật
        public int? AP_DUNG_QUY_TAC_14_NGAY { get; set; }
    }

    public class InsuranceRegionDto
    {
        public decimal ID { get; set; }
        public decimal POLICY_BHXH_ID { get; set; }
        public int VUNG_LUONG { get; set; }
        public decimal LUONG_TOI_THIEU_THANG { get; set; }
        public decimal LUONG_TOI_THIEU_GIO { get; set; }
        public decimal HE_SO_SAN_DOANH_NGHIEP { get; set; }
    }

    public class UnionPolicyDto
    {
        public decimal ID { get; set; }
        public string MA_CHINH_SACH { get; set; }
        public string TEN_CHINH_SACH { get; set; }
        public DateTime NGAY_HIEU_LUC { get; set; }
        public DateTime? NGAY_HET_HIEU_LUC { get; set; }
        public decimal TY_LE_DOAN_PHI_NLD { get; set; }
        public decimal CAP_PERCENT_STATUTORY_BASE_SALARY { get; set; }
        public decimal KINH_PHI_CONG_DOAN_NSDLD { get; set; }
        public string TRANG_THAI { get; set; }
    }

    public class TaxPolicyDto
    {
        public decimal ID { get; set; }
        public string MA_CHINH_SACH { get; set; }
        public string TEN_CHINH_SACH { get; set; }
        public int TAX_YEAR { get; set; }
        public DateTime NGAY_HIEU_LUC { get; set; }
        public DateTime? NGAY_HET_HIEU_LUC { get; set; }
        public decimal GIAM_TRU_BAN_THAN_THANG { get; set; }
        public decimal GIAM_TRU_PHU_THUOC_THANG { get; set; }
        public decimal GIAM_TRU_BAN_THAN_NAM { get; set; }
        public decimal GIAM_TRU_PHU_THUOC_NAM { get; set; }
        public decimal MUC_MIEN_THUE_AN_CA { get; set; } = 730000m;
        public string TRANG_THAI { get; set; }
        // Phần 6 (V1_53) — mặc định giữ nguyên hành vi cũ
        public string CACH_MIEN_THUE_OT { get; set; } = "TOAN_BO_TRONG_GIOI_HAN";
        public decimal? THUE_SUAT_KHONG_CU_TRU { get; set; } = 0.20m;
        public decimal? NGUONG_KHAU_TRU_10 { get; set; } = 2000000m;
        public decimal? THUE_SUAT_KHAU_TRU_10 { get; set; } = 0.10m;
    }

    public class TaxBracketDto
    {
        public decimal ID { get; set; }
        public decimal POLICY_THUE_ID { get; set; }
        public int TAX_YEAR { get; set; }
        public string PERIOD_TYPE { get; set; } // 'MONTH' or 'YEAR'
        public int BAC_THUE { get; set; }
        public decimal CAN_DUOI { get; set; }
        public decimal? CAN_TREN { get; set; }
        public decimal THUE_SUAT { get; set; }
    }

    public class EmployeeInsuranceProfileDto
    {
        public decimal ID { get; set; }
        public decimal MANV { get; set; }
        public int VUNG_LUONG { get; set; }
        public int THAM_GIA_BHXH { get; set; }
        public int THAM_GIA_BHYT { get; set; }
        public int THAM_GIA_BHTN { get; set; }
        public int THAM_GIA_TNLD_BNN { get; set; }
        public int HUONG_TY_LE_TNLD_UU_DAI { get; set; }
        public decimal? LUONG_DONG_BHXH_RIENG { get; set; }
        public DateTime NGAY_BAT_DAU { get; set; }
        public DateTime? NGAY_KET_THUC { get; set; }
        public string TRANG_THAI { get; set; }
        public string DATA_ORIGIN { get; set; }
    }

    public class EmployeeUnionProfileDto
    {
        public decimal ID { get; set; }
        public decimal MANV { get; set; }
        public int LA_DOAN_VIEN { get; set; }
        public DateTime NGAY_GIA_NHAP { get; set; }
        public DateTime? NGAY_KET_THUC { get; set; }
        public string TRANG_THAI { get; set; }
        public string DATA_ORIGIN { get; set; }
    }

    public class EmployeeTaxProfileDto
    {
        public decimal ID { get; set; }
        public decimal MANV { get; set; }
        public string MA_SO_THUE { get; set; }
        public int IS_CU_TRU { get; set; }
        public int CO_UY_QUYEN_QUYET_TOAN { get; set; }
        public DateTime NGAY_HIEU_LUC { get; set; }
        public DateTime? NGAY_HET_HIEU_LUC { get; set; }
        public string TRANG_THAI { get; set; }
        public string LOAI_DINH_DANH { get; set; }
        public string SO_HO_CHIEU { get; set; }
        public string CAN_CU_CU_TRU { get; set; }
        public string TRANG_THAI_HO_SO { get; set; }
        public string DATA_ORIGIN { get; set; }
        // Phần 6 (D4b) — khấu trừ 10% & cam kết 08
        public string PHUONG_PHAP_KHAU_TRU { get; set; } // LUY_TIEN | KHAU_TRU_10 | KHONG_CU_TRU
        public int? CAM_KET_08_NAM { get; set; }
    }

    public class DependentDto
    {
        public decimal ID { get; set; }
        public decimal MANV { get; set; }
        public string HO_TEN { get; set; }
        public string MOI_QUAN_HE { get; set; }
        public string CCCD { get; set; }
        public string MA_SO_THUE_NPT { get; set; }
        public DateTime? NGAY_SINH { get; set; }
        public int THANG_BAT_DAU_GIAM_TRU { get; set; } // YYYYMM
        public int? THANG_KET_THUC_GIAM_TRU { get; set; } // YYYYMM
        public string TRANG_THAI { get; set; }
        public string LOAI_GIAY_TO { get; set; }
        public string SO_GIAY_TO { get; set; }
        public string MA_DINH_DANH_CA_NHAN { get; set; }
        public string CAN_CU_GIAM_TRU { get; set; }
        public string TRANG_THAI_DANG_KY { get; set; }
        public string TINH_TRANG_HO_SO_CHUNG_MINH { get; set; }
    }

    public class OtComplianceSnapshotDto
    {
        public decimal ID { get; set; }
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public decimal MAKYCONG { get; set; }
        public decimal MONTHLY_STANDARD_LIMIT { get; set; }
        public decimal ANNUAL_STANDARD_LIMIT { get; set; }
        public decimal ANNUAL_EXTENDED_LIMIT { get; set; }
        public decimal ACTUAL_HOURS_MONTH { get; set; }
        public decimal ACTUAL_HOURS_YTD { get; set; }
        public decimal LEGAL_HOURS_MONTH { get; set; }
        public decimal EXCESS_HOURS_MONTH { get; set; }
        public int? EXTENDED_ELIGIBLE { get; set; }
        public int? EMPLOYEE_CONSENT { get; set; }
        public int? NOTIFICATION_FILED { get; set; }
        public string COMPLIANCE_STATUS { get; set; }
        public decimal? TOTAL_OT_PAYMENT { get; set; }
        public decimal? LEGAL_ALLOWED_PAYMENT { get; set; }
        public decimal? EXEMPT_OT_PAYMENT { get; set; }
        public decimal? TAXABLE_EXCESS_PAYMENT { get; set; }
    }

    public class PayrollDetailItemDto
    {
        public decimal IDBLCT { get; set; }
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public decimal MAKYCONG { get; set; }
        public string NHOM_KHOAN_MUC { get; set; }
        public string MA_KHOAN_MUC { get; set; }
        public string TEN_KHOAN_MUC { get; set; }
        public decimal SO_LUONG { get; set; }
        public decimal DON_GIA { get; set; }
        public decimal HE_SO { get; set; }
        public decimal THANH_TIEN { get; set; }
        public int TINH_VAO_DONG_BHXH { get; set; }
        public int TINH_THUE_TNCN { get; set; }
        public decimal? SO_TIEN_MIEN_THUE { get; set; }
        public decimal? SO_TIEN_CHIU_THUE { get; set; }
        public string CONG_THUC_DIEN_GIAI { get; set; }
        public int IS_LEGACY { get; set; }
        public List<PayrollDetailSourceDto> Sources { get; set; } = new List<PayrollDetailSourceDto>();
    }

    public class PayrollDetailSourceDto
    {
        public decimal ID { get; set; }
        public decimal IDBLCT { get; set; }
        public decimal MANV { get; set; }
        public string SOURCE_TYPE { get; set; }
        public decimal? SOURCE_BCCT_ID { get; set; }
        public decimal? SOURCE_CONG_LANTINH_ID { get; set; }
        public decimal? POLICY_OT_ID { get; set; }
        public decimal? SOURCE_TC_ID { get; set; }
        public decimal? SOURCE_NVPC_ID { get; set; }
        public string SOURCE_KTKL_SOQD { get; set; }
        public decimal? SOURCE_UL_ID { get; set; }
        public decimal WEIGHT_QUANTITY { get; set; }
        public decimal AMOUNT_CONTRIBUTED { get; set; }
    }

    public class PayrollInsuranceTraceDto
    {
        public decimal ID { get; set; }
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public decimal MAKYCONG { get; set; }
        public decimal POLICY_BHXH_ID { get; set; }
        public decimal PROFILE_BH_ID { get; set; }
        public decimal MUC_THAM_CHIEU { get; set; }
        public int VUNG_LUONG { get; set; }
        public decimal LUONG_TOI_THIEU_VUNG { get; set; }
        public decimal LUONG_DONG_BHXH_GOC { get; set; }
        public decimal LUONG_DONG_BHXH_AP_DUNG { get; set; }
        public decimal LUONG_DONG_BHTN_AP_DUNG { get; set; }
        public decimal TY_LE_BHXH_NLD { get; set; }
        public decimal TIEN_BHXH_NLD { get; set; }
        public decimal TY_LE_BHYT_NLD { get; set; }
        public decimal TIEN_BHYT_NLD { get; set; }
        public decimal TY_LE_BHTN_NLD { get; set; }
        public decimal TIEN_BHTN_NLD { get; set; }
        public decimal TONG_BH_NLD { get; set; }
        public decimal TY_LE_BHXH_NSDLD { get; set; }
        public decimal TIEN_BHXH_NSDLD { get; set; }
        public decimal TY_LE_BHYT_NSDLD { get; set; }
        public decimal TIEN_BHYT_NSDLD { get; set; }
        public decimal TY_LE_BHTN_NSDLD { get; set; }
        public decimal TIEN_BHTN_NSDLD { get; set; }
        public decimal TY_LE_TNLD_BNN_NSDLD { get; set; }
        public decimal TIEN_TNLD_BNN_NSDLD { get; set; }
        public decimal TONG_BH_NSDLD { get; set; }
    }

    public class PayrollUnionTraceDto
    {
        public decimal ID { get; set; }
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public decimal MAKYCONG { get; set; }
        public decimal POLICY_CD_ID { get; set; }
        public decimal PROFILE_CD_ID { get; set; }
        public int LA_DOAN_VIEN { get; set; }
        public decimal LUONG_CAN_CU_DONG { get; set; }
        public decimal TY_LE_DOAN_PHI_NLD { get; set; }
        public decimal MUC_TRAN_DOAN_PHI { get; set; }
        public decimal TIEN_DOAN_PHI_NLD { get; set; }
        public decimal TY_LE_KPCD_NSDLD { get; set; }
        public decimal TIEN_KPCD_NSDLD { get; set; }
    }

    public class PayrollTaxTraceDto
    {
        public decimal ID { get; set; }
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public decimal MAKYCONG { get; set; }
        public decimal POLICY_THUE_ID { get; set; }
        public int BAC_THUE { get; set; }
        public decimal CAN_DUOI { get; set; }
        public decimal? CAN_TREN { get; set; }
        public decimal THU_NHAP_CHIU_THUE_BAC { get; set; }
        public decimal THUE_SUAT { get; set; }
        public decimal TIEN_THUE_BAC { get; set; }
    }

    public class AnnualTaxFinalizationDto
    {
        public decimal ID { get; set; }
        public decimal MANV { get; set; }
        public int TAX_YEAR { get; set; }
        public decimal POLICY_THUE_ID { get; set; }
        public decimal PROFILE_THUE_ID { get; set; }
        public int SO_THANG_LAM_VIEC { get; set; }
        public decimal TONG_THU_NHAP_CHIU_THUE { get; set; }
        public decimal GIAM_TRU_BAN_THAN { get; set; }
        public decimal GIAM_TRU_PHU_THUOC { get; set; }
        public decimal GIAM_TRU_BAO_HIEM { get; set; }
        public decimal GIAM_TRU_KHAC { get; set; }
        public decimal TONG_GIAM_TRU { get; set; }
        public decimal THU_NHAP_TINH_THUE { get; set; }
        public decimal TONG_THUE_PHAI_NOP { get; set; }
        public decimal THUE_DA_KHAU_TRU { get; set; }
        public decimal THUE_CON_PHAI_NOP { get; set; }
        public decimal THUE_NOP_THUA { get; set; }
        public string TRANG_THAI { get; set; }
        public List<AnnualTaxFinalizationBracketDto> Brackets { get; set; } = new List<AnnualTaxFinalizationBracketDto>();
    }

    public class AnnualTaxFinalizationBracketDto
    {
        public decimal ID { get; set; }
        public decimal QUYET_TOAN_ID { get; set; }
        public decimal MANV { get; set; }
        public int TAX_YEAR { get; set; }
        public int BAC_THUE { get; set; }
        public decimal CAN_DUOI { get; set; }
        public decimal? CAN_TREN { get; set; }
        public decimal THU_NHAP_CHIU_THUE_BAC { get; set; }
        public decimal THUE_SUAT { get; set; }
        public decimal TIEN_THUE_BAC { get; set; }
    }

    public class PayrollRunDto
    {
        public decimal RUN_ID { get; set; }
        public decimal MAKYCONG { get; set; }
        public int NAM { get; set; }
        public int THANG { get; set; }
        public string EXECUTION_TYPE { get; set; }
        public int TOTAL_EMPLOYEES { get; set; }
        public int SUCCESS_COUNT { get; set; }
        public int WARNING_COUNT { get; set; }
        public int ERROR_COUNT { get; set; }
        public string STATUS { get; set; }
        public string ERROR_SUMMARY { get; set; }
        public DateTime STARTED_AT { get; set; }
        public DateTime? FINISHED_AT { get; set; }
        public string EXECUTED_BY { get; set; }
    }

    public enum PolicyGroupStatus
    {
        Ready,             // Bảng tồn tại và có chính sách hiệu lực
        NoPolicyRecord,    // Bảng tồn tại nhưng rỗng
        NoEffectivePolicy, // Bảng có dữ liệu nhưng không có bản ghi nào còn hiệu lực
        ObjectNotFound,    // Bảng/View không tồn tại hoặc không có quyền (ORA-00942)
        ColumnMismatch,    // Bảng thiếu cột hoặc sai kiểu dữ liệu (ORA-00904)
        ConnectionFailed,  // Không thể kết nối cơ sở dữ liệu
        QueryFailed        // Lỗi truy vấn khác
    }

    public class PolicyGroupInspectionResult
    {
        public string GroupKey { get; set; }
        public string GroupName { get; set; }
        public string PrimaryTable { get; set; }
        public List<string> DependentTables { get; set; } = new List<string>();
        public PolicyGroupStatus Status { get; set; }
        public string StatusDisplay { get; set; }
        public string LegalReference { get; set; }
        public string ValueSummary { get; set; }
        public string EffectivePeriod { get; set; }
        public string CorrelationId { get; set; }
        public string TechnicalError { get; set; }
        public string ActionRequired { get; set; }
    }
}

