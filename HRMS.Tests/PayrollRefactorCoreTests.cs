using Bu.CLASS_PAYROLL;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace HRMS.Tests
{
    /// <summary>
    /// Test thuần (không cần Oracle) cho Phần 1–2 của kế hoạch tái cấu trúc tính lương 13/12/2026:
    /// bỏ qua NV thiếu dữ liệu, không tự tạo hồ sơ, sinh hồ sơ theo hợp đồng, chặn công bố khi còn NV chưa tính,
    /// phân loại mức độ ở bước kiểm tra trước khi tính.
    /// </summary>
    [TestFixture]
    public class PayrollRefactorCoreTests
    {
        // ------------------------------------------------------------------
        // Phần 2: không còn tự tạo hồ sơ khi tính
        // ------------------------------------------------------------------

        [Test]
        public void ProfileResolver_HasNoAutoProvisioning()
        {
            var interfaceMethods = typeof(IEmployeeProfileResolver).GetMethods().Select(m => m.Name).ToList();
            Assert.That(interfaceMethods.Any(n => n.StartsWith("GetOrProvision")), Is.False, "Interface không được còn GetOrProvision*");
            var classMethods = typeof(EmployeeProfileResolver).GetMethods(BindingFlags.Public | BindingFlags.Instance).Select(m => m.Name).ToList();
            Assert.That(classMethods.Any(n => n.StartsWith("GetOrProvision")), Is.False, "Resolver không được tự tạo hồ sơ");
        }

        [Test]
        public void Engine_ExposesPartialRunAndCancellation()
        {
            var m = typeof(IPayrollEngine).GetMethod("ExecutePayroll");
            Assert.That(m, Is.Not.Null);
            Assert.That(m.ReturnType, Is.EqualTo(typeof(PayrollRunResult)));
            var p = m.GetParameters().Select(x => x.ParameterType).ToList();
            CollectionAssert.Contains(p, typeof(IReadOnlyCollection<decimal>));
            CollectionAssert.Contains(p, typeof(System.Threading.CancellationToken));
        }

        [Test]
        public void EfSchemaRedirect_RewritesOnlyLiveSchemaPrefix()
        {
            string sql = "SELECT \"Extent1\".\"MAKYCONG\" AS \"HR\" FROM \"HR\".\"TB_KYCONG\" \"Extent1\" JOIN \"HR\".\"TB_BANGLUONG\" b ON 1=1 JOIN \"THR\".\"X\" t ON 1=1";
            string r = EfSchemaRedirect.RewriteForTest("HR", "HR_TEST", sql);
            Assert.That(r, Does.Contain("\"HR_TEST\".\"TB_KYCONG\"").And.Contain("\"HR_TEST\".\"TB_BANGLUONG\""));
            Assert.That(r, Does.Not.Contain("\"HR\".\"TB_"));
            Assert.That(r, Does.Contain("AS \"HR\" FROM"), "Bí danh cột \"HR\" (không có dấu chấm) giữ nguyên");
            Assert.That(r, Does.Contain("\"THR\".\"X\""), "Schema khác chứa chữ HR giữ nguyên");
            Assert.That(EfSchemaRedirect.RewriteForTest("HR", "HR_TEST", r), Is.EqualTo(r), "Chạy lại không đổi thêm");
        }

        // ------------------------------------------------------------------
        // Phần 2: quy tắc sinh hồ sơ theo hợp đồng
        // ------------------------------------------------------------------

        [Test]
        public void DecideParticipation_ProbationContract_NoCompulsoryInsurance()
        {
            var p = PayrollProfileGenerationService.DecideParticipation(PayrollProfileGenerationService.ProbationContractType, false);
            Assert.That(new[] { p.Bhxh, p.Bhyt, p.Bhtn, p.Tnld }, Is.All.EqualTo(0));
            Assert.That(p.Note, Does.Contain("thử việc"));
        }

        [TestCase(2, false, 1, 1, 1, 1)]
        [TestCase(3, false, 1, 1, 1, 1)]
        [TestCase(3, true, 1, 1, 0, 1)]
        [TestCase(null, false, 1, 1, 1, 1)]
        public void DecideParticipation_ByContractTypeAndNationality(int? contractType, bool foreign, int bhxh, int bhyt, int bhtn, int tnld)
        {
            var p = PayrollProfileGenerationService.DecideParticipation(contractType, foreign);
            Assert.That(new[] { p.Bhxh, p.Bhyt, p.Bhtn, p.Tnld }, Is.EqualTo(new[] { bhxh, bhyt, bhtn, tnld }));
        }

        [TestCase("001203004567", "001203004567")]
        [TestCase(" 0012 0300 4567 ", "001203004567")]
        [TestCase("12345", null)]
        [TestCase("00120300456A", null)]
        [TestCase("0012030045678", null)]
        [TestCase(null, null)]
        [TestCase("", null)]
        public void TaxCodeFromCitizenId_OnlyTwelveDigits(string cccd, string expected)
        {
            Assert.That(PayrollProfileGenerationService.TaxCodeFromCitizenId(cccd), Is.EqualTo(expected));
        }

        [Test]
        public void TaxCodeFromCitizenId_NeverInventsFakeCode()
        {
            // Bản cũ sinh "MST0000025"; quy tắc mới để trống khi không có CCCD hợp lệ.
            Assert.That(PayrollProfileGenerationService.TaxCodeFromCitizenId("MST0000025"), Is.Null);
        }

        [TestCase("Việt Nam", false)]
        [TestCase("Viet Nam", false)]
        [TestCase("VIỆT NAM", false)]
        [TestCase("VN", false)]
        [TestCase(null, false)]
        [TestCase("", false)]
        [TestCase("Nhật Bản", true)]
        [TestCase("Hàn Quốc", true)]
        public void IsForeignNationality(string name, bool expected)
        {
            Assert.That(PayrollProfileGenerationService.IsForeignNationality(name), Is.EqualTo(expected));
        }

        [Test]
        public void EffectiveFrom_StartsAtContractStart_WithoutOverlappingOldProfile()
        {
            var start = new DateTime(2026, 12, 10);
            Assert.That(PayrollProfileGenerationService.EffectiveFrom(start, null), Is.EqualTo(start));
            Assert.That(PayrollProfileGenerationService.EffectiveFrom(start, new DateTime(2026, 11, 30)), Is.EqualTo(start));
            Assert.That(PayrollProfileGenerationService.EffectiveFrom(start, new DateTime(2026, 12, 15)), Is.EqualTo(new DateTime(2026, 12, 16)));
            Assert.That(PayrollProfileGenerationService.EffectiveFrom(start.AddHours(9), null), Is.EqualTo(start), "Chỉ lấy phần ngày");
        }

        // ------------------------------------------------------------------
        // Phần 1: mô hình kết quả và mã lỗi
        // ------------------------------------------------------------------

        [Test]
        public void RunResult_CountsDistinctEmployees()
        {
            var r = new PayrollRunResult { STATUS = PayrollRunResult.StatusPartial };
            r.Skipped.Add(new PayrollIssue { Manv = 1, Code = PayrollIssueCatalog.E07 });
            r.Skipped.Add(new PayrollIssue { Manv = 1, Code = PayrollIssueCatalog.E11 });
            r.Skipped.Add(new PayrollIssue { Manv = 2, Code = PayrollIssueCatalog.E02 });
            r.Warnings.Add(new PayrollIssue { Manv = 3, Code = PayrollIssueCatalog.W06 });
            Assert.That(r.SkippedEmployeeCount, Is.EqualTo(2));
            Assert.That(r.WarningEmployeeCount, Is.EqualTo(1));
            Assert.That(r.IsPartial, Is.True);
            Assert.That(new PayrollRunResult { STATUS = "SUCCESS" }.IsPartial, Is.False);
            Assert.That(r, Is.InstanceOf<PayrollRunDto>(), "Giữ tương thích với chỗ đang dùng PayrollRunDto");
        }

        [Test]
        public void Catalog_MissingProfile_IsSkipWithGenerateAction()
        {
            var i = PayrollIssueCatalog.MissingProfile(PayrollProfileTypes.Tax, new DateTime(2026, 12, 31));
            Assert.That(i.Code, Is.EqualTo(PayrollIssueCatalog.E11));
            Assert.That(i.Severity, Is.EqualTo(PayrollIssueSeverity.SkipEmployee));
            Assert.That(i.Scope, Is.EqualTo(PayrollIssueScope.Employee));
            Assert.That(i.ActionCode, Is.EqualTo(PayrollIssueActions.GenerateProfiles));
            Assert.That(i.Args["TABLE"], Is.EqualTo("TB_NHANVIEN_THUE"));
            Assert.That(i.Detail, Does.Contain("thuế").And.Contain("31/12/2026"));
        }

        [Test]
        public void Catalog_DuplicateProfile_ListsIds()
        {
            var i = PayrollIssueCatalog.DuplicateProfile(PayrollProfileTypes.Insurance, new DateTime(2026, 12, 31), new[] { 101m, 245m });
            Assert.That(i.Code, Is.EqualTo(PayrollIssueCatalog.E12));
            Assert.That(i.Detail, Does.Contain("101").And.Contain("245").And.Contain("bảo hiểm"));
            Assert.That(i.Args["TABLE"], Is.EqualTo("TB_NHANVIEN_BAOHIEM_THAM_GIA"));
        }

        [Test]
        public void Catalog_Warnings_DoNotSkip()
        {
            var neg = PayrollIssueCatalog.NegativeNetPay(-1200000m, 5000000m);
            Assert.That(neg.Code, Is.EqualTo(PayrollIssueCatalog.W06));
            Assert.That(neg.Severity, Is.EqualTo(PayrollIssueSeverity.Warning));
            Assert.That(neg.Detail, Does.Contain("5.000.000"));
            var ot = PayrollIssueCatalog.OtOverLimit(46m, 120m, "EXCEEDED_LEGAL_CAP");
            Assert.That(ot.Code, Is.EqualTo(PayrollIssueCatalog.W05));
            Assert.That(ot.Severity, Is.EqualTo(PayrollIssueSeverity.Warning));
        }

        [Test]
        public void Catalog_NoContract_IsSkip()
        {
            var i = PayrollIssueCatalog.NoContract(202612m);
            Assert.That(i.Code, Is.EqualTo(PayrollIssueCatalog.E01));
            Assert.That(i.Severity, Is.EqualTo(PayrollIssueSeverity.SkipEmployee));
            Assert.That(i.Detail, Does.Contain("12/2026"));
        }

        [Test]
        public void RunIssueService_SeverityCodesMatchMigrationCheck()
        {
            var m = typeof(PayrollRunIssueService).GetMethod("SeverityCode", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(m, Is.Not.Null);
            // CK_PRI_SEVERITY trong V1_50 chỉ cho phép 3 giá trị này.
            Assert.That(m.Invoke(null, new object[] { PayrollIssueSeverity.BlockPeriod }), Is.EqualTo("BLOCK_PERIOD"));
            Assert.That(m.Invoke(null, new object[] { PayrollIssueSeverity.SkipEmployee }), Is.EqualTo("SKIP"));
            Assert.That(m.Invoke(null, new object[] { PayrollIssueSeverity.Warning }), Is.EqualTo("WARNING"));
        }

        // ------------------------------------------------------------------
        // Phần 1: chặn công bố khi còn NV chưa tính
        // ------------------------------------------------------------------

        [Test]
        public void Publication_SkippedEmployeesBlocksAndExplains()
        {
            var review = new PayrollPublicationReview { Period = 202612, CanPublish = true };
            var pending = Enumerable.Range(1, 25).Select(i => new PayrollPendingEmployee { Manv = i, HoTen = "NV " + i }).ToList();
            pending[0].LastIssues.Add(new PayrollIssue { Detail = "Chưa có hồ sơ thuế hiệu lực ngày 31/12/2026." });

            PayrollPublicationService.AddSkippedEmployeesBlocker(review, pending);

            Assert.That(review.CanPublish, Is.False);
            CollectionAssert.Contains(review.BlockerCodes, PayrollPublicationBlockerCodes.SkippedEmployees);
            var d = review.BlockerDetails.Single(x => x.Code == PayrollPublicationBlockerCodes.SkippedEmployees);
            Assert.That(d.AffectedCount, Is.EqualTo(25));
            Assert.That(d.Employees.Count, Is.EqualTo(20), "Chỉ liệt kê tối đa 20 người như các mã chặn khác");
            Assert.That(d.Employees[0].Reason, Does.Contain("hồ sơ thuế"));
            Assert.That(d.Employees[1].Reason, Does.Contain("Chưa được tính"));
            Assert.That(d.Summary, Does.Contain("25 nhân viên").And.Contain("12/2026"));
            Assert.That(d.Guidance, Does.Contain("khóa vĩnh viễn").And.Contain("Không trả lương kỳ này"));
        }

        [Test]
        public void Publication_NoPendingEmployees_DoesNotBlock()
        {
            var review = new PayrollPublicationReview { Period = 202612, CanPublish = true };
            PayrollPublicationService.AddSkippedEmployeesBlocker(review, new List<PayrollPendingEmployee>());
            PayrollPublicationService.AddSkippedEmployeesBlocker(review, null);
            Assert.That(review.CanPublish, Is.True);
            Assert.That(review.BlockerCodes, Is.Empty);
        }

        // ------------------------------------------------------------------
        // Kiểm tra trước khi tính: mức độ và tóm tắt
        // ------------------------------------------------------------------

        private static PayrollReadinessReport Classify(PayrollReadinessReport report, IReadOnlyCollection<decimal> only)
        {
            var m = typeof(PayrollReadinessService).GetMethod("Classify", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(m, Is.Not.Null, "Thiếu PayrollReadinessService.Classify");
            return (PayrollReadinessReport)m.Invoke(null, new object[] { report, only });
        }

        private static PayrollReadinessReport SampleReport()
        {
            var r = new PayrollReadinessReport { Period = 202612, Summary = new PayrollReadinessSummary { TotalEmployees = 10 } };
            r.Steps.Add(new PayrollPreparationStep { Title = "1. Kỳ công", Target = PayrollPreparationTarget.Period, Blocking = false });
            r.Steps.Add(new PayrollPreparationStep
            {
                Title = "3. Hợp đồng", Target = PayrollPreparationTarget.Contracts,
                Issues = { new PayrollPreparationIssue { EmployeeId = 1, Code = PayrollIssueCatalog.E02, Reason = "Thiếu lương" } }
            });
            r.Steps.Add(new PayrollPreparationStep
            {
                Title = "6. Thuế", Target = PayrollPreparationTarget.Tax,
                Issues =
                {
                    new PayrollPreparationIssue { EmployeeId = 2, Code = PayrollIssueCatalog.E11, Reason = "Thiếu hồ sơ thuế" },
                    new PayrollPreparationIssue { EmployeeId = 3, Reason = "Chưa xác minh căn cứ cư trú" }
                }
            });
            r.Steps.Add(new PayrollPreparationStep
            {
                Title = "7. Công", Target = PayrollPreparationTarget.Attendance,
                Issues = { new PayrollPreparationIssue { EmployeeId = 1, Code = PayrollIssueCatalog.E07, Day = new DateTime(2026, 12, 5) },
                           new PayrollPreparationIssue { EmployeeId = 4, Code = PayrollIssueCatalog.E07, Day = new DateTime(2026, 12, 6) } }
            });
            r.Steps.Add(new PayrollPreparationStep
            {
                Title = "9. Hệ số tăng ca", Target = PayrollPreparationTarget.Policies,
                Issues = { new PayrollPreparationIssue { EmployeeId = 5, Code = PayrollIssueCatalog.E09 } }
            });
            return r;
        }

        [Test]
        public void Readiness_ClassifiesSeverityAndSummary()
        {
            var r = Classify(SampleReport(), null);
            var all = r.Steps.SelectMany(s => s.Issues).ToList();
            Assert.That(all.Single(i => i.EmployeeId == 2).Severity, Is.EqualTo(PayrollIssueSeverity.SkipEmployee), "Thiếu hồ sơ thuế = bỏ qua NV");
            var tax = all.Single(i => i.EmployeeId == 3);
            Assert.That(tax.Severity, Is.EqualTo(PayrollIssueSeverity.Warning), "Xác minh cư trú chỉ cảnh báo");
            Assert.That(tax.Code, Is.EqualTo(PayrollReadinessService.TaxReviewWarningCode));
            Assert.That(all.Single(i => i.EmployeeId == 5).Severity, Is.EqualTo(PayrollIssueSeverity.SkipEmployee), "Thiếu hệ số OT của một người chỉ bỏ qua người đó");

            Assert.That(r.Summary.TotalEmployees, Is.EqualTo(10));
            Assert.That(r.Summary.SkippedEmployees, Is.EqualTo(4), "NV 1, 2, 4, 5 (NV 1 có 2 vấn đề vẫn tính 1 người)");
            Assert.That(r.Summary.WarningEmployees, Is.EqualTo(1));
            Assert.That(r.Summary.EligibleEmployees, Is.EqualTo(6));
            Assert.That(r.Summary.BlockingIssues, Is.EqualTo(0));
            Assert.That(r.CanCalculate, Is.True, "Thiếu dữ liệu của từng người không chặn nút Tính");
        }

        [Test]
        public void Readiness_PeriodLevelPolicyIssueBlocks()
        {
            var r = SampleReport();
            r.Steps.Add(new PayrollPreparationStep
            {
                Title = "2. Chính sách", Target = PayrollPreparationTarget.Policies, Blocking = true,
                Issues = { new PayrollPreparationIssue { EmployeeId = 0, Code = PayrollIssueCatalog.P04, Reason = "Thiếu chính sách BHXH" } }
            });
            r = Classify(r, null);
            Assert.That(r.Steps.Last().Issues[0].Severity, Is.EqualTo(PayrollIssueSeverity.BlockPeriod));
            Assert.That(r.Summary.BlockingIssues, Is.EqualTo(1));
            Assert.That(r.CanCalculate, Is.False);
        }

        [Test]
        public void Readiness_OnlyEmployees_KeepsPeriodIssuesAndRequestedPeople()
        {
            var r = SampleReport();
            r.Steps.Add(new PayrollPreparationStep
            {
                Title = "9b", Target = PayrollPreparationTarget.Policies,
                Issues = { new PayrollPreparationIssue { EmployeeId = 0, Code = PayrollIssueCatalog.P04 } }
            });
            r = Classify(r, new List<decimal> { 1m, 3m });
            var ids = r.Steps.SelectMany(s => s.Issues).Select(i => i.EmployeeId).Distinct().OrderBy(x => x).ToList();
            Assert.That(ids, Is.EqualTo(new[] { 0m, 1m, 3m }));
            Assert.That(r.Summary.TotalEmployees, Is.EqualTo(2));
            Assert.That(r.Summary.SkippedEmployees, Is.EqualTo(1));
            Assert.That(r.Summary.WarningEmployees, Is.EqualTo(1));
        }
    }
}
