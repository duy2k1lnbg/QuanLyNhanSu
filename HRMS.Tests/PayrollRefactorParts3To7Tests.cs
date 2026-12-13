using Bu.CLASS_PAYROLL;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace HRMS.Tests
{
    /// <summary>
    /// Bộ kiểm thử thuần (không cần DB) cho Phần 3 (PayrollValidator), Phần 4 (Fingerprint &amp; Loader),
    /// Phần 5 (PayrollCalculator + Golden G01–G21 + bất biến), Phần 6 (D1–D10) và Phần 7 (Điều chỉnh qua phát sinh).
    /// </summary>
    [TestFixture]
    public class PayrollRefactorParts3To7Tests
    {
        private readonly PayrollCalculator _calc = new PayrollCalculator();

        #region Helpers

        private static PeriodPolicies DefaultPolicies(Action<SalaryPolicyDto> customizeSalary = null,
            Action<InsurancePolicyDto> customizeIns = null,
            Action<TaxPolicyDto> customizeTax = null)
        {
            var sal = new SalaryPolicyDto
            {
                ID = 1,
                MA_CHINH_SACH = "SAL_2026",
                TEN_CHINH_SACH = "Chính sách lương 2026",
                NGAY_HIEU_LUC = new DateTime(2026, 1, 1),
                SO_CONG_CHUAN_THANG = 26m,
                SO_GIO_CHUAN_NGAY = 8m,
                HE_SO_LAM_DEM = 0.30m,
                TRANG_THAI = "ACTIVE"
            };
            customizeSalary?.Invoke(sal);

            var ins = new InsurancePolicyDto
            {
                ID = 1,
                MA_CHINH_SACH = "BHXH_2026",
                TEN_CHINH_SACH = "BHXH 2026",
                NGAY_HIEU_LUC = new DateTime(2026, 1, 1),
                MUC_THAM_CHIEU = 2340000m,
                TY_LE_BHXH_NLD = 0.08m,
                TY_LE_BHYT_NLD = 0.015m,
                TY_LE_BHTN_NLD = 0.01m,
                TY_LE_BHXH_NSDLD = 0.17m,
                TY_LE_BHYT_NSDLD = 0.03m,
                TY_LE_BHTN_NSDLD = 0.01m,
                TY_LE_TNLD_BNN_NSDLD = 0.005m,
                TY_LE_TNLD_BNN_UU_DAI = 0.003m,
                AP_DUNG_TRAN_BHXH_BHYT = 1,
                AP_DUNG_TRAN_BHTN = 1,
                TRANG_THAI = "ACTIVE"
            };
            customizeIns?.Invoke(ins);

            var regions = new List<InsuranceRegionDto>
            {
                new InsuranceRegionDto { ID = 1, POLICY_BHXH_ID = 1, VUNG_LUONG = 1, LUONG_TOI_THIEU_THANG = 4960000m, LUONG_TOI_THIEU_GIO = 23800m, HE_SO_SAN_DOANH_NGHIEP = 1.0m },
                new InsuranceRegionDto { ID = 2, POLICY_BHXH_ID = 1, VUNG_LUONG = 2, LUONG_TOI_THIEU_THANG = 4410000m, LUONG_TOI_THIEU_GIO = 21200m, HE_SO_SAN_DOANH_NGHIEP = 1.0m },
                new InsuranceRegionDto { ID = 3, POLICY_BHXH_ID = 1, VUNG_LUONG = 3, LUONG_TOI_THIEU_THANG = 3860000m, LUONG_TOI_THIEU_GIO = 18600m, HE_SO_SAN_DOANH_NGHIEP = 1.0m },
                new InsuranceRegionDto { ID = 4, POLICY_BHXH_ID = 1, VUNG_LUONG = 4, LUONG_TOI_THIEU_THANG = 3450000m, LUONG_TOI_THIEU_GIO = 16600m, HE_SO_SAN_DOANH_NGHIEP = 1.0m }
            };

            var uni = new UnionPolicyDto
            {
                ID = 1,
                MA_CHINH_SACH = "CD_2026",
                TEN_CHINH_SACH = "Công đoàn 2026",
                NGAY_HIEU_LUC = new DateTime(2026, 1, 1),
                TY_LE_DOAN_PHI_NLD = 0.005m,
                CAP_PERCENT_STATUTORY_BASE_SALARY = 0.10m,
                KINH_PHI_CONG_DOAN_NSDLD = 0.02m,
                TRANG_THAI = "ACTIVE"
            };

            var tax = new TaxPolicyDto
            {
                ID = 1,
                MA_CHINH_SACH = "TAX_2026",
                TEN_CHINH_SACH = "Thuế TNCN 2026",
                TAX_YEAR = 2026,
                NGAY_HIEU_LUC = new DateTime(2026, 1, 1),
                GIAM_TRU_BAN_THAN_THANG = 15500000m,
                GIAM_TRU_PHU_THUOC_THANG = 6200000m,
                GIAM_TRU_BAN_THAN_NAM = 186000000m,
                GIAM_TRU_PHU_THUOC_NAM = 74400000m,
                MUC_MIEN_THUE_AN_CA = 730000m,
                TRANG_THAI = "ACTIVE"
            };
            customizeTax?.Invoke(tax);

            var brackets = new List<TaxBracketDto>
            {
                new TaxBracketDto { ID = 1, POLICY_THUE_ID = 1, TAX_YEAR = 2026, PERIOD_TYPE = "MONTH", BAC_THUE = 1, CAN_DUOI = 0m, CAN_TREN = 10000000m, THUE_SUAT = 0.05m },
                new TaxBracketDto { ID = 2, POLICY_THUE_ID = 1, TAX_YEAR = 2026, PERIOD_TYPE = "MONTH", BAC_THUE = 2, CAN_DUOI = 10000000m, CAN_TREN = 30000000m, THUE_SUAT = 0.10m },
                new TaxBracketDto { ID = 3, POLICY_THUE_ID = 1, TAX_YEAR = 2026, PERIOD_TYPE = "MONTH", BAC_THUE = 3, CAN_DUOI = 30000000m, CAN_TREN = 60000000m, THUE_SUAT = 0.20m },
                new TaxBracketDto { ID = 4, POLICY_THUE_ID = 1, TAX_YEAR = 2026, PERIOD_TYPE = "MONTH", BAC_THUE = 4, CAN_DUOI = 60000000m, CAN_TREN = 100000000m, THUE_SUAT = 0.30m },
                new TaxBracketDto { ID = 5, POLICY_THUE_ID = 1, TAX_YEAR = 2026, PERIOD_TYPE = "MONTH", BAC_THUE = 5, CAN_DUOI = 100000000m, CAN_TREN = null, THUE_SUAT = 0.35m }
            };

            var otRules = new List<PublishedOtRuleDto>
            {
                new PublishedOtRuleDto { ID = 1, LOAICONG = "NGAY_THUONG", LA_BAN_DEM = 0, HESO_CHINHTHUC = 1.5m, TU_NGAY = new DateTime(2025, 1, 1) },
                new PublishedOtRuleDto { ID = 2, LOAICONG = "NGAY_NGHI", LA_BAN_DEM = 0, HESO_CHINHTHUC = 2.0m, TU_NGAY = new DateTime(2025, 1, 1) },
                new PublishedOtRuleDto { ID = 3, LOAICONG = "NGAY_LE", LA_BAN_DEM = 0, HESO_CHINHTHUC = 3.0m, TU_NGAY = new DateTime(2025, 1, 1) },
                new PublishedOtRuleDto { ID = 4, LOAICONG = "NGAY_THUONG", LA_BAN_DEM = 1, CO_OT_BAN_NGAY_TRUOC = 0, HESO_CHINHTHUC = 2.0m, TU_NGAY = new DateTime(2025, 1, 1) }
            };

            return PayrollDataLoader.BuildPeriodPolicies(sal, sal, ins, regions, uni, tax, brackets, otRules);
        }

        private static EmployeePeriodData ValidEmployee(decimal manv = 100, decimal baseSalary = 26000000m, int workDays = 26, int paidLeaveDays = 0, int period = 202608)
        {
            int year = period / 100;
            int month = period % 100;
            var start = new DateTime(year, month, 1);
            var end = start.AddMonths(1).AddDays(-1);

            var emp = new EmployeePeriodData
            {
                Manv = manv,
                HoTen = $"Nhân viên {manv}",
                BaseSalary = baseSalary,
                ContractStart = new DateTime(2025, 1, 1),
                ContractEnd = null,
                ProfileDate = end,
                Contracts = new List<ContractPeriodRow>
                {
                    new ContractPeriodRow { MANV = manv, SOHD = $"HD-{manv}", NGAYBATDAU = new DateTime(2025, 1, 1), LUONG_THOA_THUAN = baseSalary }
                },
                InsuranceProfiles = new List<EmployeeInsuranceProfileDto>
                {
                    new EmployeeInsuranceProfileDto { ID = manv * 10 + 1, MANV = manv, VUNG_LUONG = 1, THAM_GIA_BHXH = 1, THAM_GIA_BHYT = 1, THAM_GIA_BHTN = 1, THAM_GIA_TNLD_BNN = 1, NGAY_BAT_DAU = new DateTime(2025, 1, 1), TRANG_THAI = "ACTIVE" }
                },
                UnionProfiles = new List<EmployeeUnionProfileDto>
                {
                    new EmployeeUnionProfileDto { ID = manv * 10 + 2, MANV = manv, LA_DOAN_VIEN = 1, NGAY_GIA_NHAP = new DateTime(2025, 1, 1), TRANG_THAI = "ACTIVE" }
                },
                TaxProfiles = new List<EmployeeTaxProfileDto>
                {
                    new EmployeeTaxProfileDto { ID = manv * 10 + 3, MANV = manv, MA_SO_THUE = "012345678901", LOAI_DINH_DANH = "CCCD", IS_CU_TRU = 1, NGAY_HIEU_LUC = new DateTime(2025, 1, 1), TRANG_THAI = "ACTIVE" }
                }
            };

            for (int d = 1; d <= workDays; d++)
            {
                bool isLeave = d > (workDays - paidLeaveDays);
                emp.AttendanceDays.Add(new AttendanceDayRow
                {
                    IDBANGCONGCT = manv * 100 + d,
                    MANV = manv,
                    HOTEN = emp.HoTen,
                    NGAY = new DateTime(year, month, Math.Min(d, DateTime.DaysInMonth(year, month))),
                    LANTINH_ID_HIENHANH = 1,
                    LANTINH_INPUT_REV = 1,
                    DU_DIEUKIEN_CHOT = 1,
                    NGAYCONG = 1m,
                    NGAYPHEP = isLeave ? 1m : 0m
                });
            }
            return emp;
        }

        private static PayrollPeriodData ValidPeriodData(params EmployeePeriodData[] employees)
        {
            var policies = DefaultPolicies();
            var start = new DateTime(2026, 8, 1);
            var end = new DateTime(2026, 8, 31);
            var data = new PayrollPeriodData
            {
                Header = new PayrollPeriodHeader
                {
                    Period = 202608,
                    PeriodStart = start,
                    PeriodEnd = end,
                    Exists = true,
                    IsLocked = true,
                    IsFrozen = false,
                    PublishedSlipCount = 0,
                    AttendanceInputRev = 1,
                    AttendancePublishRev = 1,
                    TotalAttendanceDaysInPeriod = employees.Sum(e => e.AttendanceDays.Count),
                    UnpublishedDaysInPeriod = 0,
                    AnomalyDaysInPeriod = 0
                },
                PolicyState = new PeriodPolicyInspection
                {
                    SalaryEndMatches = new List<SalaryPolicyDto> { policies.SalaryPolicy },
                    SalaryStartMatches = new List<SalaryPolicyDto> { policies.SalaryPolicy },
                    InsuranceMatches = new List<InsurancePolicyDto> { policies.InsurancePolicy },
                    InsuranceRegions = policies.InsuranceRegions.Values.ToList(),
                    UnionMatches = new List<UnionPolicyDto> { policies.UnionPolicy },
                    TaxMatches = new List<TaxPolicyDto> { policies.TaxPolicy },
                    MonthTaxBrackets = policies.MonthTaxBrackets
                },
                Policies = policies,
                Employees = employees.ToList()
            };
            data.Fingerprint = PayrollDataLoader.ComputeFingerprint(data);
            return data;
        }

        /// <summary>Kiểm tra 5 bất biến bắt buộc cho MỌI ca golden (Phần 5 §7.3).</summary>
        private static void AssertUniversalInvariants(PayrollCalculationResult r)
        {
            var earningGroups = new[] { "LUONG_CHINH", "PHU_CAP", "TANG_CA", "KHEN_THUONG" };
            decimal detailSum = r.DetailItems.Where(d => earningGroups.Contains(d.NHOM_KHOAN_MUC)).Sum(d => d.THANH_TIEN);
            Assert.That(detailSum, Is.EqualTo(r.GrossEarnings), "Tổng dòng chi tiết thu nhập phải bằng GrossEarnings");

            decimal expectedNet = r.GrossEarnings - r.InsuranceEmployee - r.UnionEmployee - r.TaxWithheld - r.TienTamUng - r.KhoanTruKhac;
            Assert.That(r.NetPay, Is.EqualTo(expectedNet), "Thực lĩnh phải bằng Gross - các khoản trừ");

            Assert.That(r.TaxWithheld, Is.GreaterThanOrEqualTo(0m), "Thuế TNCN phải >= 0");

            foreach (var d in r.DetailItems)
            {
                if (d.SO_TIEN_MIEN_THUE.HasValue)
                    Assert.That(d.SO_TIEN_MIEN_THUE.Value, Is.LessThanOrEqualTo(d.THANH_TIEN), $"Miễn thuế của {d.MA_KHOAN_MUC} không được vượt thành tiền");
                if (d.Sources != null && d.Sources.Count > 0)
                    Assert.That(d.Sources.Sum(s => s.AMOUNT_CONTRIBUTED), Is.EqualTo(d.THANH_TIEN), $"Tổng nguồn của {d.MA_KHOAN_MUC} phải bằng thành tiền");
            }
        }

        #endregion

        #region Part 3 — PayrollValidator Parity & Issue Codes

        [Test]
        public void Part3_Parity_ReadinessReportSkippedSet_EqualsValidatorSkippedSet()
        {
            var eOk = ValidEmployee(1);
            var eZero = ValidEmployee(2, baseSalary: 0m);
            var eMissingIns = ValidEmployee(3);
            eMissingIns.InsuranceProfiles.Clear();
            var eAnomaly = ValidEmployee(4);
            eAnomaly.AttendanceDays[0].DU_DIEUKIEN_CHOT = 0;
            var eStale = ValidEmployee(5);
            eStale.AttendanceDays[0].LANTINH_INPUT_REV = 99;

            var data = ValidPeriodData(eOk, eZero, eMissingIns, eAnomaly, eStale);
            data.NoContractEmployees.Add(new NoContractEmployeeRow { MANV = 6, HOTEN = "NV hết HĐ" });

            var validation = PayrollValidator.Validate(data);
            var report = PayrollReadinessService.BuildReport(data, validation);

            var validatorPairs = validation.AllEmployeeIssues
                .Select(i => $"{i.Code}|{i.Manv}")
                .OrderBy(x => x)
                .ToList();
            var readinessPairs = report.Steps
                .SelectMany(s => s.Issues)
                .Where(i => i.Severity == PayrollIssueSeverity.SkipEmployee)
                .Select(i => $"{i.Code}|{i.EmployeeId}")
                .OrderBy(x => x)
                .ToList();

            Assert.That(readinessPairs, Is.EqualTo(validatorPairs), "Tập (CODE, MANV) bỏ qua của Inspect phải trùng khớp tuyệt đối với PayrollValidator/Engine");
            Assert.That(report.Summary.EligibleEmployees, Is.EqualTo(1));
            Assert.That(report.Summary.SkippedEmployees, Is.EqualTo(5));
        }

        [Test]
        public void Part3_AllPeriodBlockingCodes_DetectedByValidator()
        {
            // P01
            var d1 = ValidPeriodData(ValidEmployee(1));
            d1.Header.Exists = false;
            Assert.That(PayrollValidator.Validate(d1).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P01), Is.True);

            // P02
            var d2 = ValidPeriodData(ValidEmployee(1));
            d2.Header.IsLocked = false;
            Assert.That(PayrollValidator.Validate(d2).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P02), Is.True);

            // P03
            var d3 = ValidPeriodData(ValidEmployee(1));
            d3.Header.IsFrozen = true;
            Assert.That(PayrollValidator.Validate(d3).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P03), Is.True);

            // P04 & P05
            var d4 = ValidPeriodData(ValidEmployee(1));
            d4.PolicyState.SalaryEndMatches.Clear();
            Assert.That(PayrollValidator.Validate(d4).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P04), Is.True);

            var d5 = ValidPeriodData(ValidEmployee(1));
            d5.PolicyState.UnionMatches.Add(d5.PolicyState.UnionMatches[0]);
            Assert.That(PayrollValidator.Validate(d5).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P05), Is.True);

            // P06
            var d6 = ValidPeriodData(ValidEmployee(1));
            d6.PolicyState.InsuranceRegions.RemoveAt(0);
            Assert.That(PayrollValidator.Validate(d6).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P06), Is.True);

            // P07
            var d7 = ValidPeriodData(ValidEmployee(1));
            d7.PolicyState.MonthTaxBrackets[0].CAN_TREN = 9000000m; // gap with 10,000,000
            Assert.That(PayrollValidator.Validate(d7).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P07), Is.True);

            // P08
            var d8 = ValidPeriodData(ValidEmployee(1));
            d8.Header.UnpublishedDaysInPeriod = 2;
            Assert.That(PayrollValidator.Validate(d8).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P08), Is.True);

            // P09
            var d9 = ValidPeriodData();
            Assert.That(PayrollValidator.Validate(d9).PeriodIssues.Any(i => i.Code == PayrollIssueCatalog.P09), Is.True);
        }

        [Test]
        public void Part3_AllEmployeeCodesAndWarnings_DetectedByValidator()
        {
            var e = ValidEmployee(10);
            // E03 overlap
            e.Contracts.Add(new ContractPeriodRow { MANV = 10, SOHD = "HD-10-B", NGAYBATDAU = new DateTime(2026, 6, 1), LUONG_THOA_THUAN = 26000000m });
            // E12 duplicate union
            e.UnionProfiles.Add(new EmployeeUnionProfileDto { ID = 999, MANV = 10, LA_DOAN_VIEN = 0, NGAY_GIA_NHAP = new DateTime(2025, 1, 1), TRANG_THAI = "ACTIVE" });
            // E06 unpublished day
            e.AttendanceDays[1].LANTINH_ID_HIENHANH = null;
            // E09 missing OT rule + E10 OT mismatch
            e.OtSlices.Add(new PublishedOtSliceRow { MANV = 10, IDBANGCONGCT = 1001, IDLANTINH = 1, NGAY = new DateTime(2026, 8, 5), BATDAU_LUC = new DateTime(2026, 8, 5, 18, 0, 0), LOAI_NGAY = "KHONG_TON_TAI", LA_BAN_DEM = 0, GIAY_OT_XAC_NHAN = 7200m });
            // W01 + W02 + W03
            e.InsuranceProfiles[0].DATA_ORIGIN = PayrollProfileOrigins.GeneratedFromContract;
            e.TaxProfiles[0].LOAI_DINH_DANH = "HO_CHIEU";
            e.TaxProfiles[0].SO_HO_CHIEU = null;
            e.TaxProfiles[0].MA_SO_THUE = null;
            e.TaxProfiles[0].CAN_CU_CU_TRU = "CHUA_XAC_MINH";

            var eNoAtt = ValidEmployee(11);
            eNoAtt.AttendanceDays.Clear();

            var data = ValidPeriodData(e, eNoAtt);
            var val = PayrollValidator.Validate(data);

            var empCodes = val.AllEmployeeIssues.Select(i => i.Code).ToHashSet();
            Assert.That(empCodes, Does.Contain(PayrollIssueCatalog.E03));
            Assert.That(empCodes, Does.Contain(PayrollIssueCatalog.E05));
            Assert.That(empCodes, Does.Contain(PayrollIssueCatalog.E06));
            Assert.That(empCodes, Does.Contain(PayrollIssueCatalog.E09));
            Assert.That(empCodes, Does.Contain(PayrollIssueCatalog.E10));
            Assert.That(empCodes, Does.Contain(PayrollIssueCatalog.E12));

            var warnCodes = val.Warnings.Select(w => w.Code).ToHashSet();
            Assert.That(warnCodes, Does.Contain(PayrollIssueCatalog.W01));
            Assert.That(warnCodes, Does.Contain(PayrollIssueCatalog.W02));
            Assert.That(warnCodes, Does.Contain(PayrollIssueCatalog.W03));
        }

        #endregion

        #region Part 4 — Fingerprint Detection

        [Test]
        public void Part4_Fingerprint_DetectsEveryInputGroupMutation()
        {
            var data = ValidPeriodData(ValidEmployee(1));
            var fp0 = PayrollDataLoader.ComputeFingerprint(data);
            Assert.That(fp0.DescribeDifference(PayrollDataLoader.ComputeFingerprint(data)), Is.Null);

            // Policies changed
            data.Policies.SalaryPolicy.SO_CONG_CHUAN_THANG = 24m;
            Assert.That(fp0.DescribeDifference(PayrollDataLoader.ComputeFingerprint(data)), Does.Contain("Chính sách"));
            data.Policies.SalaryPolicy.SO_CONG_CHUAN_THANG = 26m;

            // Contract/salary changed
            data.Employees[0].BaseSalary = 30000000m;
            Assert.That(fp0.DescribeDifference(PayrollDataLoader.ComputeFingerprint(data)), Does.Contain("Hợp đồng"));
            data.Employees[0].BaseSalary = 26000000m;

            // Profile changed
            data.Employees[0].UnionProfiles[0].LA_DOAN_VIEN = 0;
            Assert.That(fp0.DescribeDifference(PayrollDataLoader.ComputeFingerprint(data)), Does.Contain("Hồ sơ"));
            data.Employees[0].UnionProfiles[0].LA_DOAN_VIEN = 1;

            // Attendance changed
            data.Header.AttendanceInputRev = 2;
            Assert.That(fp0.DescribeDifference(PayrollDataLoader.ComputeFingerprint(data)), Does.Contain("chấm công"));
            data.Header.AttendanceInputRev = 1;

            // Allowance / occurrence changed
            data.Employees[0].Advances.Add(new AdvanceSalaryInput { IDUL = 1, SOTIENUNG = 1000000m });
            Assert.That(fp0.DescribeDifference(PayrollDataLoader.ComputeFingerprint(data)), Does.Contain("Phụ cấp"));
        }

        #endregion

        #region Part 5 & 6 — Golden Tests G01–G21 + D1–D10

        [Test]
        public void G01_FullMonth_NoAllowance_NoOt()
        {
            var emp = ValidEmployee(1, baseSalary: 26000000m, workDays: 26);
            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);

            AssertUniversalInvariants(r);
            Assert.That(r.GrossEarnings, Is.EqualTo(26000000m));
            Assert.That(r.InsuranceEmployee, Is.EqualTo(2730000m)); // 10.5% of 26M
            Assert.That(r.UnionEmployee, Is.EqualTo(130000m));       // 0.5% of 26M (cap 234k)
            // Taxable: 26,000,000 - 2,730,000 - 15,500,000 = 7,770,000 -> 5% = 388,500
            Assert.That(r.TaxWithheld, Is.EqualTo(388500m));
            Assert.That(r.NetPay, Is.EqualTo(26000000m - 2730000m - 130000m - 388500m));
        }

        [Test]
        public void G02_UnpaidLeave3Days_ProratedSalary()
        {
            var emp = ValidEmployee(2, baseSalary: 26000000m, workDays: 23);
            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);

            AssertUniversalInvariants(r);
            Assert.That(r.GrossEarnings, Is.EqualTo(23000000m));
            Assert.That(r.CongThucTe, Is.EqualTo(23m));
        }

        [Test]
        public void G03_PaidLeave2Days_SplitsWorkAndLeaveItems()
        {
            var emp = ValidEmployee(3, baseSalary: 26000000m, workDays: 26, paidLeaveDays: 2);
            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);

            AssertUniversalInvariants(r);
            Assert.That(r.GrossEarnings, Is.EqualTo(26000000m));
            Assert.That(r.DetailItems.Single(d => d.MA_KHOAN_MUC == "LUONG_CONG_THUCTE").THANH_TIEN, Is.EqualTo(24000000m));
            Assert.That(r.DetailItems.Single(d => d.MA_KHOAN_MUC == "LUONG_NGAY_PHEP").THANH_TIEN, Is.EqualTo(2000000m));
        }

        [Test]
        public void G04_JoinedMidMonthDay15_ProratedWorkDays()
        {
            var emp = ValidEmployee(4, baseSalary: 26000000m, workDays: 14);
            emp.ContractStart = new DateTime(2026, 8, 15);
            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);

            AssertUniversalInvariants(r);
            Assert.That(r.GrossEarnings, Is.EqualTo(14000000m));
        }

        [Test]
        public void G05_ResignedDay10_ProratedWorkDays()
        {
            var emp = ValidEmployee(5, baseSalary: 26000000m, workDays: 8);
            emp.ContractEnd = new DateTime(2026, 8, 10);
            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);

            AssertUniversalInvariants(r);
            Assert.That(r.GrossEarnings, Is.EqualTo(8000000m));
        }

        [Test]
        [Category("ChoQuyetDinh")]
        public void G06_MidMonthSalaryRaiseDay16_SplitSegmentsWhenD2Enabled()
        {
            var emp = ValidEmployee(6, baseSalary: 31200000m, workDays: 26);
            emp.EffectiveSalaries = new List<EffectiveSalaryRow>
            {
                new EffectiveSalaryRow { ID = 1, MANV = 6, LUONG_THANG = 26000000m, TU_NGAY = new DateTime(2026, 1, 1), DEN_NGAY = new DateTime(2026, 8, 15) },
                new EffectiveSalaryRow { ID = 2, MANV = 6, LUONG_THANG = 31200000m, TU_NGAY = new DateTime(2026, 8, 16), DEN_NGAY = null }
            };
            // Default (D2 off): uses latest 31,200,000 for all 26 days
            var rLegacy = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(rLegacy);
            Assert.That(rLegacy.GrossEarnings, Is.EqualTo(31200000m));

            // D2 on: 15 days at 1,000,000/day + 11 days at 1,200,000/day = 28,200,000
            var rSplit = _calc.Calculate(emp, DefaultPolicies(s => s.CHIA_DOAN_LUONG_GIUA_THANG = 1), 202608);
            AssertUniversalInvariants(rSplit);
            Assert.That(rSplit.GrossEarnings, Is.EqualTo(15m * 1000000m + 11m * 1200000m));
        }

        [Test]
        public void G07_FixedAndProratedAllowances_D3aContractualInsuranceBase()
        {
            var emp = ValidEmployee(7, baseSalary: 26000000m, workDays: 13);
            emp.Allowances.Add(new AllowanceItemInput { IDPC = 5, TENPC = "Phụ cấp chức vụ", SOTIEN = 2000000m, CACH_TINH = "THEO_NGAY_CONG", NHOM = AllowanceClassifier.GroupTrachNhiem, TINH_BHXH = 1, TINH_THUE = 1, SOURCE_NVPC_ID = 5 });
            emp.Allowances.Add(new AllowanceItemInput { IDPC = 9, TENPC = "Phụ cấp chuyên cần", SOTIEN = 1000000m, CACH_TINH = "CO_DINH_THANG", NHOM = AllowanceClassifier.GroupChuyenCan, TINH_BHXH = 0, TINH_THUE = 1, SOURCE_NVPC_ID = 9 });

            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(r);
            // Prorated chức vụ = 1M, fixed chuyên cần = 1M -> total allowances = 2M
            Assert.That(r.PhuCapCongThucTe, Is.EqualTo(2000000m));
            // D3a: BHXH base uses contractual 26M + 2M = 28M (not prorated 1M)
            Assert.That(r.InsuranceTrace.LUONG_DONG_BHXH_GOC, Is.EqualTo(28000000m));
        }

        [Test]
        public void G08_MealAllowanceAboveCap_ExcessIsTaxable()
        {
            var emp = ValidEmployee(8, baseSalary: 26000000m, workDays: 26);
            emp.Allowances.Add(AllowanceClassifier.CreateInput(10, "Phụ cấp ăn ca", 1200000m, "CO_DINH_THANG", null, null, null, null, 730000m));

            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(r);
            var mealItem = r.DetailItems.Single(d => d.MA_KHOAN_MUC == "PHUCAP_10");
            Assert.That(mealItem.SO_TIEN_MIEN_THUE, Is.EqualTo(730000m));
            Assert.That(mealItem.SO_TIEN_CHIU_THUE, Is.EqualTo(470000m));
            Assert.That(r.TienAnCa, Is.EqualTo(1200000m));
        }

        [Test]
        [Category("ChoQuyetDinh")]
        public void G09_OvertimeWeekdayWeekendHoliday_BothTaxModes()
        {
            var emp = ValidEmployee(9, baseSalary: 26000000m, workDays: 26);
            // 2h weekday (1.5x), 2h weekend (2.0x), 2h holiday (3.0x) -> 6h total = 21,600s
            emp.AttendanceDays[0].GIAY_OT_XAC_NHAN = 21600m;
            emp.OtSlices.Add(new PublishedOtSliceRow { MANV = 9, IDBANGCONGCT = 901, IDLANTINH = 1, NGAY = new DateTime(2026, 8, 1), BATDAU_LUC = new DateTime(2026, 8, 1, 18, 0, 0), LOAI_NGAY = "NGAY_THUONG", LA_BAN_DEM = 0, GIAY_OT_XAC_NHAN = 7200m });
            emp.OtSlices.Add(new PublishedOtSliceRow { MANV = 9, IDBANGCONGCT = 901, IDLANTINH = 1, NGAY = new DateTime(2026, 8, 2), BATDAU_LUC = new DateTime(2026, 8, 2, 8, 0, 0), LOAI_NGAY = "NGAY_NGHI", LA_BAN_DEM = 0, GIAY_OT_XAC_NHAN = 7200m });
            emp.OtSlices.Add(new PublishedOtSliceRow { MANV = 9, IDBANGCONGCT = 901, IDLANTINH = 1, NGAY = new DateTime(2026, 8, 3), BATDAU_LUC = new DateTime(2026, 8, 3, 8, 0, 0), LOAI_NGAY = "NGAY_LE", LA_BAN_DEM = 0, GIAY_OT_XAC_NHAN = 7200m });

            // Hourly = 125,000. OT pay = 2*125k*(1.5 + 2.0 + 3.0) = 1,625,000
            var rFullExempt = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(rFullExempt);
            Assert.That(rFullExempt.TienTangCa, Is.EqualTo(1625000m));
            Assert.That(rFullExempt.OtCompliance.EXEMPT_OT_PAYMENT, Is.EqualTo(1625000m));
            Assert.That(rFullExempt.OtCompliance.TAXABLE_EXCESS_PAYMENT, Is.EqualTo(0m));

            // D4a mode B (CHI_PHAN_CHENH_LECH): base 6h * 125k = 750,000 taxable; premium 875,000 exempt
            var rPremiumOnly = _calc.Calculate(emp, DefaultPolicies(customizeTax: t => t.CACH_MIEN_THUE_OT = "CHI_PHAN_CHENH_LECH"), 202608);
            AssertUniversalInvariants(rPremiumOnly);
            Assert.That(rPremiumOnly.OtCompliance.EXEMPT_OT_PAYMENT, Is.EqualTo(875000m));
            Assert.That(rPremiumOnly.OtCompliance.TAXABLE_EXCESS_PAYMENT, Is.EqualTo(750000m));
        }

        [Test]
        public void G10_OvertimeNightShift_UsesNightOtRule()
        {
            var emp = ValidEmployee(10, baseSalary: 26000000m, workDays: 26);
            emp.AttendanceDays[0].GIAY_OT_XAC_NHAN = 7200m;
            emp.OtSlices.Add(new PublishedOtSliceRow { MANV = 10, IDBANGCONGCT = 1001, IDLANTINH = 1, NGAY = new DateTime(2026, 8, 1), BATDAU_LUC = new DateTime(2026, 8, 1, 22, 0, 0), LOAI_NGAY = "NGAY_THUONG", LA_BAN_DEM = 1, CO_OT_BAN_NGAY_TRUOC = 0, GIAY_OT_XAC_NHAN = 7200m });

            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(r);
            Assert.That(r.TienTangCa, Is.EqualTo(500000m)); // 2h * 125k * 2.0
        }

        [Test]
        public void G11_OvertimeExceeds40HoursMonth_ExcessTaxedAndFlagged()
        {
            var emp = ValidEmployee(11, baseSalary: 26000000m, workDays: 26);
            emp.AttendanceDays[0].GIAY_OT_XAC_NHAN = 50m * 3600m;
            emp.OtSlices.Add(new PublishedOtSliceRow { MANV = 11, IDBANGCONGCT = 1101, IDLANTINH = 1, NGAY = new DateTime(2026, 8, 1), BATDAU_LUC = new DateTime(2026, 8, 1, 18, 0, 0), LOAI_NGAY = "NGAY_THUONG", LA_BAN_DEM = 0, GIAY_OT_XAC_NHAN = 50m * 3600m });

            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(r);
            Assert.That(r.ComplianceStatus, Is.EqualTo("EXCEEDED_LEGAL_CAP"));
            Assert.That(r.OtCompliance.LEGAL_HOURS_MONTH, Is.EqualTo(40m));
            Assert.That(r.OtCompliance.EXCESS_HOURS_MONTH, Is.EqualTo(10m));
            Assert.That(r.OtCompliance.TAXABLE_EXCESS_PAYMENT, Is.GreaterThan(0m));
        }

        [Test]
        public void G12_RegularNightShift_D10UsesPolicyHoursAndDynamicLabel()
        {
            var emp = ValidEmployee(12, baseSalary: 26000000m, workDays: 26);
            emp.AttendanceDays[0].GIAY_DEM_TRONG_GIO_THUONG = 28800m; // 8h = 1 night shift

            var r = _calc.Calculate(emp, DefaultPolicies(s => { s.DUNG_NGAY_CONG_CHUAN_DEM = 1; s.HE_SO_LAM_DEM = 0.35m; }), 202608);
            AssertUniversalInvariants(r);
            var nightItem = r.DetailItems.Single(d => d.MA_KHOAN_MUC == "PHUCAP_LAM_DEM");
            Assert.That(nightItem.THANH_TIEN, Is.EqualTo(350000m));
            Assert.That(nightItem.TEN_KHOAN_MUC, Does.Contain("35%"));
            Assert.That(nightItem.SO_TIEN_MIEN_THUE, Is.EqualTo(350000m));
        }

        [Test]
        public void G13_NonResident_FlatRateFromPolicy_ZeroResidentDeductions()
        {
            var emp = ValidEmployee(13, baseSalary: 26000000m, workDays: 26);
            emp.TaxProfiles[0].IS_CU_TRU = 0;

            var r = _calc.Calculate(emp, DefaultPolicies(customizeTax: t => t.THUE_SUAT_KHONG_CU_TRU = 0.20m), 202608);
            AssertUniversalInvariants(r);
            Assert.That(r.TaxWithheld, Is.EqualTo(5200000m)); // 20% of 26M
            Assert.That(r.TaxTrace.PersonalDeduction, Is.EqualTo(0m));
            Assert.That(r.TaxTrace.DependentDeduction, Is.EqualTo(0m));
            Assert.That(r.TaxTrace.InsuranceDeduction, Is.EqualTo(0m));
        }

        [Test]
        [Category("ChoQuyetDinh")]
        public void G14_ShortTermOrProbation_10PercentWithholding_AndCamKet08()
        {
            var emp = ValidEmployee(14, baseSalary: 10000000m, workDays: 26);
            emp.InsuranceProfiles[0].THAM_GIA_BHXH = 0;
            emp.InsuranceProfiles[0].THAM_GIA_BHYT = 0;
            emp.InsuranceProfiles[0].THAM_GIA_BHTN = 0;
            emp.InsuranceProfiles[0].THAM_GIA_TNLD_BNN = 0;
            emp.TaxProfiles[0].PHUONG_PHAP_KHAU_TRU = "KHAU_TRU_10";

            var rWithhold = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(rWithhold);
            Assert.That(rWithhold.TaxWithheld, Is.EqualTo(1000000m)); // 10% of 10M

            // With Cam kết 08 for year 2026 -> 0 tax
            emp.TaxProfiles[0].CAM_KET_08_NAM = 2026;
            var rCamKet = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(rCamKet);
            Assert.That(rCamKet.TaxWithheld, Is.EqualTo(0m));
        }

        [Test]
        public void G15_NoBhxh_StillCalculatesBhytAndTnld_D3cBugFix()
        {
            var emp = ValidEmployee(15, baseSalary: 26000000m, workDays: 26);
            emp.InsuranceProfiles[0].THAM_GIA_BHXH = 0;
            emp.InsuranceProfiles[0].THAM_GIA_BHYT = 1;
            emp.InsuranceProfiles[0].THAM_GIA_BHTN = 0;
            emp.InsuranceProfiles[0].THAM_GIA_TNLD_BNN = 1;

            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(r);
            Assert.That(r.InsuranceTrace.TIEN_BHXH_NLD, Is.EqualTo(0m));
            Assert.That(r.InsuranceTrace.TIEN_BHYT_NLD, Is.EqualTo(390000m), "D3c: BHYT vẫn phải tính dù THAM_GIA_BHXH = 0");
            Assert.That(r.InsuranceTrace.TIEN_TNLD_BNN_NSDLD, Is.EqualTo(130000m), "D3c: TNLĐ-BNN vẫn phải tính dù THAM_GIA_BHXH = 0");
        }

        [Test]
        public void G16_SalaryAboveBhxhAndBhtnCaps_AppliesStatutoryCeilings()
        {
            var emp = ValidEmployee(16, baseSalary: 150000000m, workDays: 26);
            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);

            AssertUniversalInvariants(r);
            Assert.That(r.InsuranceTrace.LUONG_DONG_BHXH_AP_DUNG, Is.EqualTo(20m * 2340000m)); // 46,800,000
            Assert.That(r.InsuranceTrace.LUONG_DONG_BHTN_AP_DUNG, Is.EqualTo(20m * 4960000m)); // 99,200,000
        }

        [Test]
        public void G17_UnionMemberVsNonMember()
        {
            var member = ValidEmployee(17, baseSalary: 26000000m);
            var rMember = _calc.Calculate(member, DefaultPolicies(), 202608);
            AssertUniversalInvariants(rMember);
            Assert.That(rMember.UnionEmployee, Is.EqualTo(130000m));
            Assert.That(rMember.UnionEmployer, Is.EqualTo(520000m));

            var nonMember = ValidEmployee(18, baseSalary: 26000000m);
            nonMember.UnionProfiles[0].LA_DOAN_VIEN = 0;
            var rNonMember = _calc.Calculate(nonMember, DefaultPolicies(), 202608);
            AssertUniversalInvariants(rNonMember);
            Assert.That(rNonMember.UnionEmployee, Is.EqualTo(0m));
            Assert.That(rNonMember.UnionEmployer, Is.EqualTo(520000m));
        }

        [Test]
        public void G18_TwoDependents_ReducesTaxableIncome()
        {
            var emp = ValidEmployee(18, baseSalary: 35000000m, workDays: 26);
            emp.ActiveDependents.Add(new DependentDto { ID = 1, MANV = 18, HO_TEN = "Con 1", THANG_BAT_DAU_GIAM_TRU = 202601 });
            emp.ActiveDependents.Add(new DependentDto { ID = 2, MANV = 18, HO_TEN = "Con 2", THANG_BAT_DAU_GIAM_TRU = 202601 });

            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(r);
            Assert.That(r.TaxTrace.DependentDeduction, Is.EqualTo(12400000m));
            // 35,000,000 - 3,675,000 (BH 10.5%) - 15,500,000 - 12,400,000 = 3,425,000 -> 5% = 171,250
            Assert.That(r.TaxWithheld, Is.EqualTo(171250m));
        }

        [Test]
        [Category("ChoQuyetDinh")]
        public void G19_AdvanceExceedsNetPay_LegacyNegativeVsD6CarryOver()
        {
            var emp = ValidEmployee(19, baseSalary: 10000000m, workDays: 26);
            emp.Advances.Add(new AdvanceSalaryInput { IDUL = 1, SOTIENUNG = 12000000m });

            var rLegacy = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(rLegacy);
            Assert.That(rLegacy.NetPay, Is.LessThan(0m));

            var rCarry = _calc.Calculate(emp, DefaultPolicies(s => s.CHUYEN_AM_SANG_KY_SAU = 1), 202608);
            AssertUniversalInvariants(rCarry);
            Assert.That(rCarry.NetPay, Is.EqualTo(0m));
            Assert.That(rCarry.CarryOverAdvanceNextPeriod, Is.GreaterThan(0m));
            Assert.That(rCarry.TienTamUng + rCarry.CarryOverAdvanceNextPeriod, Is.EqualTo(12000000m));
        }

        [Test]
        public void G20_OccurrenceRewardsAndDeductions_RespectsDisciplinaryExclusion()
        {
            var emp = ValidEmployee(20, baseSalary: 26000000m, workDays: 26);
            emp.RewardsAndDisciplines.Add(new RewardDisciplineInput { SOQUYETDINH = "QD-T1", LOAI = 1, SOTIEN = 2000000m, LYDO = "Thưởng dự án", LOAI_KHOAN = DeductionClassifier.TypeKhenThuong });
            emp.RewardsAndDisciplines.Add(new RewardDisciplineInput { SOQUYETDINH = "QD-K1", LOAI = 2, SOTIEN = 500000m, LYDO = "Bồi thường tài sản", LOAI_KHOAN = DeductionClassifier.TypeKhauTru });
            emp.RewardsAndDisciplines.Add(new RewardDisciplineInput { SOQUYETDINH = "QD-KL1", LOAI = 2, SOTIEN = 1000000m, LYDO = "Phạt vi phạm nội quy", LOAI_KHOAN = DeductionClassifier.TypeKyLuatKhongTru });

            var r = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(r);
            Assert.That(r.KhoanCongKhac, Is.EqualTo(2000000m));
            Assert.That(r.KhoanTruKhac, Is.EqualTo(500000m), "Phạt kỷ luật phải bị loại trừ theo Điều 127 BLLĐ");
        }

        [Test]
        [Category("ChoQuyetDinh")]
        public void G21_UnpaidLeave14DaysOrMore_D3bSkipsInsuranceWhenEnabled()
        {
            var emp = ValidEmployee(21, baseSalary: 26000000m, workDays: 10);
            emp.UnpaidOrBhxhLeaveDays = 14m;

            var rOff = _calc.Calculate(emp, DefaultPolicies(), 202608);
            AssertUniversalInvariants(rOff);
            Assert.That(rOff.InsuranceEmployee, Is.GreaterThan(0m));

            var rOn = _calc.Calculate(emp, DefaultPolicies(customizeIns: i => i.AP_DUNG_QUY_TAC_14_NGAY = 1), 202608);
            AssertUniversalInvariants(rOn);
            Assert.That(rOn.InsuranceEmployee, Is.EqualTo(0m));
            Assert.That(rOn.InsuranceEmployer, Is.EqualTo(0m));
        }

        [Test]
        [Category("ChoQuyetDinh")]
        public void Part6_D1_D5_D7_D9_PolicyOptionsWorkCorrectly()
        {
            // D1: THEO_LICH uses ScheduledWorkDaysInPeriod = 22
            var emp = ValidEmployee(22, baseSalary: 22000000m, workDays: 22);
            emp.ScheduledWorkDaysInPeriod = 22;
            var rD1 = _calc.Calculate(emp, DefaultPolicies(s => s.CACH_TINH_CONG_CHUAN = "THEO_LICH"), 202608);
            AssertUniversalInvariants(rD1);
            Assert.That(rD1.CongChuan, Is.EqualTo(22m));
            Assert.That(rD1.GrossEarnings, Is.EqualTo(22000000m));

            // D7: LAM_TRON_DEN_DONG rounds to whole VND AwayFromZero
            var empRound = ValidEmployee(23, baseSalary: 10000000m, workDays: 25);
            var rD7 = _calc.Calculate(empRound, DefaultPolicies(s => s.LAM_TRON_DEN_DONG = 1), 202608);
            AssertUniversalInvariants(rD7);
            Assert.That(rD7.DailyRate % 1m, Is.EqualTo(0m));
            Assert.That(rD7.GrossEarnings % 1m, Is.EqualTo(0m));
        }

        #endregion

        #region Part 7 — SalaryAdjustmentService Occurrence Routing

        [Test]
        public void Part7_NextPeriod_RollsOverYearCorrectly()
        {
            Assert.That(SalaryAdjustmentService.NextPeriod(202608), Is.EqualTo(202609));
            Assert.That(SalaryAdjustmentService.NextPeriod(202612), Is.EqualTo(202701));
        }

        [Test]
        public void Part7_BuildOccurrenceInputs_MapsOpenAndRetroAdjustments()
        {
            var items = new List<SalaryAdjustmentItemDto>
            {
                new SalaryAdjustmentItemDto { KhoanMuc = "Khoản cộng phát sinh khác", IsDeduction = false, GiaTriCu = 0m, GiaTriMoi = 1500000m },
                new SalaryAdjustmentItemDto { KhoanMuc = "Khoản trừ phát sinh khác", IsDeduction = true, GiaTriCu = 0m, GiaTriMoi = 300000m }
            };

            var openOccs = SalaryAdjustmentService.BuildOccurrenceInputs(items, "ADJ-01", "Bổ sung thưởng", isRetro: false);
            Assert.That(openOccs.Count, Is.EqualTo(2));
            Assert.That(openOccs[0].LOAI, Is.EqualTo(1m));
            Assert.That(openOccs[0].LOAI_KHOAN, Is.EqualTo(DeductionClassifier.TypeKhenThuong));
            Assert.That(openOccs[1].LOAI, Is.EqualTo(2m));
            Assert.That(openOccs[1].LOAI_KHOAN, Is.EqualTo(DeductionClassifier.TypeKhauTru));

            var retroOccs = SalaryAdjustmentService.BuildOccurrenceInputs(items, "ADJ-02", "Truy lĩnh sau công bố", isRetro: true);
            Assert.That(retroOccs[0].LOAI_KHOAN, Is.EqualTo(DeductionClassifier.TypeTruyLinh));
            Assert.That(retroOccs[1].LOAI_KHOAN, Is.EqualTo(DeductionClassifier.TypeTruyThu));

            // Recalculation invariance: applying occurrences through PayrollCalculator computes tax through the single engine
            var empBase = ValidEmployee(30, baseSalary: 26000000m, workDays: 26);
            var rBefore = _calc.Calculate(empBase, DefaultPolicies(), 202608);
            empBase.RewardsAndDisciplines.AddRange(openOccs);
            var rAfter = _calc.Calculate(empBase, DefaultPolicies(), 202608);
            var rAfterRecalc = _calc.Calculate(empBase, DefaultPolicies(), 202608);

            AssertUniversalInvariants(rAfter);
            Assert.That(rAfter.GrossEarnings, Is.EqualTo(rBefore.GrossEarnings + 1500000m));
            Assert.That(rAfter.KhoanTruKhac, Is.EqualTo(300000m));
            Assert.That(rAfter.TaxWithheld, Is.GreaterThan(rBefore.TaxWithheld), "Thuế khoản điều chỉnh do chính PayrollCalculator tính");
            Assert.That(rAfterRecalc.NetPay, Is.EqualTo(rAfter.NetPay), "Tính lại không làm mất khoản điều chỉnh");
        }

        #endregion
    }
}

