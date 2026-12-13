using System;
using System.Collections.Generic;
using System.Linq;
using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using NUnit.Framework;

namespace Bu.Tests
{
    /// <summary>Thông báo lỗi tính lương phải cụ thể: ai / ngày nào / giá trị gì / mở đâu.</summary>
    [TestFixture]
    public class PayrollIssueCatalogTests
    {
        [Test]
        public void PolicyMissing_NamesPolicyDateAndTable()
        {
            var issue = PayrollIssueCatalog.PolicyMissing("INSURANCE", new DateTime(2026, 12, 31));
            Assert.AreEqual(PayrollIssueScope.Period, issue.Scope);
            StringAssert.Contains("chính sách BHXH", issue.Detail);
            StringAssert.Contains("31/12/2026", issue.Detail);
            Assert.AreEqual(PayrollIssueActions.OpenData, issue.ActionCode);
            Assert.AreEqual("TB_CHINH_SACH_BHXH", issue.Args["TABLE"]);
        }

        [Test]
        public void PolicyExceptions_AreBusinessExceptions_WithVietnameseMessage()
        {
            var ex = new PolicyNotFoundException("TAX_2026", new DateTime(2026, 12, 31));
            Assert.IsInstanceOf<BusinessException>(ex);
            string text = ErrorHelper.ResolveUserFriendlyMessage(ex, "tính lương");
            StringAssert.Contains("giảm trừ thuế TNCN năm 2026", text);
            StringAssert.DoesNotContain("sự cố kỹ thuật", text);
        }

        [Test]
        public void ContractOverlap_SuggestsExactEndDate()
        {
            var issue = PayrollIssueCatalog.ContractOverlap("HD-0120", new DateTime(2026, 12, 15), "HD-0123", new DateTime(2026, 12, 10));
            StringAssert.Contains("HD-0120", issue.Detail);
            StringAssert.Contains("HD-0123", issue.Detail);
            StringAssert.Contains("09/12/2026", issue.ActionLabel);
        }

        [Test]
        public void TaxBracketGap_NamesBracketsAndAmounts()
        {
            var issue = PayrollIssueCatalog.TaxBracketGap(7, 2, 30000000m, 3, 32000000m);
            Assert.AreEqual(PayrollIssueCatalog.P07, issue.Code);
            StringAssert.Contains("bậc 2", issue.Detail);
            StringAssert.Contains("bậc 3", issue.Detail);
        }

        [Test]
        public void BlockedMessage_GroupsEmployeesByCause()
        {
            var issues = Enumerable.Range(1, 7).Select(i =>
            {
                var x = PayrollIssueCatalog.MissingOtRule(new DateTime(2026, 12, 6), "Ngày nghỉ hằng tuần", true, 0);
                x.Manv = i; x.HoTen = "NV " + i;
                return x;
            }).ToList();
            var ex = new PayrollBlockedException(202612, issues, 3000, 2993);
            StringAssert.Contains("7/3000 nhân viên", ex.Message);
            StringAssert.Contains("Thiếu hệ số tăng ca: 7 nhân viên", ex.Message);
            StringAssert.Contains("Hệ số trả lương tăng ca", ex.Message);
            Assert.AreEqual(7, ex.EmployeeCount);
            Assert.IsInstanceOf<BusinessException>(ex);
            Assert.AreEqual(ex.Message, ErrorHelper.ResolveUserFriendlyMessage(ex, "tính lương"));
        }

        [Test]
        public void PeriodBlockedMessage_SaysNothingWasWritten()
        {
            var ex = PayrollBlockedException.Single(202612, PayrollIssueCatalog.PeriodNotLocked(202612, 37, 5));
            StringAssert.Contains("Chưa ghi bảng lương nào", ex.Message);
            StringAssert.Contains("37 ngày chưa công bố", ex.Message);
            StringAssert.Contains("Khóa sổ", ex.Message);
        }
    }
}
