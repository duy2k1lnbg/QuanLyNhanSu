using System;
using System.Collections.Generic;
using System.Linq;

namespace Bu.CLASS_PAYROLL
{
    /// <summary>Gom quy tắc làm tròn tiền tệ về một chỗ (Phần 5 §7.2 & Phần 6 D7).</summary>
    public static class Money
    {
        public static decimal Round(decimal value, int decimals = 2, MidpointRounding mode = MidpointRounding.ToEven)
        {
            return Math.Round(value, decimals, mode);
        }

        public static decimal Round(decimal value, PeriodPolicies policies)
        {
            if (policies == null) return Math.Round(value, 2, MidpointRounding.ToEven);
            return Math.Round(value, policies.RoundingDecimals, policies.RoundingMode);
        }
    }

    /// <summary>
    /// Gom toàn bộ quy tắc nhận diện/phân loại phụ cấp về một chỗ (Phần 5 §7.2 & Phần 6 D8).
    /// Ưu tiên cột cấu hình từ danh mục <c>TB_PHUCAP</c> (<c>NHOM</c>, <c>TINH_BHXH</c>, <c>TINH_THUE</c>, <c>MUC_MIEN_THUE_THANG</c>);
    /// nếu chưa khai báo (schema cũ trước V1_52) thì giữ nguyên quy tắc suy theo tên hiện hành.
    /// </summary>
    public static class AllowanceClassifier
    {
        public const string GroupChuyenCan = "CHUYEN_CAN";
        public const string GroupAnCa = "AN_CA";
        public const string GroupTrachNhiem = "TRACH_NHIEM";
        public const string GroupKhac = "KHAC";

        public static string ClassifyGroup(string tenPc, string explicitGroup = null)
        {
            if (!string.IsNullOrWhiteSpace(explicitGroup))
                return explicitGroup.Trim().ToUpperInvariant();

            string nameLower = (tenPc ?? "").ToLowerInvariant();
            if (nameLower.Contains("chuyên cần") || nameLower.Contains("chuyen can"))
                return GroupChuyenCan;
            if (nameLower.Contains("ăn ca") || nameLower.Contains("an ca") || nameLower.Contains("tiền ăn") || nameLower.Contains("cơm"))
                return GroupAnCa;
            if (nameLower.Contains("trách nhiệm") || nameLower.Contains("chức vụ") || nameLower.Contains("thâm niên"))
                return GroupTrachNhiem;
            return GroupKhac;
        }

        public static bool IsChuyenCan(AllowanceItemInput a)
        {
            if (a == null) return false;
            if (!string.IsNullOrWhiteSpace(a.NHOM))
                return string.Equals(a.NHOM.Trim(), GroupChuyenCan, StringComparison.OrdinalIgnoreCase);
            return a.TENPC != null && (a.TENPC.ToLowerInvariant().Contains("chuyên cần") || a.TENPC.ToLowerInvariant().Contains("chuyen can"));
        }

        public static bool IsAnCa(AllowanceItemInput a)
        {
            if (a == null) return false;
            if (!string.IsNullOrWhiteSpace(a.NHOM))
                return string.Equals(a.NHOM.Trim(), GroupAnCa, StringComparison.OrdinalIgnoreCase);
            if (a.TENPC == null) return false;
            string n = a.TENPC.ToLowerInvariant();
            return n.Contains("ăn ca") || n.Contains("an ca") || n.Contains("tiền ăn") || n.Contains("cơm trưa") || n.Contains("cơm");
        }

        public static AllowanceItemInput CreateInput(
            decimal idpc,
            string tenpc,
            decimal soTien,
            string cachTinh,
            string explicitGroup,
            int? explicitTinhBhxh,
            int? explicitTinhThue,
            decimal? explicitMienThueThang,
            decimal policyMealExemptionCap,
            DateTime? tuNgay = null,
            DateTime? denNgay = null)
        {
            string group = ClassifyGroup(tenpc, explicitGroup);
            int tinhBhxh = explicitTinhBhxh ?? (group == GroupTrachNhiem ? 1 : 0);
            int tinhThue = explicitTinhThue ?? 1;

            decimal? mienThue;
            if (explicitMienThueThang.HasValue)
            {
                mienThue = Math.Min(soTien, Math.Max(0m, explicitMienThueThang.Value));
            }
            else if (tinhThue == 0)
            {
                mienThue = soTien;
            }
            else if (group == GroupAnCa)
            {
                mienThue = Math.Min(soTien, policyMealExemptionCap);
            }
            else
            {
                mienThue = 0m;
            }

            return new AllowanceItemInput
            {
                IDPC = idpc,
                TENPC = tenpc,
                SOTIEN = soTien,
                CACH_TINH = cachTinh,
                NHOM = group,
                TINH_BHXH = tinhBhxh,
                TINH_THUE = tinhThue,
                SO_TIEN_MIEN_THUE = mienThue,
                SOURCE_NVPC_ID = idpc,
                TU_NGAY = tuNgay,
                DEN_NGAY = denNgay
            };
        }
    }

    /// <summary>
    /// Gom phân loại khen thưởng / khấu trừ / phạt kỷ luật (Điều 127 BLLĐ 2019) về một chỗ (Phần 5 §7.2 & Phần 6 D8).
    /// </summary>
    public static class DeductionClassifier
    {
        public const string TypeKhenThuong = "KHEN_THUONG";
        public const string TypeKhauTru = "KHAU_TRU";
        public const string TypeKyLuatKhongTru = "KY_LUAT_KHONG_TRU";
        public const string TypeTruyLinh = "TRUY_LINH";
        public const string TypeTruyThu = "TRUY_THU";

        public static bool IsDisciplinaryFine(RewardDisciplineInput r)
        {
            if (r == null) return false;
            if (!string.IsNullOrWhiteSpace(r.LOAI_KHOAN))
            {
                return string.Equals(r.LOAI_KHOAN.Trim(), TypeKyLuatKhongTru, StringComparison.OrdinalIgnoreCase);
            }
            string text = ((r.LYDO ?? "") + " " + (r.SOQUYETDINH ?? "")).ToLowerInvariant();
            return text.Contains("kỷ luật") || text.Contains("vi phạm nội quy") || text.Contains("phạt vi phạm");
        }
    }

