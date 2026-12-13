using System;
using System.Collections.Generic;
using System.Linq;

namespace Bu.CLASS_PAYROLL
{
    /// <summary>Giới hạn giờ tăng ca luật định (gom về một chỗ cho Phần 5/6).</summary>
    public sealed class OtLimits
    {
        public decimal MonthlyStandardLimit { get; set; } = OtComplianceEngine.MONTHLY_STANDARD_LIMIT;
        public decimal AnnualStandardLimit { get; set; } = OtComplianceEngine.ANNUAL_STANDARD_LIMIT;
        public decimal AnnualExtendedLimit { get; set; } = OtComplianceEngine.ANNUAL_EXTENDED_LIMIT;

        public static OtLimits FromPolicy(SalaryPolicyDto salaryPolicy)
        {
            if (salaryPolicy == null) return new OtLimits();
            return new OtLimits
            {
                MonthlyStandardLimit = salaryPolicy.OT_GIOI_HAN_THANG ?? OtComplianceEngine.MONTHLY_STANDARD_LIMIT,
                AnnualStandardLimit = salaryPolicy.OT_GIOI_HAN_NAM ?? OtComplianceEngine.ANNUAL_STANDARD_LIMIT,
                AnnualExtendedLimit = salaryPolicy.OT_GIOI_HAN_NAM_MO_RONG ?? OtComplianceEngine.ANNUAL_EXTENDED_LIMIT
            };
        }
    }

    /// <summary>Tập chính sách kỳ đã giải quyết xong cho cả Validator và Calculator.</summary>
    public sealed class PeriodPolicies
    {
        public SalaryPolicyDto SalaryPolicy { get; set; }
        /// <summary>
        /// Chính sách lương hiệu lực ngày đầu kỳ (giữ tương thích cách tính đơn giá OT hiện hành trước Phần 6 D2/D5).
        /// Khi null thì dùng <see cref="SalaryPolicy"/>.
        /// </summary>
        public SalaryPolicyDto PeriodStartSalaryPolicy { get; set; }
        public InsurancePolicyDto InsurancePolicy { get; set; }
        public Dictionary<int, InsuranceRegionDto> InsuranceRegions { get; set; } = new Dictionary<int, InsuranceRegionDto>();
        public UnionPolicyDto UnionPolicy { get; set; }
        public TaxPolicyDto TaxPolicy { get; set; }
        public List<TaxBracketDto> MonthTaxBrackets { get; set; } = new List<TaxBracketDto>();
        public List<PublishedOtRuleDto> PublishedOtRules { get; set; } = new List<PublishedOtRuleDto>();

        /// <summary>Thuế suất người không cư trú (mặc định 0.20 = 20%, đọc từ cột chính sách ở Phần 6 D4c).</summary>
        public decimal NonResidentTaxRate { get; set; } = 0.20m;

        /// <summary>
        /// Số giây chuẩn cho 1 công đêm (trước Phần 6 D10: 28800; Phần 6 D10: SO_GIO_CHUAN_NGAY * 3600).
        /// </summary>
        public decimal NightShiftStandardSeconds { get; set; } = 28800m;

        /// <summary>Giới hạn giờ OT (mặc định 40/200/300; đọc từ chính sách ở Phần 6 D9).</summary>
        public OtLimits OtLimits { get; set; } = new OtLimits();

        /// <summary>Chế độ làm tròn (Phần 5: 2 chữ số ToEven; Phần 6 D7: cấu hình qua chính sách).</summary>
        public int RoundingDecimals { get; set; } = 2;
        public MidpointRounding RoundingMode { get; set; } = MidpointRounding.ToEven;

        public InsuranceRegionDto GetRegionOrDefault(int vungLuong)
        {
            int vung = (vungLuong >= 1 && vungLuong <= 4) ? vungLuong : 1;
            InsuranceRegionDto region;
            if (InsuranceRegions.TryGetValue(vung, out region)) return region;
            if (InsuranceRegions.TryGetValue(1, out region)) return region;
            return InsuranceRegions.Values.FirstOrDefault();
        }
    }

    public sealed class PublishedOtRuleDto
    {
        public decimal ID { get; set; }
        public string LOAICONG { get; set; }
        public int LA_BAN_DEM { get; set; }
        public int? CO_OT_BAN_NGAY_TRUOC { get; set; }
        public decimal HESO_CHINHTHUC { get; set; }
        public DateTime TU_NGAY { get; set; }
        public DateTime? DEN_NGAY { get; set; }
    }

    public sealed class PayrollPeriodHeader
    {
        public int Period { get; set; }
        public int Year => Period / 100;
        public int Month => Period % 100;
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public bool Exists { get; set; }
        public bool IsLocked { get; set; }
        public bool IsFrozen { get; set; }
        public int PublishedSlipCount { get; set; }
        public decimal AttendanceInputRev { get; set; }
        public decimal AttendancePublishRev { get; set; }
        public int TotalAttendanceDaysInPeriod { get; set; }
        public int UnpublishedDaysInPeriod { get; set; }
        public int AnomalyDaysInPeriod { get; set; }
        public bool HasOtSlicesInPeriod { get; set; }
    }

