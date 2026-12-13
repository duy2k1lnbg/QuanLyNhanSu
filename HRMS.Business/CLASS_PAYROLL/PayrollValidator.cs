using DA;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bu.CLASS_PAYROLL
{
    /// <summary>Kết quả kiểm tra dùng chung cho cả màn hình chuẩn bị (Inspect) và PayrollEngine.</summary>
    public sealed class PayrollValidationResult
    {
        public List<PayrollIssue> PeriodIssues { get; } = new List<PayrollIssue>();
        public Dictionary<decimal, List<PayrollIssue>> EmployeeIssues { get; } = new Dictionary<decimal, List<PayrollIssue>>();
        public List<PayrollIssue> Warnings { get; } = new List<PayrollIssue>();

        public bool CanCalculate => PeriodIssues.Count == 0;
        public bool IsEmployeeSkipped(decimal manv) => EmployeeIssues.TryGetValue(manv, out var list) && list.Count > 0;
        public IEnumerable<PayrollIssue> AllEmployeeIssues => EmployeeIssues.Values.SelectMany(x => x);

        public void AddEmployeeIssue(decimal manv, string hoTen, PayrollIssue issue)
        {
            if (issue == null) return;
            issue.Manv = manv;
            if (string.IsNullOrWhiteSpace(issue.HoTen)) issue.HoTen = hoTen;
            if (!EmployeeIssues.TryGetValue(manv, out var list))
            {
                list = new List<PayrollIssue>();
                EmployeeIssues[manv] = list;
            }
            list.Add(issue);
        }
    }

    /// <summary>
    /// Bộ kiểm tra điều kiện tính lương duy nhất (Phần 3).
    /// Hàm thuần chạy trên <see cref="PayrollPeriodData"/> đã nạp, đảm bảo
    /// <see cref="PayrollReadinessService.Inspect(int, IReadOnlyCollection{decimal})"/> và
    /// <see cref="PayrollEngine.ExecutePayroll"/> luôn cho cùng một tập lỗi và tập nhân viên bị bỏ qua.
    /// </summary>
    public static class PayrollValidator
    {
        public static PayrollValidationResult Validate(PayrollPeriodData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            var result = new PayrollValidationResult();
            var h = data.Header;

            // 1. Kiểm tra cấp kỳ (PeriodIssues - BlockPeriod)
            if (!PayrollReadinessService.IsValidPeriod(h.Period))
            {
                result.PeriodIssues.Add(PayrollIssueCatalog.PeriodInvalid(h.Period));
                return result;
            }

            if (!h.Exists)
            {
                result.PeriodIssues.Add(PayrollIssueCatalog.PeriodMissing(h.Period));
            }
            else if (h.IsFrozen || h.PublishedSlipCount > 0)
            {
                result.PeriodIssues.Add(PayrollIssueCatalog.PayrollPublished(h.Period));
            }
            else if (!h.IsLocked)
            {
                result.PeriodIssues.Add(PayrollIssueCatalog.PeriodNotLocked(h.Period, h.UnpublishedDaysInPeriod, h.AnomalyDaysInPeriod));
            }

            ValidatePolicies(data, result);

            if (!h.Exists)
                return result;

            if (h.IsLocked && h.UnpublishedDaysInPeriod > 0)
            {
                result.PeriodIssues.Add(PayrollIssueCatalog.UnpublishedDays(h.Period, h.UnpublishedDaysInPeriod, true));
            }

            bool isPartial = data.OnlyEmployees != null;
            if (!isPartial && data.Employees.Count == 0)
            {
                result.PeriodIssues.Add(PayrollIssueCatalog.NoEligibleEmployees(h.Period));
            }

            // 2. Nhân viên không còn hợp đồng trong kỳ (nhưng có phiếu cũ hoặc được chọn tính bổ sung) -> E01
            foreach (var nc in data.NoContractEmployees)
            {
                result.AddEmployeeIssue(nc.MANV, nc.HOTEN, PayrollIssueCatalog.NoContract(h.Period));
            }

            // 3. Kiểm tra từng nhân viên có hợp đồng trong kỳ
            var otRules = data.Policies?.PublishedOtRules ?? new List<PublishedOtRuleDto>();
            foreach (var emp in data.Employees)
            {
                ValidateEmployee(data, emp, otRules, result);
            }

            // 4. Cảnh báo trùng người phụ thuộc liên nhân viên (không chặn tính lương)
            ValidateCrossEmployeeDependents(data, result);

            return result;
        }

        private static void ValidatePolicies(PayrollPeriodData data, PayrollValidationResult result)
        {
            var h = data.Header;
            var ps = data.PolicyState ?? new PeriodPolicyInspection();

            // Lương cuối kỳ
            if (ps.SalaryEndMatches.Count == 0)
                result.PeriodIssues.Add(PayrollIssueCatalog.PolicyMissing("SALARY", h.PeriodEnd));
            else if (ps.SalaryEndMatches.Count > 1)
                result.PeriodIssues.Add(PayrollIssueCatalog.PolicyAmbiguous("SALARY", h.PeriodEnd, ps.SalaryEndMatches.Count));

            // BHXH cuối kỳ + 4 vùng
            if (ps.InsuranceMatches.Count == 0)
                result.PeriodIssues.Add(PayrollIssueCatalog.PolicyMissing("INSURANCE", h.PeriodEnd));
            else if (ps.InsuranceMatches.Count > 1)
                result.PeriodIssues.Add(PayrollIssueCatalog.PolicyAmbiguous("INSURANCE", h.PeriodEnd, ps.InsuranceMatches.Count));
            else
            {
                var insPolicy = ps.InsuranceMatches[0];
                var regions = ps.InsuranceRegions.Where(r => r.POLICY_BHXH_ID == insPolicy.ID).ToList();
                var missing = Enumerable.Range(1, 4).Where(v => !regions.Any(r => r.VUNG_LUONG == v)).ToList();
                if (regions.Count != 4 || missing.Count > 0)
                    result.PeriodIssues.Add(PayrollIssueCatalog.RegionsIncomplete(insPolicy.ID, regions.Count, missing));
            }

            // Công đoàn cuối kỳ
            if (ps.UnionMatches.Count == 0)
                result.PeriodIssues.Add(PayrollIssueCatalog.PolicyMissing("UNION", h.PeriodEnd));
            else if (ps.UnionMatches.Count > 1)
                result.PeriodIssues.Add(PayrollIssueCatalog.PolicyAmbiguous("UNION", h.PeriodEnd, ps.UnionMatches.Count));

            // Thuế TNCN cuối kỳ + 5 bậc tháng
            if (ps.TaxMatches.Count == 0)
                result.PeriodIssues.Add(PayrollIssueCatalog.PolicyMissing($"TAX_{h.Year}", h.PeriodEnd));
            else if (ps.TaxMatches.Count > 1)
                result.PeriodIssues.Add(PayrollIssueCatalog.PolicyAmbiguous($"TAX_{h.Year}", h.PeriodEnd, ps.TaxMatches.Count));
            else
            {
                var taxPolicy = ps.TaxMatches[0];
                var brackets = ps.MonthTaxBrackets
                    .Where(b => b.POLICY_THUE_ID == taxPolicy.ID && string.Equals(b.PERIOD_TYPE, "MONTH", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(b => b.BAC_THUE)
                    .ToList();
                ValidateTaxBrackets(taxPolicy.ID, brackets, result);
            }

            // Chính sách lương đầu kỳ cho đơn giá OT (nếu kỳ có phát sinh OT và chưa bật cờ dùng chính sách cuối kỳ)
            bool useEndPolicyForOt = ps.SalaryEndMatches.Count == 1 && ps.SalaryEndMatches[0].DUNG_CHINH_SACH_OT_CUOI_KY == 1;
            if (h.HasOtSlicesInPeriod && !useEndPolicyForOt)
            {
                if (ps.SalaryStartMatches.Count == 0)
                    result.PeriodIssues.Add(PayrollIssueCatalog.PolicyMissingForOtStart(h.PeriodStart));
                else if (ps.SalaryStartMatches.Count > 1)
                    result.PeriodIssues.Add(PayrollIssueCatalog.PolicyAmbiguousForOtStart(h.PeriodStart, ps.SalaryStartMatches.Count));
            }
        }

        private static void ValidateTaxBrackets(decimal policyId, List<TaxBracketDto> brackets, PayrollValidationResult result)
        {
            if (brackets.Count != 5)
            {
                result.PeriodIssues.Add(PayrollIssueCatalog.TaxBracketCount(policyId, brackets.Count));
                return;
            }
            for (int i = 0; i < brackets.Count - 1; i++)
            {
                if (!brackets[i].CAN_TREN.HasValue || brackets[i].CAN_TREN.Value != brackets[i + 1].CAN_DUOI)
                {
                    result.PeriodIssues.Add(PayrollIssueCatalog.TaxBracketGap(
                        policyId, brackets[i].BAC_THUE, brackets[i].CAN_TREN,
                        brackets[i + 1].BAC_THUE, brackets[i + 1].CAN_DUOI));
                    return;
                }
            }
            if (!PayrollReadinessService.ValidMonthlyBrackets(brackets))
            {
                result.PeriodIssues.Add(PayrollIssueCatalog.TaxBracketInvalid(policyId,
                    $"Biểu thuế tháng của chính sách ID {policyId:0} cần đủ 5 bậc liên tiếp từ 0 đến không giới hạn với thuế suất trong khoảng 0..1."));
            }
        }

        private static void ValidateEmployee(PayrollPeriodData data, EmployeePeriodData emp, List<PublishedOtRuleDto> otRules, PayrollValidationResult result)
        {
            var h = data.Header;

            // E03: Hợp đồng chồng lấn
            if (emp.Contracts.Count > 1)
            {
                var ordered = emp.Contracts.OrderBy(c => c.NGAYBATDAU).ThenBy(c => c.SOHD).ToList();
                for (int i = 0; i < ordered.Count - 1; i++)
                {
                    var c1 = ordered[i];
                    var c2 = ordered[i + 1];
                    if (!c1.NGAYKETTHUC.HasValue || c1.NGAYKETTHUC.Value >= c2.NGAYBATDAU)
                    {
                        result.AddEmployeeIssue(emp.Manv, emp.HoTen,
                            PayrollIssueCatalog.ContractOverlap(c1.SOHD, c1.NGAYKETTHUC, c2.SOHD, c2.NGAYBATDAU));
                        break;
                    }
                }
            }

            // E02: Mức lương <= 0
            if (!emp.BaseSalary.HasValue || emp.BaseSalary.Value <= 0m)
            {
                result.AddEmployeeIssue(emp.Manv, emp.HoTen, PayrollIssueCatalog.ZeroSalary());
            }

            // E11 / E12: Hồ sơ bảo hiểm, công đoàn, thuế
            ValidateProfileCount(emp.Manv, emp.HoTen, PayrollProfileTypes.Insurance, emp.ProfileDate,
                emp.InsuranceProfiles.Select(p => p.ID).ToList(),
                emp.SingleInsuranceProfile?.DATA_ORIGIN, result);

            ValidateProfileCount(emp.Manv, emp.HoTen, PayrollProfileTypes.Union, emp.ProfileDate,
                emp.UnionProfiles.Select(p => p.ID).ToList(),
                emp.SingleUnionProfile?.DATA_ORIGIN, result);

            ValidateProfileCount(emp.Manv, emp.HoTen, PayrollProfileTypes.Tax, emp.ProfileDate,
                emp.TaxProfiles.Select(p => p.ID).ToList(),
                emp.SingleTaxProfile?.DATA_ORIGIN, result);

            // Cảnh báo hồ sơ thuế & người phụ thuộc (không chặn tính lương)
            ValidateTaxAndDependentWarnings(emp, h.PeriodEnd, result);

            // E05 / E06 / E07 / E08: Dữ liệu chấm công
            if (emp.AttendanceDays.Count == 0)
            {
                result.AddEmployeeIssue(emp.Manv, emp.HoTen, PayrollIssueCatalog.NoAttendanceDays(h.Period));
            }
            else
            {
                var unpublished = emp.AttendanceDays
                    .Where(d => !d.LANTINH_ID_HIENHANH.HasValue)
                    .Select(d => d.NGAY.Date)
                    .OrderBy(d => d)
                    .ToList();
                if (unpublished.Count > 0)
                {
                    result.AddEmployeeIssue(emp.Manv, emp.HoTen, PayrollIssueCatalog.UnpublishedEmployeeDays(unpublished));
                }

                var unresolved = emp.AttendanceDays
                    .Where(d => d.LANTINH_ID_HIENHANH.HasValue && d.DU_DIEUKIEN_CHOT == 0)
                    .OrderBy(d => d.NGAY)
                    .ToList();
                if (unresolved.Count > 0)
                {
                    var anomalyDays = BuildAnomalyDays(unresolved, emp.Anomalies);
                    result.AddEmployeeIssue(emp.Manv, emp.HoTen, PayrollIssueCatalog.AnomalyDays(anomalyDays));
                }

                var stale = emp.AttendanceDays
                    .Where(d => d.LANTINH_ID_HIENHANH.HasValue && (!d.LANTINH_INPUT_REV.HasValue || d.LANTINH_INPUT_REV.Value != h.AttendanceInputRev))
                    .Select(d => d.NGAY.Date)
                    .OrderBy(d => d)
                    .ToList();
                if (stale.Count > 0)
                {
                    result.AddEmployeeIssue(emp.Manv, emp.HoTen, PayrollIssueCatalog.StaleDays(stale));
                }

                // E09: Kiểm tra hệ số OT cho từng phân đoạn OT đã công bố
                if (emp.OtSlices.Count > 0)
                {
                    foreach (var slice in emp.OtSlices)
                    {
                        var matched = MatchOtRules(otRules, slice);
                        if (matched.Count != 1)
                        {
                            result.AddEmployeeIssue(emp.Manv, emp.HoTen,
                                PayrollIssueCatalog.MissingOtRule(slice.BATDAU_LUC, LoaiNgayText(slice.LOAI_NGAY), slice.LA_BAN_DEM == 1, matched.Count));
                        }
                    }
                }

                // E10: Đối chiếu tổng giây OT giữa phân đoạn và bảng công đã công bố
                bool hasPublished = emp.AttendanceDays.Any(d => d.LANTINH_ID_HIENHANH.HasValue);
                if (hasPublished)
                {
                    decimal publishedOtSeconds = emp.AttendanceDays
                        .Where(d => d.LANTINH_ID_HIENHANH.HasValue)
                        .Sum(d => d.GIAY_OT_XAC_NHAN);
                    decimal sliceOtSeconds = emp.OtSlices.Sum(s => s.GIAY_OT_XAC_NHAN);
                    if (Math.Abs(sliceOtSeconds - publishedOtSeconds) > 0.01m)
                    {
                        result.AddEmployeeIssue(emp.Manv, emp.HoTen,
                            PayrollIssueCatalog.OtMismatch(Math.Round(sliceOtSeconds / 3600m, 2), Math.Round(publishedOtSeconds / 3600m, 2)));
                    }
                }
            }
        }

        private static void ValidateProfileCount(decimal manv, string hoTen, string profileType, DateTime profileDate,
            List<decimal> ids, string singleDataOrigin, PayrollValidationResult result)
        {
            if (ids.Count == 0)
            {
                result.AddEmployeeIssue(manv, hoTen, PayrollIssueCatalog.MissingProfile(profileType, profileDate));
            }
            else if (ids.Count > 1)
            {
                result.AddEmployeeIssue(manv, hoTen, PayrollIssueCatalog.DuplicateProfile(profileType, profileDate, ids));
            }
            else if (string.Equals(singleDataOrigin, PayrollProfileOrigins.GeneratedFromContract, StringComparison.OrdinalIgnoreCase))
            {
                result.Warnings.Add(PayrollIssueCatalog.AutoGeneratedProfileUnconfirmed(manv, hoTen, profileType));
            }
        }

        private static void ValidateTaxAndDependentWarnings(EmployeePeriodData emp, DateTime periodEnd, PayrollValidationResult result)
        {
            var tax = emp.SingleTaxProfile;
            if (tax != null)
            {
                if (tax.IS_CU_TRU == 0 && tax.CO_UY_QUYEN_QUYET_TOAN == 1)
                {
                    result.Warnings.Add(PayrollIssueCatalog.TaxOrDependentReview(emp.Manv, emp.HoTen,
                        "Cá nhân không cư trú không được ủy quyền quyết toán thuế (chỉ áp dụng thuế suất cố định).",
                        "TB_NHANVIEN_THUE"));
                }

                bool isPassport = string.Equals(tax.LOAI_DINH_DANH, "HO_CHIEU", StringComparison.OrdinalIgnoreCase);
                if (isPassport)
                {
                    if (string.IsNullOrWhiteSpace(tax.SO_HO_CHIEU) && string.IsNullOrWhiteSpace(tax.MA_SO_THUE))
                    {
                        result.Warnings.Add(PayrollIssueCatalog.MissingTaxIdentifier(emp.Manv, emp.HoTen, isPassport: true));
                    }
                    if (string.Equals(tax.CAN_CU_CU_TRU, "CHUA_XAC_MINH", StringComparison.OrdinalIgnoreCase))
                    {
                        result.Warnings.Add(PayrollIssueCatalog.ForeignResidencyUnverified(emp.Manv, emp.HoTen));
                    }
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(tax.MA_SO_THUE))
                    {
                        result.Warnings.Add(PayrollIssueCatalog.MissingTaxIdentifier(emp.Manv, emp.HoTen, isPassport: false));
                    }
                }
            }

            foreach (var dep in emp.ActiveDependents)
            {
                if (dep.NGAY_SINH.HasValue && dep.NGAY_SINH.Value.Date > periodEnd.Date)
                {
                    result.Warnings.Add(PayrollIssueCatalog.TaxOrDependentReview(emp.Manv, emp.HoTen,
                        $"Người phụ thuộc {dep.HO_TEN} có ngày sinh ({dep.NGAY_SINH:dd/MM/yyyy}) ở tương lai.",
                        "TB_NGUOI_PHU_THUOC"));
                }
                if (dep.THANG_KET_THUC_GIAM_TRU.HasValue && dep.THANG_KET_THUC_GIAM_TRU.Value < dep.THANG_BAT_DAU_GIAM_TRU)
                {
                    result.Warnings.Add(PayrollIssueCatalog.TaxOrDependentReview(emp.Manv, emp.HoTen,
                        $"Người phụ thuộc {dep.HO_TEN} có tháng kết thúc ({dep.THANG_KET_THUC_GIAM_TRU}) trước tháng bắt đầu ({dep.THANG_BAT_DAU_GIAM_TRU}).",
                        "TB_NGUOI_PHU_THUOC"));
                }
            }
        }

        private static void ValidateCrossEmployeeDependents(PayrollPeriodData data, PayrollValidationResult result)
        {
            var empLookup = data.Employees.ToDictionary(e => e.Manv, e => e.HoTen);
            var activeDeps = data.AllPeriodDependents ?? new List<DependentDto>();

            for (int i = 0; i < activeDeps.Count; i++)
            {
                for (int j = i + 1; j < activeDeps.Count; j++)
                {
                    var d1 = activeDeps[i];
                    var d2 = activeDeps[j];
                    if (d1.MANV == d2.MANV) continue;

                    bool duplicateId = (!string.IsNullOrWhiteSpace(d1.CCCD) && d1.CCCD == d2.CCCD)
                                    || (!string.IsNullOrWhiteSpace(d1.MA_SO_THUE_NPT) && d1.MA_SO_THUE_NPT == d2.MA_SO_THUE_NPT)
                                    || (!string.IsNullOrWhiteSpace(d1.MA_DINH_DANH_CA_NHAN) && d1.MA_DINH_DANH_CA_NHAN == d2.MA_DINH_DANH_CA_NHAN)
                                    || (!string.IsNullOrWhiteSpace(d1.SO_GIAY_TO) && d1.LOAI_GIAY_TO == d2.LOAI_GIAY_TO && d1.SO_GIAY_TO == d2.SO_GIAY_TO);

                    string name1 = empLookup.TryGetValue(d1.MANV, out var n) ? n : $"NV {d1.MANV}";
                    if (duplicateId)
                    {
                        result.Warnings.Add(PayrollIssueCatalog.TaxOrDependentReview(d1.MANV, name1,
                            $"Người phụ thuộc {d1.HO_TEN} bị khai đồng thời bởi nhân viên khác (trùng định danh/giấy tờ với NV {d2.MANV}).",
                            "TB_NGUOI_PHU_THUOC"));
                    }
                    else
                    {
                        string norm1 = PayrollReadinessService.NormalizeName(d1.HO_TEN);
                        string norm2 = PayrollReadinessService.NormalizeName(d2.HO_TEN);
                        if (!string.IsNullOrEmpty(norm1) && norm1 == norm2
                            && d1.NGAY_SINH.HasValue && d2.NGAY_SINH.HasValue
                            && d1.NGAY_SINH.Value.Date == d2.NGAY_SINH.Value.Date
                            && d1.MOI_QUAN_HE == d2.MOI_QUAN_HE)
                        {
                            result.Warnings.Add(PayrollIssueCatalog.TaxOrDependentReview(d1.MANV, name1,
                                $"Nghi vấn trùng người phụ thuộc {d1.HO_TEN} với nhân viên khác (trùng họ tên, ngày sinh {d1.NGAY_SINH:dd/MM/yyyy}, quan hệ {d1.MOI_QUAN_HE} với NV {d2.MANV}). Cần đối chiếu xác minh.",
                                "TB_NGUOI_PHU_THUOC"));
                        }
                    }
                }
            }

            var activeRegs = data.AllPeriodDependentRegistrations ?? new List<DependentRegistrationPeriodRow>();
            var groupedByNpt = activeRegs.GroupBy(r => r.ID_NPT).Where(g => g.Select(x => x.MANV).Distinct().Count() > 1);
            foreach (var g in groupedByNpt)
            {
                var first = g.First();
                string name = empLookup.TryGetValue(first.MANV, out var n) ? n : $"NV {first.MANV}";
                result.Warnings.Add(PayrollIssueCatalog.TaxOrDependentReview(first.MANV, name,
                    $"Người phụ thuộc (ID {g.Key}) có nhiều đăng ký giảm trừ chồng lấn cho nhiều nhân viên trong kỳ {data.Header.Period}.",
                    "TB_DANG_KY_GIAM_TRU_NPT"));
            }
        }

        public static List<PublishedOtRuleDto> MatchOtRules(IEnumerable<PublishedOtRuleDto> rules, PublishedOtSliceRow slice)
        {
            if (rules == null || slice == null) return new List<PublishedOtRuleDto>();
            return rules.Where(x =>
                x.LOAICONG == slice.LOAI_NGAY &&
                x.LA_BAN_DEM == slice.LA_BAN_DEM &&
                (x.CO_OT_BAN_NGAY_TRUOC == null || x.CO_OT_BAN_NGAY_TRUOC == slice.CO_OT_BAN_NGAY_TRUOC) &&
                x.TU_NGAY <= slice.BATDAU_LUC &&
                (!x.DEN_NGAY.HasValue || slice.BATDAU_LUC < x.DEN_NGAY.Value)).ToList();
        }

        private static List<PayrollIssueCatalog.AnomalyDay> BuildAnomalyDays(List<AttendanceDayRow> unresolvedDays, List<AttendanceAnomalyRow> anomalies)
        {
            var result = new List<PayrollIssueCatalog.AnomalyDay>();
            foreach (var day in unresolvedDays.GroupBy(d => d.NGAY.Date))
            {
                var dayAnomalies = anomalies.Where(a => a.NGAY.Date == day.Key).ToList();
                var withCode = dayAnomalies.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.MA_LOI));
                string table = withCode == null ? "TB_LICH_LAMVIEC" : PayrollReadinessService.AttendanceAction(withCode.MA_LOI);
                string desc = withCode == null
                    ? "chưa đủ điều kiện chốt (chưa có bất thường cụ thể – kiểm tra phân ca)"
                    : string.Join(", ", dayAnomalies.Where(r => !string.IsNullOrWhiteSpace(r.MO_TA)).Select(r => r.MO_TA.Trim()).Distinct());
                result.Add(new PayrollIssueCatalog.AnomalyDay
                {
                    Ngay = day.Key,
                    MoTa = string.IsNullOrWhiteSpace(desc) ? withCode?.MA_LOI : desc,
                    ActionTable = table,
                    ActionTitle = ActionTitle(table)
                });
            }
            return result;
        }

        internal static string ActionTitle(string table)
        {
            switch (table)
            {
                case "TB_YEUCAU_NGHIPHEP": return "Đơn nghỉ / xác nhận vắng";
                case "TB_YEUCAU_DIEUCHINHCONG": return "Đơn điều chỉnh giờ công";
                case "TB_YEUCAU_TANGCA": return "Đơn tăng ca";
                case "TB_LICH_LAMVIEC": return "Phân ca / ngày nghỉ";
                default: return "Xác minh bất thường công";
            }
        }

        internal static string LoaiNgayText(string loai)
        {
            switch ((loai ?? "").Trim().ToUpperInvariant())
            {
                case "THUONG": case "NGAY_THUONG": return "Ngày thường";
                case "NGHI": case "NGAY_NGHI": case "CN": case "NGHI_TUAN": return "Ngày nghỉ hằng tuần";
                case "LE": case "NGAY_LE": return "Ngày lễ/Tết";
                default: return string.IsNullOrWhiteSpace(loai) ? "(không xác định)" : loai;
            }
        }

        // =========================================================================
        // Kiểm tra nhóm chính sách dùng chung (thay thế PolicyResolver.InspectAllPolicyGroups)
        // =========================================================================

        public static List<PolicyGroupInspectionResult> InspectPolicyGroups(DateTime? effectiveDate = null)
        {
            DateTime effDate = effectiveDate ?? DateTime.Today;
            return new List<PolicyGroupInspectionResult>
            {
                InspectSinglePolicyGroup("SALARY", "Chính sách tham số lương chuẩn", "TB_CHINH_SACH_LUONG", effDate, (db, res) =>
                {
                    var rows = db.Database.SqlQuery<SalaryPolicyDto>(@"
                        SELECT ID, MA_CHINH_SACH, TEN_CHINH_SACH, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC,
                               SO_CONG_CHUAN_THANG, SO_GIO_CHUAN_NGAY, HE_SO_LAM_DEM, TRANG_THAI
                        FROM TB_CHINH_SACH_LUONG ORDER BY NGAY_HIEU_LUC DESC").ToList();
                    if (rows.Count == 0)
                    {
                        res.Status = PolicyGroupStatus.NoPolicyRecord;
                        res.StatusDisplay = "[Chưa có dữ liệu] Bảng TB_CHINH_SACH_LUONG tồn tại nhưng chưa có bản ghi chính sách";
                        res.ActionRequired = "Cần nạp dữ liệu chính sách lương áp dụng vào bảng TB_CHINH_SACH_LUONG";
                        return;
                    }
                    var active = rows.Where(p => string.Equals(p.TRANG_THAI, "ACTIVE", StringComparison.OrdinalIgnoreCase)
                        && p.NGAY_HIEU_LUC <= effDate && (!p.NGAY_HET_HIEU_LUC.HasValue || p.NGAY_HET_HIEU_LUC.Value >= effDate)).ToList();
                    if (active.Count == 0)
                    {
                        res.Status = PolicyGroupStatus.NoEffectivePolicy;
                        res.StatusDisplay = $"[Hết hiệu lực] Có {rows.Count} bản ghi nhưng không có chính sách nào ACTIVE phù hợp ngày {effDate:dd/MM/yyyy}";
                        res.ActionRequired = "Cần cập nhật hoặc ban hành chính sách lương mới có hiệu lực";
                        return;
                    }
                    var sal = active[0];
                    res.Status = PolicyGroupStatus.Ready;
                    res.ValueSummary = $"Công chuẩn: {sal.SO_CONG_CHUAN_THANG} ngày | Giờ chuẩn: {sal.SO_GIO_CHUAN_NGAY}h | Ca đêm: {sal.HE_SO_LAM_DEM * 100}%";
                    res.EffectivePeriod = $"Từ {sal.NGAY_HIEU_LUC:dd/MM/yyyy}";
                    res.LegalReference = sal.TEN_CHINH_SACH ?? "Quy chế lương công ty";
                }),
                InspectSinglePolicyGroup("INSURANCE", "Chính sách bảo hiểm xã hội (BHXH)", "TB_CHINH_SACH_BHXH", effDate, (db, res) =>
                {
                    res.DependentTables.Add("TB_CHINH_SACH_BHXH_VUNG");
                    var rows = db.Database.SqlQuery<InsurancePolicyDto>(@"
                        SELECT ID, MA_CHINH_SACH, TEN_CHINH_SACH, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC, MUC_THAM_CHIEU,
                               TY_LE_BHXH_NLD, TY_LE_BHYT_NLD, TY_LE_BHTN_NLD,
                               TY_LE_BHXH_NSDLD, TY_LE_BHYT_NSDLD, TY_LE_BHTN_NSDLD,
                               TY_LE_TNLD_BNN_NSDLD, TY_LE_TNLD_BNN_UU_DAI,
                               AP_DUNG_TRAN_BHXH_BHYT, AP_DUNG_TRAN_BHTN, TRANG_THAI
                        FROM TB_CHINH_SACH_BHXH ORDER BY NGAY_HIEU_LUC DESC").ToList();
                    if (rows.Count == 0)
                    {
                        res.Status = PolicyGroupStatus.NoPolicyRecord;
                        res.StatusDisplay = "[Chưa có dữ liệu] Bảng TB_CHINH_SACH_BHXH tồn tại nhưng chưa có bản ghi chính sách";
                        res.ActionRequired = "Cần nạp dữ liệu chính sách BHXH vào bảng TB_CHINH_SACH_BHXH";
                        return;
                    }
                    var active = rows.Where(p => string.Equals(p.TRANG_THAI, "ACTIVE", StringComparison.OrdinalIgnoreCase)
                        && p.NGAY_HIEU_LUC <= effDate && (!p.NGAY_HET_HIEU_LUC.HasValue || p.NGAY_HET_HIEU_LUC.Value >= effDate)).ToList();
                    if (active.Count == 0)
                    {
                        res.Status = PolicyGroupStatus.NoEffectivePolicy;
                        res.StatusDisplay = $"[Hết hiệu lực] Có {rows.Count} bản ghi nhưng không có chính sách BHXH nào ACTIVE phù hợp ngày {effDate:dd/MM/yyyy}";
                        res.ActionRequired = "Cần cập nhật hoặc ban hành chính sách BHXH mới có hiệu lực";
                        return;
                    }
                    var ins = active[0];
                    try
                    {
                        var regions = db.Database.SqlQuery<InsuranceRegionDto>(
                            "SELECT ID, POLICY_BHXH_ID, VUNG_LUONG, LUONG_TOI_THIEU_THANG, LUONG_TOI_THIEU_GIO, HE_SO_SAN_DOANH_NGHIEP FROM TB_CHINH_SACH_BHXH_VUNG WHERE POLICY_BHXH_ID = :pPolicyId",
                            new OracleParameter("pPolicyId", ins.ID)).ToList();
                        if (regions.Count == 0)
                        {
                            res.Status = PolicyGroupStatus.NoPolicyRecord;
                            res.StatusDisplay = $"[Thiếu vùng lương] Chưa có bản ghi vùng lương trong TB_CHINH_SACH_BHXH_VUNG cho chính sách {ins.MA_CHINH_SACH}";
                            res.ActionRequired = "Cần cấu hình 4 vùng lương tối thiểu cho chính sách BHXH";
                            return;
                        }
                    }
                    catch (Exception regEx)
                    {
                        MapPolicyGroupException(regEx, res, "TB_CHINH_SACH_BHXH_VUNG");
                        return;
                    }
                    res.Status = PolicyGroupStatus.Ready;
                    res.ValueSummary = $"Lương tham chiếu: {ins.MUC_THAM_CHIEU:N0} đ (NLĐ: {(ins.TY_LE_BHXH_NLD + ins.TY_LE_BHYT_NLD + ins.TY_LE_BHTN_NLD) * 100}%)";
                    res.EffectivePeriod = $"Từ {ins.NGAY_HIEU_LUC:dd/MM/yyyy}";
                    res.LegalReference = ins.TEN_CHINH_SACH ?? "Nghị định 73/2024/NĐ-CP & Luật BHXH";
                }),
                InspectSinglePolicyGroup("UNION", "Chính sách tài chính công đoàn", "TB_CHINH_SACH_CONG_DOAN", effDate, (db, res) =>
                {
                    var rows = db.Database.SqlQuery<UnionPolicyDto>(@"
                        SELECT ID, MA_CHINH_SACH, TEN_CHINH_SACH, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC,
                               TY_LE_DOAN_PHI_NLD, CAP_PERCENT_STATUTORY_BASE_SALARY, KINH_PHI_CONG_DOAN_NSDLD, TRANG_THAI
                        FROM TB_CHINH_SACH_CONG_DOAN ORDER BY NGAY_HIEU_LUC DESC").ToList();
                    if (rows.Count == 0)
                    {
                        res.Status = PolicyGroupStatus.NoPolicyRecord;
                        res.StatusDisplay = "[Chưa có dữ liệu] Bảng TB_CHINH_SACH_CONG_DOAN tồn tại nhưng chưa có bản ghi chính sách";
                        res.ActionRequired = "Cần nạp dữ liệu chính sách công đoàn vào bảng TB_CHINH_SACH_CONG_DOAN";
                        return;
                    }
                    var active = rows.Where(p => string.Equals(p.TRANG_THAI, "ACTIVE", StringComparison.OrdinalIgnoreCase)
                        && p.NGAY_HIEU_LUC <= effDate && (!p.NGAY_HET_HIEU_LUC.HasValue || p.NGAY_HET_HIEU_LUC.Value >= effDate)).ToList();
                    if (active.Count == 0)
                    {
                        res.Status = PolicyGroupStatus.NoEffectivePolicy;
                        res.StatusDisplay = $"[Hết hiệu lực] Có {rows.Count} bản ghi nhưng không có chính sách công đoàn nào ACTIVE phù hợp ngày {effDate:dd/MM/yyyy}";
                        res.ActionRequired = "Cần cập nhật hoặc ban hành chính sách công đoàn mới có hiệu lực";
                        return;
                    }
                    var u = active[0];
                    res.Status = PolicyGroupStatus.Ready;
                    res.ValueSummary = $"Đoàn phí NLĐ: {u.TY_LE_DOAN_PHI_NLD * 100}% (Trần {u.CAP_PERCENT_STATUTORY_BASE_SALARY * 100}%) | KPCĐ NSDLĐ: {u.KINH_PHI_CONG_DOAN_NSDLD * 100}%";
                    res.EffectivePeriod = $"Từ {u.NGAY_HIEU_LUC:dd/MM/yyyy}";
                    res.LegalReference = u.TEN_CHINH_SACH ?? "Quyết định 61/QĐ-TLĐ & Luật Công đoàn";
                }),
                InspectSinglePolicyGroup("TAX", "Chính sách thuế TNCN", "TB_THUE_TNCN_CHINH_SACH", effDate, (db, res) =>
                {
                    res.DependentTables.Add("TB_THUE_TNCN_BAC");
                    var rows = db.Database.SqlQuery<TaxPolicyDto>(@"
                        SELECT ID, MA_CHINH_SACH, TEN_CHINH_SACH, TAX_YEAR, NGAY_HIEU_LUC, NGAY_HET_HIEU_LUC,
                               GIAM_TRU_BAN_THAN_THANG, GIAM_TRU_PHU_THUOC_THANG,
                               GIAM_TRU_BAN_THAN_NAM, GIAM_TRU_PHU_THUOC_NAM, TRANG_THAI
                        FROM TB_THUE_TNCN_CHINH_SACH ORDER BY NGAY_HIEU_LUC DESC").ToList();
                    if (rows.Count == 0)
                    {
                        res.Status = PolicyGroupStatus.NoPolicyRecord;
                        res.StatusDisplay = "[Chưa có dữ liệu] Bảng TB_THUE_TNCN_CHINH_SACH tồn tại nhưng chưa có bản ghi chính sách";
                        res.ActionRequired = "Cần nạp dữ liệu chính sách thuế TNCN vào bảng TB_THUE_TNCN_CHINH_SACH";
                        return;
                    }
                    var active = rows.Where(p => string.Equals(p.TRANG_THAI, "ACTIVE", StringComparison.OrdinalIgnoreCase)
                        && p.TAX_YEAR == effDate.Year
                        && p.NGAY_HIEU_LUC <= effDate && (!p.NGAY_HET_HIEU_LUC.HasValue || p.NGAY_HET_HIEU_LUC.Value >= effDate)).ToList();
                    if (active.Count == 0)
                    {
                        res.Status = PolicyGroupStatus.NoEffectivePolicy;
                        res.StatusDisplay = $"[Hết hiệu lực] Không có chính sách thuế TNCN ACTIVE cho năm {effDate.Year} ngày {effDate:dd/MM/yyyy}";
                        res.ActionRequired = "Cần cập nhật hoặc ban hành chính sách thuế TNCN mới có hiệu lực";
                        return;
                    }
                    var tax = active[0];
                    try
                    {
                        var brackets = db.Database.SqlQuery<TaxBracketDto>(
                            "SELECT ID, POLICY_THUE_ID, TAX_YEAR, PERIOD_TYPE, BAC_THUE, CAN_DUOI, CAN_TREN, THUE_SUAT FROM TB_THUE_TNCN_BAC WHERE POLICY_THUE_ID = :pPolicyId AND PERIOD_TYPE = 'MONTH' ORDER BY BAC_THUE",
                            new OracleParameter("pPolicyId", tax.ID)).ToList();
                        if (!PayrollReadinessService.ValidMonthlyBrackets(brackets))
                        {
                            res.Status = PolicyGroupStatus.NoPolicyRecord;
                            res.StatusDisplay = $"[Thiếu/sai bậc thuế] Chính sách {tax.MA_CHINH_SACH} cần đủ 5 bậc thuế tháng liên tiếp";
                            res.ActionRequired = "Cần cấu hình đủ 5 bậc thuế tháng trong TB_THUE_TNCN_BAC";
                            return;
                        }
                    }
                    catch (Exception bEx)
                    {
                        MapPolicyGroupException(bEx, res, "TB_THUE_TNCN_BAC");
                        return;
                    }
                    res.Status = PolicyGroupStatus.Ready;
                    res.ValueSummary = $"Bản thân: {tax.GIAM_TRU_BAN_THAN_THANG:N0} đ | NPT: {tax.GIAM_TRU_PHU_THUOC_THANG:N0} đ";
                    res.EffectivePeriod = $"Từ {tax.NGAY_HIEU_LUC:dd/MM/yyyy}";
                    res.LegalReference = tax.TEN_CHINH_SACH ?? "Luật Thuế TNCN";
                })
            };
        }

        public static bool IsPolicySchemaAvailable(out string missingDetails)
        {
            var inspections = InspectPolicyGroups(DateTime.Today);
            var notReady = inspections.Where(i => i.Status != PolicyGroupStatus.Ready).ToList();
            if (notReady.Count == 0)
            {
                missingDetails = null;
                return true;
            }
            missingDetails = string.Join("; ", notReady.Select(n => $"{n.GroupName} ({n.PrimaryTable}): {n.StatusDisplay}"));
            return false;
        }

        private static PolicyGroupInspectionResult InspectSinglePolicyGroup(string key, string name, string table, DateTime effDate, Action<MyEntities, PolicyGroupInspectionResult> inspect)
        {
            var res = new PolicyGroupInspectionResult
            {
                GroupKey = key,
                GroupName = name,
                PrimaryTable = table,
                CorrelationId = "REF-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant()
            };
            try
            {
                using (var db = new MyEntities())
                {
                    inspect(db, res);
                }
            }
            catch (Exception ex)
            {
                MapPolicyGroupException(ex, res, table);
            }
            return res;
        }

        private static void MapPolicyGroupException(Exception ex, PolicyGroupInspectionResult res, string tableName)
        {
            string full = ex.ToString();
            res.TechnicalError = ex.Message;
            if (full.Contains("ORA-00942"))
            {
                res.Status = PolicyGroupStatus.ObjectNotFound;
                res.StatusDisplay = $"[Thiếu bảng CSDL] Bảng '{tableName}' chưa tồn tại hoặc không có quyền truy cập (Mã: {res.CorrelationId})";
                res.ActionRequired = "Chạy script apply_payroll_v1_16_objects.sql (hoặc migration tương ứng) trên schema hiện tại.";
            }
            else if (full.Contains("ORA-00904"))
            {
                res.Status = PolicyGroupStatus.ColumnMismatch;
                res.StatusDisplay = $"[Thiếu cột CSDL] Bảng '{tableName}' thiếu cột hoặc không khớp phiên bản (Mã: {res.CorrelationId})";
                res.ActionRequired = "Cập nhật cấu trúc bảng theo bản migration mới nhất.";
            }
            else if (full.Contains("ORA-12") || full.Contains("ORA-01017"))
            {
                res.Status = PolicyGroupStatus.ConnectionFailed;
                res.StatusDisplay = $"[Lỗi kết nối CSDL] Không kết nối được Oracle khi đọc '{tableName}' (Mã: {res.CorrelationId})";
                res.ActionRequired = "Kiểm tra cấu hình kết nối cơ sở dữ liệu.";
            }
            else
            {
                res.Status = PolicyGroupStatus.QueryFailed;
                res.StatusDisplay = $"[Lỗi truy vấn] Không đọc được '{tableName}' (Mã: {res.CorrelationId})";
                res.ActionRequired = "Kiểm tra log chi tiết theo mã đối chiếu.";
            }
        }
    }
}