    /// <summary>
    /// Hàm tính lương thuần trong bộ nhớ (Phần 5): không đụng CSDL, chỉ chạy toán trên
    /// <see cref="EmployeePeriodData"/> và <see cref="PeriodPolicies"/>, kèm các hàm con dễ test riêng lẻ.
    /// </summary>
    public sealed class PayrollCalculator
    {
        private readonly IOtComplianceEngine _otEngine;
        private readonly IInsuranceEngine _insuranceEngine;
        private readonly IUnionEngine _unionEngine;
        private readonly ITaxEngine _taxEngine;

        public PayrollCalculator(
            IOtComplianceEngine otEngine = null,
            IInsuranceEngine insuranceEngine = null,
            IUnionEngine unionEngine = null,
            ITaxEngine taxEngine = null)
        {
            _otEngine = otEngine ?? new OtComplianceEngine();
            _insuranceEngine = insuranceEngine ?? new InsuranceEngine();
            _unionEngine = unionEngine ?? new UnionEngine();
            _taxEngine = taxEngine ?? new TaxEngine();
        }

        /// <summary>Chuyển từ dữ liệu nạp theo lô (Phần 4) sang đầu vào tính toán chuẩn và chạy phép tính thuần.</summary>
        public PayrollCalculationResult Calculate(EmployeePeriodData emp, PeriodPolicies policies, int period, decimal? runId = null)
        {
            if (emp == null) throw new ArgumentNullException(nameof(emp));
            if (policies == null) throw new ArgumentNullException(nameof(policies));

            var input = BuildInputFromPeriodData(emp, policies, period);
            var insProfile = emp.SingleInsuranceProfile ?? throw new ArgumentNullException(nameof(emp.SingleInsuranceProfile));
            var unionProfile = emp.SingleUnionProfile ?? throw new ArgumentNullException(nameof(emp.SingleUnionProfile));
            var taxProfile = emp.SingleTaxProfile ?? throw new ArgumentNullException(nameof(emp.SingleTaxProfile));
            var region = policies.GetRegionOrDefault(insProfile.VUNG_LUONG);

            return CalculateFromInput(
                input,
                policies,
                region,
                insProfile,
                unionProfile,
                taxProfile,
                emp.ActiveDependents,
                runId,
                emp);
        }

        /// <summary>Dựng <see cref="EmployeePayrollInput"/> thuần từ <see cref="EmployeePeriodData"/> (không gọi DB).</summary>
        public static EmployeePayrollInput BuildInputFromPeriodData(EmployeePeriodData emp, PeriodPolicies policies, int period)
        {
            var salaryPolicy = policies.SalaryPolicy;
            decimal standardDays = ResolveStandardDays(emp, salaryPolicy);
            int year = period / 100;
            int month = period % 100;

            var publishedDays = emp.AttendanceDays.Where(d => d.LANTINH_ID_HIENHANH.HasValue).ToList();
            decimal totalPaidDays = publishedDays.Sum(d => d.NGAYCONG);
            decimal leaveDays = publishedDays.Sum(d => d.NGAYPHEP);
            decimal publishedOtSec = publishedDays.Sum(d => d.GIAY_OT_XAC_NHAN);
            decimal publishedNightSec = publishedDays.Sum(d => d.GIAY_DEM_TRONG_GIO_THUONG);
            decimal nightStdSec = policies.NightShiftStandardSeconds > 0m ? policies.NightShiftStandardSeconds : 28800m;

            decimal baseSalary = emp.BaseSalary ?? 0m;
            var input = new EmployeePayrollInput
            {
                MANV = emp.Manv,
                HOTEN = emp.HoTen,
                MAKYCONG = period,
                NAM = year,
                THANG = month,
                BaseSalary = baseSalary,
                StandardDaysMonth = standardDays,
                ActualDaysWorked = totalPaidDays,
                LeaveDaysWithPay = leaveDays,
                NightShiftDays = Math.Round(publishedNightSec / nightStdSec, 2),
                PublishedOtSeconds = publishedOtSec,
                PublishedNightSeconds = publishedNightSec,
                AttendanceUnpublishedDays = emp.AttendanceDays.Count(d => !d.LANTINH_ID_HIENHANH.HasValue),
                AttendanceUnresolvedAnomalies = emp.AttendanceDays.Count(d => d.LANTINH_ID_HIENHANH.HasValue && d.DU_DIEUKIEN_CHOT == 0),
                Allowances = emp.Allowances.ToList(),
                Advances = emp.Advances.ToList(),
                RewardsAndDisciplines = emp.RewardsAndDisciplines.ToList(),
                YtdOvertimeHoursPrior = emp.YtdOvertimeHoursPrior,
                ExtendedOtEligible = emp.ExtendedOtEligible,
                EmployeeOtConsent = emp.EmployeeOtConsent,
                OtNotificationFiled = emp.OtNotificationFiled
            };

            input.AttendanceSources = publishedDays
                .OrderBy(d => d.NGAY)
                .Select(d => new PayrollDetailSourceDto
                {
                    MANV = emp.Manv,
                    SOURCE_TYPE = "BANGCONG",
                    SOURCE_BCCT_ID = d.IDBANGCONGCT,
                    SOURCE_CONG_LANTINH_ID = d.LANTINH_ID_HIENHANH,
                    WEIGHT_QUANTITY = d.NGAYCONG
                }).ToList();

            // Tính tiền các phân đoạn OT từ quy định đã công bố
            if (emp.OtSlices.Count > 0)
            {
                var otSalaryPolicy = policies.PeriodStartSalaryPolicy ?? salaryPolicy;
                decimal otBase = ResolveOtSalaryBase(baseSalary, emp.Allowances, salaryPolicy);
                decimal otStdDays = ResolveStandardDays(emp, otSalaryPolicy);
                decimal otHourlyRate = Math.Round(otBase / otStdDays, 2) / otSalaryPolicy.SO_GIO_CHUAN_NGAY;

                foreach (var slice in emp.OtSlices)
                {
                    var matched = PayrollValidator.MatchOtRules(policies.PublishedOtRules, slice);
                    if (matched.Count != 1)
                    {
                        throw new PayrollIssueException(PayrollIssueCatalog.MissingOtRule(
                            slice.BATDAU_LUC,
                            PayrollValidator.LoaiNgayText(slice.LOAI_NGAY),
                            slice.LA_BAN_DEM == 1,
                            matched.Count));
                    }
                    var rule = matched[0];
                    decimal hours = slice.GIAY_OT_XAC_NHAN / 3600m;
                    input.Overtimes.Add(new OvertimeItemInput
                    {
                        SOURCE_BCCT_ID = slice.IDBANGCONGCT,
                        SOURCE_CONG_LANTINH_ID = slice.IDLANTINH,
                        POLICY_OT_ID = rule.ID,
                        SOGIO = hours,
                        HESOTC = rule.HESO_CHINHTHUC,
                        DONGIATC = otHourlyRate,
                        SOTIENTC = Money.Round(hours * otHourlyRate * rule.HESO_CHINHTHUC, policies)
                    });
                }
            }

            return input;
        }