    /// <summary>Ảnh chụp số lượng chính sách khớp tại cuối kỳ (và đầu kỳ cho OT) để Validator kiểm tra thuần.</summary>
    public sealed class PeriodPolicyInspection
    {
        public List<SalaryPolicyDto> SalaryEndMatches { get; set; } = new List<SalaryPolicyDto>();
        public List<SalaryPolicyDto> SalaryStartMatches { get; set; } = new List<SalaryPolicyDto>();
        public List<InsurancePolicyDto> InsuranceMatches { get; set; } = new List<InsurancePolicyDto>();
        public List<InsuranceRegionDto> InsuranceRegions { get; set; } = new List<InsuranceRegionDto>();
        public List<UnionPolicyDto> UnionMatches { get; set; } = new List<UnionPolicyDto>();
        public List<TaxPolicyDto> TaxMatches { get; set; } = new List<TaxPolicyDto>();
        public List<TaxBracketDto> MonthTaxBrackets { get; set; } = new List<TaxBracketDto>();
    }

    public sealed class ContractPeriodRow
    {
        public decimal MANV { get; set; }
        public string SOHD { get; set; }
        public DateTime NGAYBATDAU { get; set; }
        public DateTime? NGAYKETTHUC { get; set; }
        public decimal? LUONG_THOA_THUAN { get; set; }
        public decimal? LOAIHD { get; set; }
    }

    public sealed class EffectiveSalaryRow
    {
        public decimal ID { get; set; }
        public decimal MANV { get; set; }
        public decimal LUONG_THANG { get; set; }
        public DateTime TU_NGAY { get; set; }
        public DateTime? DEN_NGAY { get; set; }
    }

    public sealed class AttendanceDayRow
    {
        public decimal IDBANGCONGCT { get; set; }
        public decimal MANV { get; set; }
        public string HOTEN { get; set; }
        public DateTime NGAY { get; set; }
        public decimal? LANTINH_ID_HIENHANH { get; set; }
        public decimal? LANTINH_INPUT_REV { get; set; }
        public decimal DU_DIEUKIEN_CHOT { get; set; }
        public decimal NGAYCONG { get; set; }
        public decimal NGAYPHEP { get; set; }
        public decimal GIAY_OT_XAC_NHAN { get; set; }
        public decimal GIAY_DEM_TRONG_GIO_THUONG { get; set; }
    }

    public sealed class AttendanceAnomalyRow
    {
        public decimal MANV { get; set; }
        public DateTime NGAY { get; set; }
        public string MA_LOI { get; set; }
        public string MO_TA { get; set; }
    }

    public sealed class PublishedOtSliceRow
    {
        public decimal MANV { get; set; }
        public decimal IDBANGCONGCT { get; set; }
        public decimal IDLANTINH { get; set; }
        public DateTime NGAY { get; set; }
        public DateTime BATDAU_LUC { get; set; }
        public string LOAI_NGAY { get; set; }
        public int LA_BAN_DEM { get; set; }
        public int CO_OT_BAN_NGAY_TRUOC { get; set; }
        public decimal GIAY_OT_XAC_NHAN { get; set; }
    }

    public sealed class NoContractEmployeeRow
    {
        public decimal MANV { get; set; }
        public string HOTEN { get; set; }
    }

    public sealed class DependentRegistrationPeriodRow
    {
        public decimal ID { get; set; }
        public decimal ID_NPT { get; set; }
        public decimal MANV { get; set; }
        public decimal THANG_BAT_DAU { get; set; }
        public decimal? THANG_KET_THUC { get; set; }
        public string TRANG_THAI { get; set; }
    }

    /// <summary>Toàn bộ dữ liệu của một nhân viên trong kỳ đã nạp theo lô.</summary>
    public sealed class EmployeePeriodData
    {
        public decimal Manv { get; set; }
        public string HoTen { get; set; }
        public decimal? IdPb { get; set; }
        public decimal? IdCv { get; set; }
        public decimal? BaseSalary { get; set; }
        public DateTime ContractStart { get; set; }
        public DateTime? ContractEnd { get; set; }
        public decimal? ContractTypeId { get; set; }
        public DateTime ProfileDate { get; set; }

        public List<ContractPeriodRow> Contracts { get; set; } = new List<ContractPeriodRow>();
        public List<EffectiveSalaryRow> EffectiveSalaries { get; set; } = new List<EffectiveSalaryRow>();
        public List<AttendanceDayRow> AttendanceDays { get; set; } = new List<AttendanceDayRow>();
        public List<AttendanceAnomalyRow> Anomalies { get; set; } = new List<AttendanceAnomalyRow>();
        public List<PublishedOtSliceRow> OtSlices { get; set; } = new List<PublishedOtSliceRow>();
        public List<AllowanceItemInput> Allowances { get; set; } = new List<AllowanceItemInput>();
        public List<AdvanceSalaryInput> Advances { get; set; } = new List<AdvanceSalaryInput>();
        public List<RewardDisciplineInput> RewardsAndDisciplines { get; set; } = new List<RewardDisciplineInput>();
        public decimal YtdOvertimeHoursPrior { get; set; }

