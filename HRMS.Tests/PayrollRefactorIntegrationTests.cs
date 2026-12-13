using Bu.CLASS_CHAMCONG;
using Bu.CLASS_PAYROLL;
using DA;
using NUnit.Framework;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace HRMS.Tests
{
    /// <summary>
    /// Test tích hợp Phần 1–2 (tái cấu trúc tính lương 13/12/2026) trên schema kiểm thử.
    /// Chỉ chạy khi TestTargetGuard cho phép (HRMS_ALLOW_TEST_DB_WRITE=true và kết nối trỏ tới HR_TEST).
    /// Kỳ dùng để thử: biến môi trường HRMS_TEST_PAYROLL_PERIOD (mặc định 202610) – phải đã khóa công, chưa công bố lương.
    /// Test tự dọn dữ liệu chèn thêm trong finally; bảng lương của kỳ thử sẽ được tính lại.
    /// </summary>
    [TestFixture]
    [Category("DbIntegration")]
    [NonParallelizable]
    public class PayrollRefactorIntegrationTests
    {
        private int _period;

        [SetUp]
        public void SetUp()
        {
            TestTargetGuard.EnsureSafeToMutate("Tái cấu trúc tính lương: bỏ qua NV, tính bổ sung, loại trừ");
            var env = Environment.GetEnvironmentVariable("HRMS_TEST_PAYROLL_PERIOD");
            _period = int.TryParse(env, out var p) ? p : 202610;
            using (var db = new MyEntities())
            {
                var row = db.Database.SqlQuery<PeriodRow>("SELECT NVL(KHOA,0) KHOA, NVL(LUONG_CONGBO_LOCKED,0) LOCKED FROM TB_KYCONG WHERE MAKYCONG=:p0",
                    new OracleParameter("p0", _period)).FirstOrDefault();
                if (row == null) Assert.Ignore($"Kỳ {_period} không tồn tại trên schema thử.");
                if (row.LOCKED == 1) Assert.Ignore($"Kỳ {_period} đã công bố lương (bất biến); chọn kỳ khác qua HRMS_TEST_PAYROLL_PERIOD.");
                if (row.KHOA != 1) Assert.Ignore($"Kỳ {_period} chưa khóa công.");
            }
        }

        private PayrollRunResult RunFull(CancellationToken ct = default(CancellationToken)) =>
            new BANGLUONG().TinhLuongKyCong(_period, (int)TestTargetGuard.ResolveAdminUserId(), null, ct);

        [Test]
        public void FullRun_EveryEmployeeIsEitherCalculatedOrSkipped()
        {
            PayrollRunResult r;
            try { r = RunFull(); }
            catch (PayrollBlockedException ex) { Assert.Ignore("Kỳ thử bị chặn cấp kỳ: " + ex.Message); return; }

            Assert.That(r.SUCCESS_COUNT + r.SkippedEmployeeCount, Is.EqualTo(r.TOTAL_EMPLOYEES));
            Assert.That(r.STATUS, Is.EqualTo(r.SkippedEmployeeCount > 0 ? PayrollRunResult.StatusPartial : PayrollRunResult.StatusSuccess));
            using (var db = new MyEntities())
            {
                var slips = Slips(db);
                foreach (var m in r.CalculatedEmployees)
                    Assert.That(slips.ContainsKey(m) && slips[m] == r.RUN_ID, $"NV {m} phải có phiếu của lần tính {r.RUN_ID}");
                foreach (var m in r.Skipped.Where(i => i.Manv.HasValue).Select(i => i.Manv.Value).Distinct())
                    Assert.That(slips.ContainsKey(m), Is.False, $"NV {m} bị bỏ qua không được còn phiếu cũ");
                var run = db.Database.SqlQuery<string>("SELECT STATUS FROM TB_PAYROLL_CALCULATION_RUN WHERE RUN_ID=:p0", new OracleParameter("p0", r.RUN_ID)).Single();
                Assert.That(run, Is.EqualTo(r.STATUS));
            }
            if (new PayrollRunIssueService().IsSchemaReady())
            {
                var saved = new PayrollRunIssueService().GetRunIssues(r.RUN_ID);
                Assert.That(saved.Count, Is.EqualTo(r.Skipped.Count + r.Warnings.Count), "Mọi vấn đề của lần tính phải được lưu");
            }
        }

        [Test]
        public void DuplicateProfile_SkipsOnlyThatEmployee_ThenSupplementalRunRestoresIt()
        {
            PayrollRunResult first;
            try { first = RunFull(); }
            catch (PayrollBlockedException ex) { Assert.Ignore("Kỳ thử bị chặn cấp kỳ: " + ex.Message); return; }
            if (first.CalculatedEmployees.Count < 2) Assert.Ignore("Cần ít nhất 2 NV tính được để thử.");

            decimal victim = first.CalculatedEmployees[0];
            decimal other = first.CalculatedEmployees[1];
            decimal insertedId = 0;
            try
            {
                using (var db = new MyEntities())
                {
                    // Chèn một hồ sơ thuế thứ hai cùng hiệu lực → E12 (trùng hồ sơ) cho riêng NV này.
                    insertedId = db.Database.SqlQuery<decimal>("SELECT SEQ_NV_THUE.NEXTVAL FROM DUAL").First();
                    db.Database.ExecuteSqlCommand(@"INSERT INTO TB_NHANVIEN_THUE (ID, MANV, MA_SO_THUE, IS_CU_TRU, CO_UY_QUYEN_QUYET_TOAN, NGAY_HIEU_LUC, TRANG_THAI)
                        VALUES (:p0, :p1, NULL, 1, 0, DATE '2000-01-01', 'ACTIVE')", new OracleParameter("p0", insertedId), new OracleParameter("p1", victim));
                }
                DateTime otherCalcBefore = CalculatedAt(other);

                var second = RunFull();
                var victimIssues = second.Skipped.Where(i => i.Manv == victim).ToList();
                Assert.That(victimIssues.Select(i => i.Code), Has.Member(PayrollIssueCatalog.E12));
                Assert.That(second.CalculatedEmployees, Has.Member(other), "NV khác vẫn được tính");
                Assert.That(second.CalculatedEmployees, Has.No.Member(victim));
                using (var db = new MyEntities()) Assert.That(Slips(db).ContainsKey(victim), Is.False, "Phiếu cũ của NV bị bỏ qua phải bị xóa");
                Assert.That(victimIssues[0].Args.ContainsKey("OLD_IDBL"), Is.True, "Giữ dấu vết phiếu cũ trong vấn đề");
                Assert.That(new PayrollRunIssueService().GetPendingEmployees(_period).Select(p => p.Manv), Has.Member(victim));
                Assert.That(CalculatedAt(other), Is.GreaterThanOrEqualTo(otherCalcBefore));

                // Sửa dữ liệu rồi tính bổ sung riêng NV đó: phiếu người khác giữ nguyên.
                DeleteProfile(insertedId); insertedId = 0;
                DateTime otherCalcAfterFull = CalculatedAt(other);
                var sup = new BANGLUONG().TinhBoSung(_period, new[] { victim }, (int)TestTargetGuard.ResolveAdminUserId(), null, CancellationToken.None);
                Assert.That(sup.EXECUTION_TYPE, Is.EqualTo(PayrollRunResult.TypePartial));
                Assert.That(sup.CalculatedEmployees, Is.EqualTo(new[] { victim }));
                Assert.That(CalculatedAt(other), Is.EqualTo(otherCalcAfterFull), "Tính bổ sung không được đụng phiếu người khác");
                using (var db = new MyEntities()) Assert.That(Slips(db)[victim], Is.EqualTo(sup.RUN_ID));
            }
            finally
            {
                if (insertedId != 0) DeleteProfile(insertedId);
            }
        }

        [Test]
        public void Cancellation_BeforeWrite_ChangesNothing()
        {
            Dictionary<decimal, decimal> before;
            using (var db = new MyEntities()) before = Slips(db);
            var cts = new CancellationTokenSource();
            cts.Cancel();
            try { RunFull(cts.Token); Assert.Fail("Lần tính phải bị hủy trước bước ghi."); }
            catch (OperationCanceledException) { }
            catch (PayrollBlockedException blocked) { Assert.Ignore("Kỳ thử bị chặn cấp kỳ: " + blocked.Message); }
            using (var db = new MyEntities())
            {
                Assert.That(Slips(db), Is.EquivalentTo(before));
                var last = db.Database.SqlQuery<string>("SELECT STATUS FROM (SELECT STATUS FROM TB_PAYROLL_CALCULATION_RUN WHERE MAKYCONG=:p0 ORDER BY RUN_ID DESC) WHERE ROWNUM=1",
                    new OracleParameter("p0", _period)).Single();
                Assert.That(last, Is.EqualTo("CANCELLED"));
            }
        }

        [Test]
        public void Exclusion_RemovesPendingEmployee_AndRevokeRestoresIt()
        {
            var svc = new PayrollRunIssueService();
            if (!svc.IsSchemaReady()) Assert.Ignore("Chưa chạy V1_50 trên schema thử.");
            decimal actor = TestTargetGuard.ResolveAdminUserId();
            decimal insertedId = 0;
            decimal manv;
            var pending = svc.GetPendingEmployees(_period);
            if (pending.Count > 0)
            {
                manv = pending[0].Manv;
            }
            else
            {
                // Tự tạo một NV chưa tính: trùng hồ sơ thuế → lần tính bỏ qua NV đó và xóa phiếu cũ.
                PayrollRunResult first;
                try { first = RunFull(); }
                catch (PayrollBlockedException ex) { Assert.Ignore("Kỳ thử bị chặn cấp kỳ: " + ex.Message); return; }
                if (first.CalculatedEmployees.Count == 0) Assert.Ignore("Kỳ thử không có NV tính được.");
                manv = first.CalculatedEmployees[0];
                insertedId = InsertDuplicateTaxProfile(manv);
                RunFull();
                Assert.That(svc.GetPendingEmployees(_period).Select(p => p.Manv), Has.Member(manv), "NV trùng hồ sơ phải nằm trong danh sách chưa tính");
            }

            try
            {
                var ex = Assert.Throws<Bu.CLASS_SYSTEM.BusinessException>(() => svc.ExcludeEmployees(_period, new[] { manv }, "abc", actor));
                Assert.That(ex.ErrorCode, Is.EqualTo("EXCLUSION_REASON_REQUIRED"));

                int before = svc.CountPending(_period);
                svc.ExcludeEmployees(_period, new[] { manv }, "Nghỉ không lương cả tháng (test)", actor);
                try
                {
                    Assert.That(svc.CountPending(_period), Is.EqualTo(before - 1));
                    Assert.That(svc.GetExclusions(_period).Select(x => x.Manv), Has.Member(manv));
                    var again = Assert.Throws<Bu.CLASS_SYSTEM.BusinessException>(() => svc.ExcludeEmployees(_period, new[] { manv }, "Lặp lại lần hai", actor), "Không loại trừ 2 lần");
                    Assert.That(again.ErrorCode, Is.EqualTo("EXCLUSION_NOT_PENDING"));
                }
                finally
                {
                    svc.RevokeExclusion(_period, manv, "Thu hồi sau test", actor);
                }
                Assert.That(svc.CountPending(_period), Is.EqualTo(before));
                Assert.That(svc.GetExclusions(_period).Select(x => x.Manv), Has.No.Member(manv));
            }
            finally
            {
                if (insertedId != 0)
                {
                    DeleteProfile(insertedId);
                    new BANGLUONG().TinhBoSung(_period, new[] { manv }, (int)actor, null, CancellationToken.None);
                }
            }
        }

        private static decimal InsertDuplicateTaxProfile(decimal manv)
        {
            using (var db = new MyEntities())
            {
                decimal id = db.Database.SqlQuery<decimal>("SELECT SEQ_NV_THUE.NEXTVAL FROM DUAL").First();
                db.Database.ExecuteSqlCommand(@"INSERT INTO TB_NHANVIEN_THUE (ID, MANV, MA_SO_THUE, IS_CU_TRU, CO_UY_QUYEN_QUYET_TOAN, NGAY_HIEU_LUC, TRANG_THAI)
                    VALUES (:p0, :p1, NULL, 1, 0, DATE '2000-01-01', 'ACTIVE')", new OracleParameter("p0", id), new OracleParameter("p1", manv));
                return id;
            }
        }

        [Test]
        public void ProfileGeneration_IsIdempotent()
        {
            var svc = new PayrollProfileGenerationService();
            var preview = svc.Preview(_period);
            Assert.That(preview.ToCreate.All(i => i.RejectReason == null));
            if (preview.ToCreate.Count == 0) Assert.Pass("Không có NV thiếu hồ sơ ở kỳ thử; chỉ kiểm tra được xem trước.");
            var first = svc.Generate(preview, TestTargetGuard.ResolveAdminUserId());
            Assert.That(first.Total + first.SkippedAlreadyExists, Is.EqualTo(preview.ToCreate.Count));
            var again = svc.Generate(preview, TestTargetGuard.ResolveAdminUserId());
            Assert.That(again.Total, Is.EqualTo(0), "Chạy lại không được tạo thêm hồ sơ");
            Assert.That(svc.Preview(_period).ToCreate.Count, Is.EqualTo(0));
        }

        [Test]
        public void Part4_DataLoader_QueryCountIsConstant_Between1AndAllEmployees()
        {
            var loader = new PayrollDataLoader();
            var full = loader.Load(_period);
            Assert.That(full.Employees.Count, Is.GreaterThan(10), "Kỳ thử phải có nhiều nhân viên để kiểm chứng không N+1");

            var single = loader.Load(_period, new[] { full.Employees[0].Manv });
            Assert.That(single.Employees.Count, Is.EqualTo(1));
            Assert.That(full.QueryCount, Is.LessThanOrEqualTo(25), $"Full load QueryCount={full.QueryCount} phải cố định, không tăng theo N={full.Employees.Count}");
            Assert.That(Math.Abs(full.QueryCount - single.QueryCount), Is.LessThanOrEqualTo(2),
                $"Số truy vấn cho {full.Employees.Count} NV ({full.QueryCount}) và 1 NV ({single.QueryCount}) phải gần như bằng nhau.");
        }

        [Test]
        public void Part3_InspectAndEngine_LiveDbParity_MatchesExactly()
        {
            var report = new PayrollReadinessService().Inspect(_period);
            Assert.That(report.CanCalculate, Is.True);

            var engine = new PayrollEngine();
            var run = engine.ExecutePayroll(_period / 100, _period % 100, "TEST_PARITY", null, null, CancellationToken.None);

            var inspectSkipped = report.Steps.SelectMany(s => s.Issues)
                .Where(i => i.Severity == PayrollIssueSeverity.SkipEmployee && i.EmployeeId > 0)
                .Select(i => $"{i.Code}|{i.EmployeeId}").Distinct().OrderBy(x => x).ToList();
            var engineSkipped = run.Skipped
                .Where(i => i.Manv.HasValue)
                .Select(i => $"{i.Code}|{i.Manv.Value}").Distinct().OrderBy(x => x).ToList();

            Assert.That(inspectSkipped, Is.EqualTo(engineSkipped), "Tập lỗi bỏ qua của màn hình chuẩn bị và PayrollEngine phải khớp 100% trên DB thật");
            Assert.That(report.Summary.EligibleEmployees, Is.EqualTo(run.SUCCESS_COUNT));
        }

        // ------------------------------------------------------------------

        private Dictionary<decimal, decimal> Slips(MyEntities db) =>
            db.Database.SqlQuery<SlipRow>("SELECT MANV, NVL(RUN_ID,0) RUN_ID FROM TB_BANGLUONG WHERE MAKYCONG=:p0", new OracleParameter("p0", _period))
              .ToList().ToDictionary(s => s.MANV, s => s.RUN_ID);

        private DateTime CalculatedAt(decimal manv)
        {
            using (var db = new MyEntities())
                return db.Database.SqlQuery<DateTime>("SELECT CAST(CALCULATED_AT AS DATE) FROM TB_BANGLUONG WHERE MAKYCONG=:p0 AND MANV=:p1",
                    new OracleParameter("p0", _period), new OracleParameter("p1", manv)).Single();
        }

        private static void DeleteProfile(decimal id)
        {
            using (var db = new MyEntities())
                db.Database.ExecuteSqlCommand("DELETE FROM TB_NHANVIEN_THUE WHERE ID=:p0", new OracleParameter("p0", id));
        }

        private sealed class PeriodRow { public decimal KHOA { get; set; } public decimal LOCKED { get; set; } }
        private sealed class SlipRow { public decimal MANV { get; set; } public decimal RUN_ID { get; set; } }
    }
}