        public static decimal ResolveStandardDays(EmployeePeriodData emp, SalaryPolicyDto salaryPolicy)
        {
            if (salaryPolicy == null) return 26m;
            if (emp != null
                && string.Equals(salaryPolicy.CACH_TINH_CONG_CHUAN, "THEO_LICH", StringComparison.OrdinalIgnoreCase)
                && emp.ScheduledWorkDaysInPeriod > 0)
            {
                return emp.ScheduledWorkDaysInPeriod;
            }
            return salaryPolicy.SO_CONG_CHUAN_THANG;
        }

        public static decimal ResolveOtSalaryBase(decimal baseSalary, IList<AllowanceItemInput> allowances, SalaryPolicyDto salaryPolicy)
        {
            if (salaryPolicy != null && string.Equals(salaryPolicy.CAN_CU_DON_GIA_OT, "LUONG_THUC_TRA", StringComparison.OrdinalIgnoreCase))
            {
                decimal fixedAllowances = (allowances ?? new List<AllowanceItemInput>())
                    .Where(a => a.TINH_BHXH == 1)
                    .Sum(a => a.SOTIEN);
                return baseSalary + fixedAllowances;
            }
            return baseSalary;
        }

        /// <summary>Hàm tính chính trên <see cref="EmployeePayrollInput"/> (tương thích 100% với các test hiện có).</summary>
        public PayrollCalculationResult CalculateFromInput(
            EmployeePayrollInput input,
            PeriodPolicies policies,
            InsuranceRegionDto region,
            EmployeeInsuranceProfileDto insProfile,
            EmployeeUnionProfileDto unionProfile,
            EmployeeTaxProfileDto taxProfile,
            List<DependentDto> dependents,
            decimal? runId = null,
            EmployeePeriodData periodEmp = null)
        {
            var salaryPolicy = policies.SalaryPolicy;
            var insurancePolicy = policies.InsurancePolicy;
            var unionPolicy = policies.UnionPolicy;
            var taxPolicy = policies.TaxPolicy;
            var monthTaxBrackets = policies.MonthTaxBrackets;

            var res = new PayrollCalculationResult
            {
                MANV = input.MANV,
                MAKYCONG = input.MAKYCONG
            };

            // Chốt an toàn cho đầu vào tự dựng trực tiếp trong test (khi không đi qua PayrollValidator)
            VerifyAttendanceSafety(input);

            // 1. Lương thời gian, ngày phép, phụ cấp làm đêm (hỗ trợ D1 công chuẩn, D2 chia đoạn lương giữa tháng, D10 công đêm)
            var wage = CalculateRegularAndNightWage(input, policies, periodEmp, res);

            // 2. Phụ cấp hợp đồng (hỗ trợ D3a căn cứ BHXH không chia tỷ lệ, D8 phân loại từ danh mục)
            var allowances = CalculateAllowances(input, policies, wage.StandardDays, res);

            // 3. Tăng ca & tuân thủ giờ OT (hỗ trợ D4a miễn thuế OT, D9 giới hạn từ chính sách)
            var ot = CalculateOvertime(input, policies, wage.HourlyRate, res);

            // 4. Khen thưởng & khấu trừ phát sinh (hỗ trợ D8 phân loại, Phần 7 cờ BHXH/Thuế)
            var occurrences = CalculateRewardsAndDeductions(input, policies, res);

            // 5. Tổng thu nhập (Gross)
            res.GrossEarnings = wage.StandardWage + wage.LeaveWage + wage.NightWageAllowance
                              + allowances.TotalAllowances + ot.TotalOtPayment + occurrences.TotalRewards;

            // 6. Bảo hiểm bắt buộc (hỗ trợ D3a, D3b quy tắc 14 ngày, D3c tách BHYT khỏi cờ BHXH)
            decimal contractualInsuranceBase = input.BaseSalary + allowances.InsuranceAllowancesBase + occurrences.InsuranceRewardsBase;
            bool skipInsuranceBy14DayRule = insurancePolicy.AP_DUNG_QUY_TAC_14_NGAY == 1
                && periodEmp != null
                && periodEmp.UnpaidOrBhxhLeaveDays >= 14m;

            var effectiveInsProfile = skipInsuranceBy14DayRule
                ? new EmployeeInsuranceProfileDto
                {
                    ID = insProfile.ID,
                    MANV = insProfile.MANV,
                    VUNG_LUONG = insProfile.VUNG_LUONG,
                    THAM_GIA_BHXH = 0,
                    THAM_GIA_BHYT = 0,
                    THAM_GIA_BHTN = 0,
                    THAM_GIA_TNLD_BNN = 0,
                    HUONG_TY_LE_TNLD_UU_DAI = insProfile.HUONG_TY_LE_TNLD_UU_DAI,
                    LUONG_DONG_BHXH_RIENG = insProfile.LUONG_DONG_BHXH_RIENG,
                    NGAY_BAT_DAU = insProfile.NGAY_BAT_DAU,
                    NGAY_KET_THUC = insProfile.NGAY_KET_THUC,
                    TRANG_THAI = insProfile.TRANG_THAI
                }
                : insProfile;

            var insTrace = CalculateInsurance(input, contractualInsuranceBase, insurancePolicy, region, effectiveInsProfile, policies);
            res.InsuranceTrace = insTrace;
            res.InsuranceEmployee = insTrace.TONG_BH_NLD;
            res.InsuranceEmployer = insTrace.TONG_BH_NSDLD;

            // 7. Công đoàn
            var unionTrace = CalculateUnion(input, insTrace.LUONG_DONG_BHXH_AP_DUNG, unionPolicy, unionProfile, insurancePolicy.MUC_THAM_CHIEU, policies);
            res.UnionTrace = unionTrace;
            res.UnionEmployee = unionTrace.TIEN_DOAN_PHI_NLD;
            res.UnionEmployer = unionTrace.TIEN_KPCD_NSDLD;

            // 8. Thuế TNCN (hỗ trợ D4b khấu trừ 10% & cam kết 08, D4c thuế suất không cư trú từ chính sách)
            decimal grossTaxable = wage.StandardWage + wage.LeaveWage + allowances.TaxableAllowances
                                 + (ot.Compliance.TAXABLE_EXCESS_PAYMENT ?? 0m) + occurrences.TaxableRewards;

            var taxCalc = CalculateTax(input, grossTaxable, dependents?.Count ?? 0, insTrace.TONG_BH_NLD, policies, taxProfile);
            res.TaxTrace = taxCalc;
            res.TaxTraces = taxCalc.BracketTraces;
            res.TaxWithheld = taxCalc.TotalTax;

            // 9. Tạm ứng & Thực lĩnh (hỗ trợ D6 chuyển phần tạm ứng vượt thực lĩnh sang kỳ sau)
            decimal rawAdvances = input.Advances.Sum(a => a.SOTIENUNG);
            decimal netBeforeAdvances = res.GrossEarnings - res.InsuranceEmployee - res.UnionEmployee - res.TaxWithheld - occurrences.TotalDeductions;
            decimal appliedAdvances = rawAdvances;
            decimal carryOverAdvance = 0m;

            if (salaryPolicy.CHUYEN_AM_SANG_KY_SAU == 1 && rawAdvances > 0m && netBeforeAdvances < rawAdvances)
            {
                appliedAdvances = Math.Max(0m, netBeforeAdvances);
                carryOverAdvance = rawAdvances - appliedAdvances;
            }

            res.NetPay = netBeforeAdvances - appliedAdvances;
            res.CarryOverAdvanceNextPeriod = carryOverAdvance;

            // 10. Tổng chi phí NSDLĐ
            res.TotalEmployerCost = res.GrossEarnings + res.InsuranceEmployer + res.UnionEmployer;

            // 11. Các chỉ số tóm tắt ghi TB_BANGLUONG
            res.CongChuan = wage.StandardDays;
            res.CongThucTe = input.ActualDaysWorked;
            res.CongLamNgay = Math.Max(0m, input.ActualDaysWorked - input.NightShiftDays);
            res.CongLamDem = input.NightShiftDays;
            res.TongCong = res.GrossEarnings;
            res.DailyRate = wage.DailyRate;
            res.DailyAllowance = 0m;
            res.LuongCongThucTe = wage.StandardWage + wage.LeaveWage;
            res.PhuCapCongThucTe = allowances.TotalAllowances;
            res.TienTangCa = ot.TotalOtPayment;
            res.TienChuyenCan = allowances.TienChuyenCan;
            res.TienAnCa = allowances.TienAnCa;
            res.KhoanCongKhac = wage.NightWageAllowance + occurrences.TotalRewards;
            res.TienTamUng = appliedAdvances;
            res.KhoanTruKhac = occurrences.TotalDeductions;

            return res;
        }