        public List<EmployeeInsuranceProfileDto> InsuranceProfiles { get; set; } = new List<EmployeeInsuranceProfileDto>();
        public List<EmployeeUnionProfileDto> UnionProfiles { get; set; } = new List<EmployeeUnionProfileDto>();
        public List<EmployeeTaxProfileDto> TaxProfiles { get; set; } = new List<EmployeeTaxProfileDto>();
        public List<DependentDto> ActiveDependents { get; set; } = new List<DependentDto>();

        /// <summary>Số ngày có lịch làm việc trong kỳ (cho Phần 6 D1: CACH_TINH_CONG_CHUAN = THEO_LICH).</summary>
        public int ScheduledWorkDaysInPeriod { get; set; }

        /// <summary>Số ngày nghỉ không lương hoặc nghỉ hưởng BHXH trong kỳ (cho Phần 6 D3b: quy tắc 14 ngày).</summary>
        public decimal UnpaidOrBhxhLeaveDays { get; set; }

        public int? ExtendedOtEligible { get; set; } = 1;
        public int? EmployeeOtConsent { get; set; } = 1;
        public int? OtNotificationFiled { get; set; } = 1;

        public EmployeeInsuranceProfileDto SingleInsuranceProfile => InsuranceProfiles.Count == 1 ? InsuranceProfiles[0] : null;
        public EmployeeUnionProfileDto SingleUnionProfile => UnionProfiles.Count == 1 ? UnionProfiles[0] : null;
        public EmployeeTaxProfileDto SingleTaxProfile => TaxProfiles.Count == 1 ? TaxProfiles[0] : null;
    }

    /// <summary>Mã băm các nhóm dữ liệu đầu vào để phát hiện thay đổi trong lúc tính (P11).</summary>
    public sealed class PayrollInputFingerprint
    {
        public string PoliciesHash { get; set; }
        public string ContractsHash { get; set; }
        public string ProfilesHash { get; set; }
        public string AttendanceHash { get; set; }
        public string OccurrencesHash { get; set; }

        public string DescribeDifference(PayrollInputFingerprint other)
        {
            if (other == null) return "Dữ liệu đầu vào";
            var changed = new List<string>();
            if (!string.Equals(PoliciesHash, other.PoliciesHash, StringComparison.Ordinal))
                changed.Add("Chính sách lương/BHXH/công đoàn/thuế");
            if (!string.Equals(ContractsHash, other.ContractsHash, StringComparison.Ordinal))
                changed.Add("Hợp đồng hoặc mức lương hiệu lực");
            if (!string.Equals(ProfilesHash, other.ProfilesHash, StringComparison.Ordinal))
                changed.Add("Hồ sơ BHXH/công đoàn/thuế hoặc người phụ thuộc");
            if (!string.Equals(AttendanceHash, other.AttendanceHash, StringComparison.Ordinal))
                changed.Add("Dữ liệu chấm công / phân đoạn tăng ca");
            if (!string.Equals(OccurrencesHash, other.OccurrencesHash, StringComparison.Ordinal))
                changed.Add("Phụ cấp / tạm ứng / khoản phát sinh");
            return changed.Count == 0 ? null : string.Join(", ", changed);
        }
    }

    /// <summary>Ảnh chụp toàn bộ dữ liệu một kỳ tính lương (hoặc một tập NV tính bổ sung).</summary>
    public sealed class PayrollPeriodData
    {
        public PayrollPeriodHeader Header { get; set; } = new PayrollPeriodHeader();
        public PeriodPolicyInspection PolicyState { get; set; } = new PeriodPolicyInspection();
        public PeriodPolicies Policies { get; set; }
        public List<EmployeePeriodData> Employees { get; set; } = new List<EmployeePeriodData>();
        public List<NoContractEmployeeRow> NoContractEmployees { get; set; } = new List<NoContractEmployeeRow>();
        public IReadOnlyCollection<decimal> OnlyEmployees { get; set; }
        public List<DependentDto> AllPeriodDependents { get; set; } = new List<DependentDto>();
        public List<DependentRegistrationPeriodRow> AllPeriodDependentRegistrations { get; set; } = new List<DependentRegistrationPeriodRow>();
        public PayrollInputFingerprint Fingerprint { get; set; } = new PayrollInputFingerprint();
        /// <summary>Số truy vấn DB đã thực hiện trong lần nạp (để test xác nhận số truy vấn cố định).</summary>
        public int QueryCount { get; set; }
    }
}

