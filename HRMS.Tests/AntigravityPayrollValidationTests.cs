using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Bu;
using Bu.CLASS_CHAMCONG;
using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using DA;
using NUnit.Framework;
using QLyNSu.FORM_CHAMCONG;

namespace HRMS.Tests
{
    [TestFixture]
    public class AntigravityPayrollValidationTests
    {
        // =========================================================================
        // A1. Chặn khóa sổ kỳ công khi công chưa sẵn sàng
        // =========================================================================

        [Test]
        public void A1_LockAssessment_EmptyPeriod_BlocksWithLockNotReady()
        {
            var result = KYCONG.AssessLockAttendance(202612, new List<PeriodLockDayRow>());
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo("LOCK_NOT_READY"));
            Assert.That(result.Message, Does.Contain("12/2026"));
            Assert.That(result.Message, Does.Contain("chưa khóa được"));
        }

        [Test]
        public void A1_LockAssessment_UnpublishedDays_IncludesDayAndEmployeeCounts()
        {
            var rows = new List<PeriodLockDayRow>
            {
                new PeriodLockDayRow { MANV = 10, HOTEN = "Nguyễn Văn A", NGAY = new DateTime(2026, 12, 1), UNPUBLISHED = 1 },
                new PeriodLockDayRow { MANV = 10, HOTEN = "Nguyễn Văn A", NGAY = new DateTime(2026, 12, 2), UNPUBLISHED = 1 },
                new PeriodLockDayRow { MANV = 11, HOTEN = "Trần Thị B", NGAY = new DateTime(2026, 12, 1), UNPUBLISHED = 1 },
                new PeriodLockDayRow { MANV = 12, HOTEN = "Lê Văn C", NGAY = new DateTime(2026, 12, 1), UNPUBLISHED = 0 }
            };

            var result = KYCONG.AssessLockAttendance(202612, rows);
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo("LOCK_NOT_READY"));
            Assert.That(result.Message, Does.Contain("12/2026"));
            Assert.That(result.Message, Does.Contain("3 ngày chưa công bố (2 nhân viên)"));
            Assert.That(result.Blockers.Count, Is.EqualTo(3));
            Assert.That(result.Assessment.UnpublishedDays, Is.EqualTo(3));
            Assert.That(result.Assessment.UnpublishedEmployees, Is.EqualTo(2));
        }

        [Test]
        public void A1_LockAssessment_AnomalyAndStaleDays_CombinesAllCountsAndDetails()
        {
            var rows = new List<PeriodLockDayRow>
            {
                new PeriodLockDayRow { MANV = 25, HOTEN = "Phạm Văn D", NGAY = new DateTime(2026, 12, 3), UNPUBLISHED = 1 },
                new PeriodLockDayRow { MANV = 25, HOTEN = "Phạm Văn D", NGAY = new DateTime(2026, 12, 4), ANOMALY = 1, ANOMALY_DETAIL = "Thiếu giờ ra ca HC" },
                new PeriodLockDayRow { MANV = 31, HOTEN = "Võ Thị E", NGAY = new DateTime(2026, 12, 4), ANOMALY = 1, ANOMALY_DETAIL = "Vắng chưa xác nhận" },
                new PeriodLockDayRow { MANV = 40, HOTEN = "Đỗ Văn F", NGAY = new DateTime(2026, 12, 5), STALE = 1 }
            };

            var result = KYCONG.AssessLockAttendance(202612, rows);
            Assert.That(result.Success, Is.False);
            Assert.That(result.ErrorCode, Is.EqualTo("LOCK_NOT_READY"));
            Assert.That(result.Message, Does.Contain("1 ngày chưa công bố (1 nhân viên)"));
            Assert.That(result.Message, Does.Contain("2 ngày bất thường (2 nhân viên)"));
            Assert.That(result.Message, Does.Contain("1 ngày lệch phiên bản (1 nhân viên)"));
            Assert.That(result.Blockers.Count, Is.EqualTo(4));
            Assert.That(result.Blockers.Any(b => b.Manv == 25 && b.ReasonText.Contains("Thiếu giờ ra")), Is.True);
        }

        [Test]
        public void A1_LockAssessment_AllReady_Succeeds()
        {
            var rows = new List<PeriodLockDayRow>
            {
                new PeriodLockDayRow { MANV = 1, HOTEN = "A", NGAY = new DateTime(2026, 12, 1), UNPUBLISHED = 0, ANOMALY = 0, STALE = 0 },
                new PeriodLockDayRow { MANV = 2, HOTEN = "B", NGAY = new DateTime(2026, 12, 1), UNPUBLISHED = 0, ANOMALY = 0, STALE = 0 }
            };

            var result = KYCONG.AssessLockAttendance(202612, rows);
            Assert.That(result.Success, Is.True);
            Assert.That(result.Blockers, Is.Empty);
        }

        // =========================================================================
        // A2. Hợp đồng lao động: chặn lỗi ngay khi lưu
        // =========================================================================

        private static TB_HOPDONG MakeContract(string sohd, decimal manv, DateTime start, DateTime? end, decimal? loai = 1m, decimal? luong = 15000000m, DateTime? delDate = null)
        {
            return new TB_HOPDONG
            {
                SOHD = sohd,
                MANV = manv,
                NGAYBATDAU = start,
                NGAYKETTHUC = end,
                LOAIHD = loai,
                LUONG_THOA_THUAN = luong,
                DEL_DATE = delDate
            };
        }

        [Test]
        public void A2_ContractOverlap_FiniteRanges_ThrowsWithConflictSoHdAndSuggestedEndDate()
        {
            var existing = new[] { MakeContract("HD-0120", 25, new DateTime(2026, 1, 1), new DateTime(2026, 12, 15)) };
            var candidate = MakeContract("HD-0123", 25, new DateTime(2026, 12, 10), new DateTime(2027, 12, 9));

            var ex = Assert.Throws<PayrollIssueException>(() => HOPDONGLAODONG.ValidateContractForSave(candidate, existing, "Nguyễn Văn A"));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.E03));
            Assert.That(ex.Message, Does.Contain("HD-0120"));
            Assert.That(ex.Message, Does.Contain("HD-0123"));
            Assert.That(ex.Message, Does.Contain("09/12/2026"));
            Assert.That(ex.Message, Does.Contain("NV 25"));
            Assert.That(ex.Issue.Args["CONFLICT_SOHD"], Is.EqualTo("HD-0120"));
        }

        [Test]
        public void A2_ContractOverlap_OpenEndedExisting_ThrowsWithSuggestedEndDate()
        {
            var existing = new[] { MakeContract("HD-0010", 25, new DateTime(2025, 1, 1), null) };
            var candidate = MakeContract("HD-0200", 25, new DateTime(2026, 6, 1), new DateTime(2027, 5, 31));

            var ex = Assert.Throws<PayrollIssueException>(() => HOPDONGLAODONG.ValidateContractForSave(candidate, existing, "Nguyễn Văn A"));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.E03));
            Assert.That(ex.Message, Does.Contain("HD-0010"));
            Assert.That(ex.Message, Does.Contain("không thời hạn"));
            Assert.That(ex.Message, Does.Contain("31/05/2026"));
        }

        [Test]
        public void A2_ContractAdjacentOrSameOrDeleted_Succeeds()
        {
            var existing = new[]
            {
                MakeContract("HD-0120", 25, new DateTime(2026, 1, 1), new DateTime(2026, 12, 9)),
                MakeContract("HD-DEL", 25, new DateTime(2026, 1, 1), null, delDate: DateTime.Today),
                MakeContract("HD-0123", 25, new DateTime(2026, 12, 10), new DateTime(2027, 12, 9)) // updating self
            };
            var candidate = MakeContract("HD-0123", 25, new DateTime(2026, 12, 10), new DateTime(2027, 12, 31));

            Assert.DoesNotThrow(() => HOPDONGLAODONG.ValidateContractForSave(candidate, existing, "Nguyễn Văn A"));
        }

        [Test]
        public void A2_ContractMissingLoaiHd_ThrowsE04WithSpecificMessage()
        {
            var candidate = MakeContract("HD-0125", 25, new DateTime(2026, 12, 1), new DateTime(2027, 11, 30), loai: null, luong: 12000000m);

            var ex = Assert.Throws<PayrollIssueException>(() => HOPDONGLAODONG.ValidateContractForSave(candidate, Array.Empty<TB_HOPDONG>(), "Trần Văn B"));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollValidationIssues.E04_THIEU_LOAI_HOP_DONG));
            Assert.That(ex.Message, Does.Contain("HD-0125"));
            Assert.That(ex.Message, Does.Contain("NV 25"));
            Assert.That(ex.Message, Does.Contain("loại hợp đồng"));
        }

        [TestCase(0)]
        [TestCase(-500000)]
        public void A2_ContractZeroOrNegativeSalary_ThrowsE02WithValue(decimal salary)
        {
            var candidate = MakeContract("HD-0126", 30, new DateTime(2026, 12, 1), new DateTime(2027, 11, 30), loai: 1m, luong: salary);

            var ex = Assert.Throws<PayrollIssueException>(() => HOPDONGLAODONG.ValidateContractForSave(candidate, Array.Empty<TB_HOPDONG>(), "Lê Thị C"));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.E02));
            Assert.That(ex.Message, Does.Contain("HD-0126"));
            Assert.That(ex.Message, Does.Contain("NV 30"));
            Assert.That(ex.Message, Does.Contain("lớn hơn 0"));
        }

        [Test]
        public void A2_ContractEndBeforeStart_ThrowsWithBothDates()
        {
            var candidate = MakeContract("HD-0127", 30, new DateTime(2026, 12, 15), new DateTime(2026, 12, 1));

            var ex = Assert.Throws<PayrollIssueException>(() => HOPDONGLAODONG.ValidateContractForSave(candidate, Array.Empty<TB_HOPDONG>(), "Lê Thị C"));
            Assert.That(ex.Message, Does.Contain("01/12/2026"));
            Assert.That(ex.Message, Does.Contain("15/12/2026"));
        }

        // =========================================================================
        // A3. Cấu hình chính sách: trùng hiệu lực, đủ 4 vùng BHXH, đủ 5 bậc thuế, ORA-20021..20026
        // =========================================================================

        [TestCase("SALARY")]
        [TestCase("INSURANCE")]
        [TestCase("UNION")]
        [TestCase("TAX")]
        public void A3_PolicyOverlap_ActiveRecords_ThrowsP05WithCodesAndSuggestedEndDate(string policyType)
        {
            var existing = new[]
            {
                new PolicyRangeRecord { Id = 1, Code = "CS-01", StartDate = new DateTime(2026, 1, 1), EndDate = null, Status = "ACTIVE" }
            };
            var candidate = new PolicyRangeRecord { Id = 2, Code = "CS-02", StartDate = new DateTime(2026, 12, 1), EndDate = null, Status = "ACTIVE" };

            var ex = Assert.Throws<PayrollIssueException>(() => PayrollValidationIssues.ValidatePolicyDateOverlap(policyType, candidate, existing));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.P05));
            Assert.That(ex.Message, Does.Contain("CS-01"));
            Assert.That(ex.Message, Does.Contain("CS-02"));
            Assert.That(ex.Message, Does.Contain("30/11/2026"));
        }

        [Test]
        public void A3_PolicyOverlap_AdjacentOrInactive_Succeeds()
        {
            var existing = new[]
            {
                new PolicyRangeRecord { Id = 1, Code = "CS-01", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 11, 30), Status = "ACTIVE" },
                new PolicyRangeRecord { Id = 3, Code = "CS-OLD", StartDate = new DateTime(2026, 1, 1), EndDate = null, Status = "INACTIVE" }
            };
            var candidate = new PolicyRangeRecord { Id = 2, Code = "CS-02", StartDate = new DateTime(2026, 12, 1), EndDate = null, Status = "ACTIVE" };

            Assert.DoesNotThrow(() => PayrollValidationIssues.ValidatePolicyDateOverlap("SALARY", candidate, existing));
        }

        [Test]
        public void A3_BhxhRegions_MissingRegion4_ThrowsP06WithCountAndMissingRegion()
        {
            var regions = new[]
            {
                new BhxhRegionRecord { PolicyId = 10, VungLuong = 1, LuongToiThieuThang = 4960000 },
                new BhxhRegionRecord { PolicyId = 10, VungLuong = 2, LuongToiThieuThang = 4410000 },
                new BhxhRegionRecord { PolicyId = 10, VungLuong = 3, LuongToiThieuThang = 3860000 }
            };

            var ex = Assert.Throws<PayrollIssueException>(() => PayrollValidationIssues.ValidateBhxhRegionsComplete(10, "BHXH-2026-01", regions));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.P06));
            Assert.That(ex.Message, Does.Contain("BHXH-2026-01"));
            Assert.That(ex.Message, Does.Contain("3/4"));
            Assert.That(ex.Message, Does.Contain("thiếu vùng 4"));
        }

        [Test]
        public void A3_BhxhRegions_DuplicateRegion_ThrowsP06()
        {
            var regions = new[]
            {
                new BhxhRegionRecord { PolicyId = 10, VungLuong = 1 },
                new BhxhRegionRecord { PolicyId = 10, VungLuong = 1 },
                new BhxhRegionRecord { PolicyId = 10, VungLuong = 2 },
                new BhxhRegionRecord { PolicyId = 10, VungLuong = 3 },
                new BhxhRegionRecord { PolicyId = 10, VungLuong = 4 }
            };

            var ex = Assert.Throws<PayrollIssueException>(() => PayrollValidationIssues.ValidateBhxhRegionsComplete(10, "BHXH-2026-01", regions));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.P06));
            Assert.That(ex.Message, Does.Contain("trùng vùng 1"));
        }

        [Test]
        public void A3_BhxhRegions_AllFourPresent_Succeeds()
        {
            var regions = Enumerable.Range(1, 4).Select(v => new BhxhRegionRecord { PolicyId = 10, VungLuong = v, LuongToiThieuThang = 4000000 }).ToList();
            Assert.DoesNotThrow(() => PayrollValidationIssues.ValidateBhxhRegionsComplete(10, "BHXH-2026-01", regions));
        }

        private static List<TaxBracketValidationRecord> MakeValid5MonthlyBrackets(decimal policyId = 20)
        {
            return new List<TaxBracketValidationRecord>
            {
                new TaxBracketValidationRecord { Id = 1, PolicyId = policyId, PeriodType = "MONTH", BacThue = 1, CanDuoi = 0m, CanTren = 10000000m, ThueSuat = 0.05m },
                new TaxBracketValidationRecord { Id = 2, PolicyId = policyId, PeriodType = "MONTH", BacThue = 2, CanDuoi = 10000000m, CanTren = 30000000m, ThueSuat = 0.10m },
                new TaxBracketValidationRecord { Id = 3, PolicyId = policyId, PeriodType = "MONTH", BacThue = 3, CanDuoi = 30000000m, CanTren = 60000000m, ThueSuat = 0.20m },
                new TaxBracketValidationRecord { Id = 4, PolicyId = policyId, PeriodType = "MONTH", BacThue = 4, CanDuoi = 60000000m, CanTren = 100000000m, ThueSuat = 0.30m },
                new TaxBracketValidationRecord { Id = 5, PolicyId = policyId, PeriodType = "MONTH", BacThue = 5, CanDuoi = 100000000m, CanTren = null, ThueSuat = 0.35m }
            };
        }

        [Test]
        public void A3_TaxBrackets_Valid5Contiguous_Succeeds()
        {
            Assert.DoesNotThrow(() => PayrollValidationIssues.ValidateMonthlyTaxBrackets(20, "TAX-2026", MakeValid5MonthlyBrackets()));
        }

        [Test]
        public void A3_TaxBrackets_MissingBracket_ThrowsP07WithCountAndMissingLevel()
        {
            var brackets = MakeValid5MonthlyBrackets().Take(4).ToList();
            var ex = Assert.Throws<PayrollIssueException>(() => PayrollValidationIssues.ValidateMonthlyTaxBrackets(20, "TAX-2026", brackets));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.P07));
            Assert.That(ex.Message, Does.Contain("TAX-2026"));
            Assert.That(ex.Message, Does.Contain("4/5"));
            Assert.That(ex.Message, Does.Contain("thiếu bậc 5"));
        }

        [Test]
        public void A3_TaxBrackets_ContinuityGap_ThrowsP07NamingBothBracketsAndGapAmount()
        {
            var brackets = MakeValid5MonthlyBrackets();
            brackets[2].CanDuoi = 32000000m; // bậc 2 kết thúc 30M, bậc 3 bắt đầu 32M -> hở 2M

            var ex = Assert.Throws<PayrollIssueException>(() => PayrollValidationIssues.ValidateMonthlyTaxBrackets(20, "TAX-2026", brackets));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.P07));
            Assert.That(ex.Message, Does.Contain("TAX-2026"));
            Assert.That(ex.Message, Does.Contain("bậc 2"));
            Assert.That(ex.Message, Does.Contain("bậc 3"));
            Assert.That(ex.Message, Does.Contain("hở"));
            Assert.That(ex.Message, Does.Contain("2.000.000"));
        }

        [Test]
        public void A3_TaxBrackets_LastBracketHasUpperBound_ThrowsP07()
        {
            var brackets = MakeValid5MonthlyBrackets();
            brackets[4].CanTren = 200000000m;

            var ex = Assert.Throws<PayrollIssueException>(() => PayrollValidationIssues.ValidateMonthlyTaxBrackets(20, "TAX-2026", brackets));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.P07));
            Assert.That(ex.Message, Does.Contain("bậc 5"));
            Assert.That(ex.Message, Does.Contain("để trống cận trên"));
        }

        [Test]
        public void A3_TaxBrackets_SingleBracketGapAgainstNeighbor_ThrowsImmediately()
        {
            var existing = MakeValid5MonthlyBrackets().Where(b => b.BacThue != 3).ToList();
            var badBac3 = new TaxBracketValidationRecord { Id = null, PolicyId = 20, PeriodType = "MONTH", BacThue = 3, CanDuoi = 31000000m, CanTren = 60000000m, ThueSuat = 0.20m };

            var ex = Assert.Throws<PayrollIssueException>(() => PayrollValidationIssues.ValidateSingleMonthlyTaxBracketAgainstExisting(20, "TAX-2026", badBac3, existing));
            Assert.That(ex.Issue.Code, Is.EqualTo(PayrollIssueCatalog.P07));
            Assert.That(ex.Message, Does.Contain("bậc 2"));
            Assert.That(ex.Message, Does.Contain("bậc 3"));
        }

        [TestCase(20021)]
        [TestCase(20022)]
        [TestCase(20023)]
        [TestCase(20024)]
        [TestCase(20025)]
        [TestCase(20026)]
        public void A3_OraclePolicyLockErrors_ReturnVietnameseMessageAndGuidance(int oraCode)
        {
            var simulated = new Exception($"ORA-{oraCode}: Policy is referenced by payroll; NGAY_HET_HIEU_LUC must be on or after 2026-11-30");
            string msg = PayrollValidationIssues.TryFormatOraclePolicyLockError(simulated);

            Assert.That(msg, Is.Not.Null);
            Assert.That(msg, Does.Contain($"ORA-{oraCode}"));
            Assert.That(msg, Does.Contain("30/11/2026"));
            Assert.That(msg, Does.Contain("tạo chính sách mới"));
            Assert.That(msg, Does.Contain("kết thúc bản cũ"));
            Assert.That(msg, Does.Contain("NGAY_HET_HIEU_LUC"));
        }

        [Test]
        public void A3_NonPolicyLockOracleError_ReturnsNull()
        {
            var other = new Exception("ORA-00942: table or view does not exist");
            Assert.That(PayrollValidationIssues.TryFormatOraclePolicyLockError(other), Is.Null);
        }

        // =========================================================================
        // A4. Vùng lương theo công ty
        // =========================================================================

        [TestCase(null)]
        [TestCase(0)]
        [TestCase(5)]
        public void A4_CompanyValidation_InvalidOrMissingWageRegion_Throws(int? vung)
        {
            var company = new TB_CONGTY { IDCTY = 1, TENCTY = "Công ty ABC", VUNG_LUONG = vung };
            var ex = Assert.Throws<BusinessException>(() => CONGTY.ValidateCompany(company));
            Assert.That(ex.ErrorCode, Is.EqualTo(PayrollValidationIssues.COMPANY_WAGE_REGION_REQUIRED));
            Assert.That(ex.Message, Does.Contain("Công ty ABC"));
            Assert.That(ex.TargetField, Is.EqualTo("VUNG_LUONG"));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void A4_CompanyValidation_ValidWageRegion_Succeeds(int vung)
        {
            var company = new TB_CONGTY { IDCTY = 1, TENCTY = "Công ty ABC", VUNG_LUONG = vung };
            Assert.DoesNotThrow(() => CONGTY.ValidateCompany(company));
        }

        // =========================================================================
        // A5. Công bố lương: chi tiết mã chặn & giới hạn tối đa 20 NV
        // =========================================================================

        private static PayrollPublicationReview InvokeBuildReview(int period, bool locked, List<PayrollPublicationRow> rows)
        {
            var method = typeof(PayrollPublicationService).GetMethod("BuildReview", BindingFlags.NonPublic | BindingFlags.Static);
            return (PayrollPublicationReview)method.Invoke(null, new object[] { period, locked, true, rows });
        }

        private static PayrollPublicationRow MakeValidPubRow(decimal manv, string hoten, DateTime? calcAt = null)
        {
            return new PayrollPublicationRow
            {
                IDBL = manv * 10,
                MANV = manv,
                HOTEN = hoten,
                STATUS = "CALCULATED",
                RUN_ID = 1,
                RUN_STATUS = "SUCCESS",
                RUN_ERRORS = 0,
                CALCULATED_AT = calcAt ?? new DateTime(2026, 12, 3, 8, 41, 0),
                GROSS = 10000000m,
                NET = 8500000m,
                INSURANCE = 1000000m,
                UNION_FEE = 500000m,
                SOURCES = 22,
                INPUT_AT_CALC = 2,
                PUBLISH_AT_CALC = 2,
                CURRENT_INPUT = 2,
                CURRENT_PUBLISH = 2
            };
        }

        [Test]
        public void A5_PublicationReview_InputChanged_IncludesCountIdsTimeAndGuidance()
        {
            var calcAt = new DateTime(2026, 12, 3, 8, 41, 0);
            var rows = new List<PayrollPublicationRow>
            {
                MakeValidPubRow(25, "Nguyễn A", calcAt),
                MakeValidPubRow(31, "Trần B", calcAt),
                MakeValidPubRow(40, "Lê C", calcAt)
            };
            foreach (var r in rows) r.CURRENT_INPUT = 5;

            var review = InvokeBuildReview(202612, true, rows);
            Assert.That(review.CanPublish, Is.False);
            Assert.That(review.BlockerCodes, Does.Contain("INPUT_CHANGED"));

            var detail = review.BlockerDetails.Single(d => d.Code == "INPUT_CHANGED");
            Assert.That(detail.AffectedCount, Is.EqualTo(3));
            Assert.That(detail.Employees.Count, Is.EqualTo(3));
            Assert.That(detail.Summary, Does.Contain("3 NV"));
            Assert.That(detail.Summary, Does.Contain("25, 31, 40"));
            Assert.That(detail.Summary, Does.Contain("08:41"));

            string guidance = FrmPayrollPublication.Guidance("INPUT_CHANGED", detail);
            Assert.That(guidance, Does.Contain("3 NV"));
            Assert.That(guidance, Does.Contain("25, 31, 40"));
            Assert.That(guidance, Does.Contain("08:41"));
        }

        [Test]
        public void A5_PublicationReview_CapsBlockerEmployeesAt20AndTracksNegativeNet()
        {
            var rows = new List<PayrollPublicationRow>();
            for (int i = 1; i <= 25; i++)
            {
                var r = MakeValidPubRow(i, $"NV {i}");
                r.CURRENT_INPUT = 99; // trigger INPUT_CHANGED for all 25
                if (i <= 2)
                {
                    r.ADVANCE = 12000000m;
                    r.NET = -3500000m;
                }
                rows.Add(r);
            }

            var review = InvokeBuildReview(202612, true, rows);
            var detail = review.BlockerDetails.Single(d => d.Code == "INPUT_CHANGED");
            Assert.That(detail.AffectedCount, Is.EqualTo(25));
            Assert.That(detail.Employees.Count, Is.EqualTo(20)); // capped at 20
            Assert.That(review.NegativeNetCount, Is.EqualTo(2));
            Assert.That(review.NegativeNetEmployees.Count, Is.EqualTo(2));
        }
    }
}