        private static void VerifyAttendanceSafety(EmployeePayrollInput input)
        {
            if (input.AttendanceUnpublishedDays > 0)
            {
                var issue = PayrollIssueCatalog.UnpublishedEmployeeDays(new List<DateTime>());
                issue.Detail = $"CẢNH BÁO: Phát hiện {input.AttendanceUnpublishedDays} ngày công chưa qua TimeSegmentationEngine (LANTINH_ID_HIENHANH IS NULL). Dữ liệu giờ OT/đêm chưa xác định không được tự động coi là 0.";
                issue.Manv = input.MANV;
                throw new PayrollIssueException(issue);
            }
            if (input.AttendanceUnresolvedAnomalies > 0)
            {
                var issue = PayrollIssueCatalog.AnomalyDays(new List<PayrollIssueCatalog.AnomalyDay>
                {
                    new PayrollIssueCatalog.AnomalyDay
                    {
                        Ngay = new DateTime(input.NAM > 0 ? input.NAM : 2000, input.THANG > 0 ? input.THANG : 1, 1),
                        MoTa = $"{input.AttendanceUnresolvedAnomalies} ngày chưa đủ điều kiện chốt",
                        ActionTable = "TB_CHAMCONG_BATTHUONG",
                        ActionTitle = "Xác minh bất thường công"
                    }
                });
                issue.Detail = $"CẢNH BÁO: Phát hiện {input.AttendanceUnresolvedAnomalies} ngày có bất thường chưa giải quyết (DU_DIEUKIEN_CHOT = 0).";
                issue.Manv = input.MANV;
                throw new PayrollIssueException(issue);
            }
        }

        public sealed class RegularWageBreakdown
        {
            public decimal StandardDays { get; set; }
            public decimal DailyRate { get; set; }
            public decimal HourlyRate { get; set; }
            public decimal WorkDays { get; set; }
            public decimal StandardWage { get; set; }
            public decimal LeaveWage { get; set; }
            public decimal NightWageAllowance { get; set; }
        }

        public RegularWageBreakdown CalculateRegularAndNightWage(
            EmployeePayrollInput input,
            PeriodPolicies policies,
            EmployeePeriodData periodEmp,
            PayrollCalculationResult res)
        {
            var salaryPolicy = policies.SalaryPolicy;
            decimal standardDays = input.StandardDaysMonth > 0m ? input.StandardDaysMonth : ResolveStandardDays(periodEmp, salaryPolicy);
            decimal dailyRate = Money.Round(input.BaseSalary / standardDays, policies);
            decimal workDays = Math.Max(0m, input.ActualDaysWorked - input.LeaveDaysWithPay);

            decimal standardWage;
            decimal leaveWage;

            // Phần 6 D2: Chia đoạn lương khi đổi lương giữa tháng (chỉ kích hoạt khi chính sách bật cờ CHIA_DOAN_LUONG_GIUA_THANG = 1)
            if (salaryPolicy.CHIA_DOAN_LUONG_GIUA_THANG == 1
                && periodEmp != null
                && periodEmp.EffectiveSalaries.Count > 1
                && periodEmp.AttendanceDays.Any(d => d.LANTINH_ID_HIENHANH.HasValue))
            {
                var published = periodEmp.AttendanceDays.Where(d => d.LANTINH_ID_HIENHANH.HasValue).ToList();
                decimal segWork = 0m;
                decimal segLeave = 0m;
                decimal paidAccum = 0m;

                foreach (var day in published.OrderBy(d => d.NGAY))
                {
                    decimal dayTotal = day.NGAYCONG;
                    decimal allowed = Math.Min(dayTotal, Math.Max(0m, standardDays - paidAccum));
                    if (allowed <= 0m) continue;
                    paidAccum += allowed;

                    decimal dayLeave = Math.Min(day.NGAYPHEP, allowed);
                    decimal dayWork = Math.Max(0m, allowed - dayLeave);
                    decimal segSalary = ResolveSalaryOnDate(periodEmp, day.NGAY, input.BaseSalary);
                    decimal segDaily = Money.Round(segSalary / standardDays, policies);

                    segWork += Money.Round(dayWork * segDaily, policies);
                    segLeave += Money.Round(dayLeave * segDaily, policies);
                }
                standardWage = segWork;
                leaveWage = segLeave;
            }
            else
            {
                decimal totalPaidDays = Math.Min(standardDays, workDays + input.LeaveDaysWithPay);
                decimal totalRegularWage = totalPaidDays >= standardDays
                    ? input.BaseSalary
                    : Money.Round(input.BaseSalary * (totalPaidDays / standardDays), policies);

                leaveWage = Money.Round(input.LeaveDaysWithPay * dailyRate, policies);
                standardWage = Math.Max(0m, totalRegularWage - leaveWage);
            }

            decimal hourlyRate = Money.Round(dailyRate / salaryPolicy.SO_GIO_CHUAN_NGAY, policies);
            decimal nightWageAllowance = Money.Round(input.NightShiftDays * dailyRate * salaryPolicy.HE_SO_LAM_DEM, policies);

            // Dòng chi tiết: Lương công nhật thực tế
            var standardItem = new PayrollDetailItemDto
            {
                MANV = input.MANV,
                MAKYCONG = input.MAKYCONG,
                NHOM_KHOAN_MUC = "LUONG_CHINH",
                MA_KHOAN_MUC = "LUONG_CONG_THUCTE",
                TEN_KHOAN_MUC = "Lương công nhật thực tế",
                SO_LUONG = workDays,
                DON_GIA = dailyRate,
                HE_SO = 1.0m,
                THANH_TIEN = standardWage,
                TINH_VAO_DONG_BHXH = 1,
                TINH_THUE_TNCN = 1,
                SO_TIEN_MIEN_THUE = 0m,
                SO_TIEN_CHIU_THUE = standardWage,
                CONG_THUC_DIEN_GIAI = $"Số công làm ({workDays}) * Đơn giá ngày ({dailyRate:N0})"
            };

            if (input.AttendanceSources.Count > 0)
            {
                foreach (var source in input.AttendanceSources)
                {
                    standardItem.Sources.Add(new PayrollDetailSourceDto
                    {
                        MANV = input.MANV,
                        SOURCE_TYPE = "BANGCONG",
                        SOURCE_BCCT_ID = source.SOURCE_BCCT_ID,
                        SOURCE_CONG_LANTINH_ID = source.SOURCE_CONG_LANTINH_ID,
                        WEIGHT_QUANTITY = source.WEIGHT_QUANTITY,
                        AMOUNT_CONTRIBUTED = Money.Round(source.WEIGHT_QUANTITY * dailyRate, policies)
                    });
                }
                decimal diff = standardWage - standardItem.Sources.Sum(x => x.AMOUNT_CONTRIBUTED);
                if (diff != 0m)
                    standardItem.Sources.Last().AMOUNT_CONTRIBUTED += diff;
            }
            res.DetailItems.Add(standardItem);

            // Dòng chi tiết: Lương ngày phép hưởng lương
            if (leaveWage > 0m)
            {
                res.DetailItems.Add(new PayrollDetailItemDto
                {
                    MANV = input.MANV,
                    MAKYCONG = input.MAKYCONG,
                    NHOM_KHOAN_MUC = "LUONG_CHINH",
                    MA_KHOAN_MUC = "LUONG_NGAY_PHEP",
                    TEN_KHOAN_MUC = "Lương ngày phép hưởng lương",
                    SO_LUONG = input.LeaveDaysWithPay,
                    DON_GIA = dailyRate,
                    HE_SO = 1.0m,
                    THANH_TIEN = leaveWage,
                    TINH_VAO_DONG_BHXH = 1,
                    TINH_THUE_TNCN = 1,
                    SO_TIEN_MIEN_THUE = 0m,
                    SO_TIEN_CHIU_THUE = leaveWage,
                    CONG_THUC_DIEN_GIAI = $"Số ngày phép ({input.LeaveDaysWithPay}) * Đơn giá ngày ({dailyRate:N0})"
                });
            }

            // Dòng chi tiết: Phụ cấp làm việc ban đêm
            if (nightWageAllowance > 0m)
            {
                decimal pct = Math.Round(salaryPolicy.HE_SO_LAM_DEM * 100m, 0);
                string nightLabel = salaryPolicy.DUNG_NGAY_CONG_CHUAN_DEM == 1
                    ? $"Phụ cấp làm việc ban đêm ({pct:0}%)"
                    : "Phụ cấp làm việc ban đêm (30%)";
                res.DetailItems.Add(new PayrollDetailItemDto
                {
                    MANV = input.MANV,
                    MAKYCONG = input.MAKYCONG,
                    NHOM_KHOAN_MUC = "PHU_CAP",
                    MA_KHOAN_MUC = "PHUCAP_LAM_DEM",
                    TEN_KHOAN_MUC = nightLabel,
                    SO_LUONG = input.NightShiftDays,
                    DON_GIA = dailyRate * salaryPolicy.HE_SO_LAM_DEM,
                    HE_SO = salaryPolicy.HE_SO_LAM_DEM,
                    THANH_TIEN = nightWageAllowance,
                    TINH_VAO_DONG_BHXH = 0,
                    TINH_THUE_TNCN = 1,
                    SO_TIEN_MIEN_THUE = nightWageAllowance,
                    SO_TIEN_CHIU_THUE = 0m,
                    CONG_THUC_DIEN_GIAI = $"Phụ cấp làm đêm {pct:0}% ({input.NightShiftDays} công đêm * {pct:0}% lương ngày) - Miễn thuế TNCN"
                });
            }

            return new RegularWageBreakdown
            {
                StandardDays = standardDays,
                DailyRate = dailyRate,
                HourlyRate = hourlyRate,
                WorkDays = workDays,
                StandardWage = standardWage,
                LeaveWage = leaveWage,
                NightWageAllowance = nightWageAllowance
            };
        }

        private static decimal ResolveSalaryOnDate(EmployeePeriodData emp, DateTime date, decimal fallback)
        {
            var matched = emp.EffectiveSalaries
                .Where(s => s.TU_NGAY <= date && (!s.DEN_NGAY.HasValue || s.DEN_NGAY.Value >= date))
                .OrderByDescending(s => s.TU_NGAY)
                .ThenByDescending(s => s.ID)
                .FirstOrDefault();
            return matched != null ? matched.LUONG_THANG : fallback;
        }

        public sealed class AllowanceBreakdown
        {
            public decimal TotalAllowances { get; set; }
            public decimal TaxableAllowances { get; set; }
            public decimal InsuranceAllowancesBase { get; set; }
            public decimal TienChuyenCan { get; set; }
            public decimal TienAnCa { get; set; }
        }

        public AllowanceBreakdown CalculateAllowances(EmployeePayrollInput input, PeriodPolicies policies, decimal standardDays, PayrollCalculationResult res)
        {
            var breakdown = new AllowanceBreakdown();

            foreach (var pc in input.Allowances)
            {
                decimal effectiveAmount = pc.SOTIEN;
                bool isDailyProrated = !string.IsNullOrEmpty(pc.CACH_TINH)
                    && string.Equals(pc.CACH_TINH.Trim(), "THEO_NGAY_CONG", StringComparison.OrdinalIgnoreCase)
                    && standardDays > 0m;
                if (isDailyProrated)
                {
                    effectiveAmount = Money.Round(pc.SOTIEN * (input.ActualDaysWorked / standardDays), policies);
                }

                breakdown.TotalAllowances += effectiveAmount;
                // D3a: Phụ cấp tính BHXH lấy theo mức hợp đồng (pc.SOTIEN), không chia theo ngày công thực tế.
                if (pc.TINH_BHXH == 1)
                {
                    breakdown.InsuranceAllowancesBase += pc.SOTIEN;
                }

                if (AllowanceClassifier.IsChuyenCan(pc))
                    breakdown.TienChuyenCan += effectiveAmount;
                if (AllowanceClassifier.IsAnCa(pc))
                    breakdown.TienAnCa += effectiveAmount;

                decimal rawExempt = pc.SO_TIEN_MIEN_THUE ?? (pc.TINH_THUE == 0 ? effectiveAmount : 0m);
                decimal mienThue = Math.Min(effectiveAmount, Math.Max(0m, rawExempt));
                decimal chiuThue = Math.Max(0m, effectiveAmount - mienThue);
                breakdown.TaxableAllowances += chiuThue;

                var pcItem = new PayrollDetailItemDto
                {
                    MANV = input.MANV,
                    MAKYCONG = input.MAKYCONG,
                    NHOM_KHOAN_MUC = "PHU_CAP",
                    MA_KHOAN_MUC = $"PHUCAP_{pc.IDPC}",
                    TEN_KHOAN_MUC = pc.TENPC,
                    SO_LUONG = isDailyProrated ? input.ActualDaysWorked : 1.0m,
                    DON_GIA = pc.SOTIEN,
                    HE_SO = 1.0m,
                    THANH_TIEN = effectiveAmount,
                    TINH_VAO_DONG_BHXH = pc.TINH_BHXH,
                    TINH_THUE_TNCN = pc.TINH_THUE,
                    SO_TIEN_MIEN_THUE = mienThue,
                    SO_TIEN_CHIU_THUE = chiuThue,
                    CONG_THUC_DIEN_GIAI = $"Phụ cấp hợp đồng: {pc.TENPC} ({pc.CACH_TINH ?? "CO_DINH_THANG"})"
                };

                if (pc.SOURCE_NVPC_ID.HasValue)
                {
                    pcItem.Sources.Add(new PayrollDetailSourceDto
                    {
                        MANV = input.MANV,
                        SOURCE_TYPE = "PHUCAP",
                        SOURCE_NVPC_ID = pc.IDPC,
                        WEIGHT_QUANTITY = isDailyProrated ? input.ActualDaysWorked : 1.0m,
                        AMOUNT_CONTRIBUTED = effectiveAmount
                    });
                }
                res.DetailItems.Add(pcItem);
            }

            return breakdown;
        }

        public sealed class OvertimeBreakdown
        {
            public decimal TotalOtHours { get; set; }
            public decimal TotalOtPayment { get; set; }
            public OtComplianceSnapshotDto Compliance { get; set; }
        }

        public OvertimeBreakdown CalculateOvertime(EmployeePayrollInput input, PeriodPolicies policies, decimal standardHourlyRate, PayrollCalculationResult res)
        {
            decimal totalOtHours = input.Overtimes.Sum(o => o.SOGIO);
            if (input.PublishedOtSeconds.HasValue && Math.Abs(totalOtHours * 3600m - input.PublishedOtSeconds.Value) > 0.01m)
                throw new PayrollIssueException(PayrollIssueCatalog.OtMismatch(totalOtHours, Math.Round(input.PublishedOtSeconds.Value / 3600m, 2)));

            decimal totalOtPayment = input.Overtimes.Sum(o => o.SOTIENTC);
            var limits = policies.OtLimits ?? new OtLimits();
            string otTaxMode = policies.TaxPolicy?.CACH_MIEN_THUE_OT ?? "TOAN_BO_TRONG_GIOI_HAN";
            bool ignoreComplianceStatus = policies.SalaryPolicy?.BO_TRANG_THAI_TUAN_THU_OT == 1;

            OtComplianceSnapshotDto otCompliance;
            if (_otEngine is OtComplianceEngine concreteOt)
            {
                otCompliance = concreteOt.EvaluateCompliance(
                    0, input.MANV, input.MAKYCONG, totalOtHours, input.YtdOvertimeHoursPrior,
                    totalOtPayment, standardHourlyRate,
                    input.ExtendedOtEligible, input.EmployeeOtConsent, input.OtNotificationFiled,
                    limits, otTaxMode, ignoreComplianceStatus, policies.RoundingDecimals, policies.RoundingMode);
            }
            else
            {
                otCompliance = _otEngine.EvaluateCompliance(
                    0, input.MANV, input.MAKYCONG, totalOtHours, input.YtdOvertimeHoursPrior,
                    totalOtPayment, standardHourlyRate,
                    input.ExtendedOtEligible, input.EmployeeOtConsent, input.OtNotificationFiled);
            }

            res.OtCompliance = otCompliance;
            res.ComplianceStatus = otCompliance.COMPLIANCE_STATUS;

            if (totalOtPayment > 0m)
            {
                var otItem = new PayrollDetailItemDto
                {
                    MANV = input.MANV,
                    MAKYCONG = input.MAKYCONG,
                    NHOM_KHOAN_MUC = "TANG_CA",
                    MA_KHOAN_MUC = "TIEN_TANG_CA",
                    TEN_KHOAN_MUC = "Tiền làm thêm giờ (Overtime)",
                    SO_LUONG = totalOtHours,
                    DON_GIA = standardHourlyRate,
                    HE_SO = (totalOtHours > 0m && standardHourlyRate > 0m) ? Math.Round(totalOtPayment / (totalOtHours * standardHourlyRate), 2) : 1.5m,
                    THANH_TIEN = totalOtPayment,
                    TINH_VAO_DONG_BHXH = 0,
                    TINH_THUE_TNCN = 1,
                    SO_TIEN_MIEN_THUE = otCompliance.EXEMPT_OT_PAYMENT,
                    SO_TIEN_CHIU_THUE = otCompliance.TAXABLE_EXCESS_PAYMENT,
                    CONG_THUC_DIEN_GIAI = $"Tổng {totalOtHours:0.##} giờ OT (Miễn thuế: {otCompliance.EXEMPT_OT_PAYMENT:N0}, Chịu thuế: {otCompliance.TAXABLE_EXCESS_PAYMENT:N0})"
                };

                foreach (var ot in input.Overtimes)
                {
                    otItem.Sources.Add(new PayrollDetailSourceDto
                    {
                        MANV = input.MANV,
                        SOURCE_TYPE = ot.SOURCE_BCCT_ID.HasValue ? "BANGCONG" : "TANGCA",
                        SOURCE_TC_ID = ot.SOURCE_BCCT_ID.HasValue ? (decimal?)null : ot.IDTCA,
                        SOURCE_BCCT_ID = ot.SOURCE_BCCT_ID,
                        SOURCE_CONG_LANTINH_ID = ot.SOURCE_CONG_LANTINH_ID,
                        POLICY_OT_ID = ot.POLICY_OT_ID,
                        WEIGHT_QUANTITY = ot.SOGIO,
                        AMOUNT_CONTRIBUTED = ot.SOTIENTC
                    });
                }
                res.DetailItems.Add(otItem);
            }

            return new OvertimeBreakdown
            {
                TotalOtHours = totalOtHours,
                TotalOtPayment = totalOtPayment,
                Compliance = otCompliance
            };
        }

        public sealed class OccurrenceBreakdown
        {
            public decimal TotalRewards { get; set; }
            public decimal TaxableRewards { get; set; }
            public decimal InsuranceRewardsBase { get; set; }
            public decimal TotalDeductions { get; set; }
        }

        public OccurrenceBreakdown CalculateRewardsAndDeductions(EmployeePayrollInput input, PeriodPolicies policies, PayrollCalculationResult res)
        {
            var validRewards = input.RewardsAndDisciplines.Where(r => r.LOAI == 1).ToList();
            var validDeductions = input.RewardsAndDisciplines.Where(r => r.LOAI == 2 && !DeductionClassifier.IsDisciplinaryFine(r)).ToList();

            decimal totalRewards = validRewards.Sum(r => r.SOTIEN);
            decimal taxableRewards = validRewards.Where(r => (r.TINH_THUE ?? 1) == 1).Sum(r => r.SOTIEN);
            decimal exemptRewards = Math.Max(0m, totalRewards - taxableRewards);
            decimal bhxhRewards = validRewards.Where(r => (r.TINH_BHXH ?? 0) == 1).Sum(r => r.SOTIEN);
            decimal totalDeductions = validDeductions.Sum(r => r.SOTIEN);

            if (totalRewards > 0m)
            {
                var rewardItem = new PayrollDetailItemDto
                {
                    MANV = input.MANV,
                    MAKYCONG = input.MAKYCONG,
                    NHOM_KHOAN_MUC = "KHEN_THUONG",
                    MA_KHOAN_MUC = "TIEN_KHEN_THUONG",
                    TEN_KHOAN_MUC = "Tiền khen thưởng",
                    SO_LUONG = 1.0m,
                    DON_GIA = totalRewards,
                    HE_SO = 1.0m,
                    THANH_TIEN = totalRewards,
                    TINH_VAO_DONG_BHXH = bhxhRewards > 0m ? 1 : 0,
                    TINH_THUE_TNCN = taxableRewards > 0m ? 1 : 0,
                    SO_TIEN_MIEN_THUE = exemptRewards,
                    SO_TIEN_CHIU_THUE = taxableRewards,
                    CONG_THUC_DIEN_GIAI = "Khen thưởng / khoản cộng theo quyết định đã duyệt"
                };
                foreach (var r in validRewards)
                {
                    rewardItem.Sources.Add(new PayrollDetailSourceDto
                    {
                        MANV = input.MANV,
                        SOURCE_TYPE = "KHENTHUONG_KYLUAT",
                        SOURCE_KTKL_SOQD = r.SOQUYETDINH,
                        WEIGHT_QUANTITY = 1.0m,
                        AMOUNT_CONTRIBUTED = r.SOTIEN
                    });
                }
                res.DetailItems.Add(rewardItem);
            }

            if (totalDeductions > 0m)
            {
                var disciplineItem = new PayrollDetailItemDto
                {
                    MANV = input.MANV,
                    MAKYCONG = input.MAKYCONG,
                    NHOM_KHOAN_MUC = "KHAU_TRU",
                    MA_KHOAN_MUC = "KHAU_TRU_PHAT_SINH",
                    TEN_KHOAN_MUC = "Khấu trừ phát sinh khác",
                    SO_LUONG = 1.0m,
                    DON_GIA = totalDeductions,
                    HE_SO = 1.0m,
                    THANH_TIEN = totalDeductions,
                    TINH_VAO_DONG_BHXH = 0,
                    TINH_THUE_TNCN = 0,
                    SO_TIEN_MIEN_THUE = 0m,
                    SO_TIEN_CHIU_THUE = 0m,
                    CONG_THUC_DIEN_GIAI = "Khấu trừ phát sinh theo quyết định/chứng từ đã duyệt"
                };
                foreach (var r in validDeductions)
                {
                    disciplineItem.Sources.Add(new PayrollDetailSourceDto
                    {
                        MANV = input.MANV,
                        SOURCE_TYPE = "KHENTHUONG_KYLUAT",
                        SOURCE_KTKL_SOQD = r.SOQUYETDINH,
                        WEIGHT_QUANTITY = 1.0m,
                        AMOUNT_CONTRIBUTED = r.SOTIEN
                    });
                }
                res.DetailItems.Add(disciplineItem);
            }

            return new OccurrenceBreakdown
            {
                TotalRewards = totalRewards,
                TaxableRewards = taxableRewards,
                InsuranceRewardsBase = bhxhRewards,
                TotalDeductions = totalDeductions
            };
        }

        private PayrollInsuranceTraceDto CalculateInsurance(
            EmployeePayrollInput input,
            decimal contractualInsuranceBase,
            InsurancePolicyDto policy,
            InsuranceRegionDto region,
            EmployeeInsuranceProfileDto profile,
            PeriodPolicies policies)
        {
            if (_insuranceEngine is InsuranceEngine concrete)
            {
                return concrete.CalculateInsurance(0, input.MANV, input.MAKYCONG, contractualInsuranceBase, policy, region, profile, policies.RoundingDecimals, policies.RoundingMode);
            }
            return _insuranceEngine.CalculateInsurance(0, input.MANV, input.MAKYCONG, contractualInsuranceBase, policy, region, profile);
        }

        private PayrollUnionTraceDto CalculateUnion(
            EmployeePayrollInput input,
            decimal insuranceBase,
            UnionPolicyDto policy,
            EmployeeUnionProfileDto profile,
            decimal statutoryBase,
            PeriodPolicies policies)
        {
            if (_unionEngine is UnionEngine concrete)
            {
                return concrete.CalculateUnion(0, input.MANV, input.MAKYCONG, insuranceBase, policy, profile, statutoryBase, policies.RoundingDecimals, policies.RoundingMode);
            }
            return _unionEngine.CalculateUnion(0, input.MANV, input.MAKYCONG, insuranceBase, policy, profile, statutoryBase);
        }

        private TaxCalculationResult CalculateTax(
            EmployeePayrollInput input,
            decimal grossTaxable,
            int dependentCount,
            decimal insuranceDeduction,
            PeriodPolicies policies,
            EmployeeTaxProfileDto taxProfile)
        {
            bool isResident = taxProfile.IS_CU_TRU == 1;
            if (_taxEngine is TaxEngine concrete)
            {
                return concrete.CalculateMonthlyTax(
                    0, input.MANV, input.MAKYCONG, grossTaxable, dependentCount, insuranceDeduction,
                    policies.TaxPolicy, policies.MonthTaxBrackets, isResident,
                    taxProfile.PHUONG_PHAP_KHAU_TRU,
                    taxProfile.CAM_KET_08_NAM.HasValue && taxProfile.CAM_KET_08_NAM.Value == input.NAM,
                    policies.NonResidentTaxRate,
                    policies.RoundingDecimals,
                    policies.RoundingMode);
            }
            return _taxEngine.CalculateMonthlyTax(
                0, input.MANV, input.MAKYCONG, grossTaxable, dependentCount, insuranceDeduction,
                policies.TaxPolicy, policies.MonthTaxBrackets, isResident);
        }
    }
}

