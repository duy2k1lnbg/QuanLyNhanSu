using DA;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;

namespace Bu.CLASS_PAYROLL
{
    public class EmployeePayrollInput
    {
        public decimal AttendanceInputRevision { get; set; }
        public decimal AttendancePublishRevision { get; set; }
        public decimal MANV { get; set; }
        public string HOTEN { get; set; }
        public decimal MAKYCONG { get; set; }
        public int NAM { get; set; }
        public int THANG { get; set; }
        public decimal BaseSalary { get; set; }
        public decimal StandardDaysMonth { get; set; }
        public decimal ActualDaysWorked { get; set; }
        public decimal NightShiftDays { get; set; }
        public decimal LeaveDaysWithPay { get; set; }
        public List<AllowanceItemInput> Allowances { get; set; } = new List<AllowanceItemInput>();
        public List<OvertimeItemInput> Overtimes { get; set; } = new List<OvertimeItemInput>();
        public List<PayrollDetailSourceDto> AttendanceSources { get; set; } = new List<PayrollDetailSourceDto>();
        public List<RewardDisciplineInput> RewardsAndDisciplines { get; set; } = new List<RewardDisciplineInput>();
        public List<AdvanceSalaryInput> Advances { get; set; } = new List<AdvanceSalaryInput>();
        public decimal YtdOvertimeHoursPrior { get; set; }
        public int? ExtendedOtEligible { get; set; }
        public int? EmployeeOtConsent { get; set; }
        public int? OtNotificationFiled { get; set; }
        public int AttendanceUnpublishedDays { get; set; }
        public int AttendanceUnresolvedAnomalies { get; set; }
        public decimal? PublishedOtSeconds { get; set; }
        public decimal? PublishedNightSeconds { get; set; }
    }

    public class AllowanceItemInput
    {
        public decimal IDPC { get; set; }
        public string TENPC { get; set; }
        public decimal SOTIEN { get; set; }
        public string CACH_TINH { get; set; }
        public string NHOM { get; set; }
        public int TINH_BHXH { get; set; }
        public int TINH_THUE { get; set; }
        public decimal? SO_TIEN_MIEN_THUE { get; set; }
        public decimal? SOURCE_NVPC_ID { get; set; }
        public DateTime? TU_NGAY { get; set; }
        public DateTime? DEN_NGAY { get; set; }
    }

    public class OvertimeItemInput
    {
        public decimal? SOURCE_BCCT_ID { get; set; }
        public decimal? SOURCE_CONG_LANTINH_ID { get; set; }
        public decimal? POLICY_OT_ID { get; set; }
        public decimal IDTCA { get; set; }
        public decimal SOGIO { get; set; }
        public decimal HESOTC { get; set; }
        public decimal DONGIATC { get; set; }
        public decimal SOTIENTC { get; set; }
    }

    public class RewardDisciplineInput
    {
        public string SOQUYETDINH { get; set; }
        public decimal LOAI { get; set; } // 1: Reward, 2: Discipline / Deduction
        public decimal SOTIEN { get; set; }
        public string LYDO { get; set; }
        public string LOAI_KHOAN { get; set; }
        public int? TINH_BHXH { get; set; }
        public int? TINH_THUE { get; set; }
    }

    public class AdvanceSalaryInput
    {
        public decimal IDUL { get; set; }
        public decimal SOTIENUNG { get; set; }
    }

    public class PayrollCalculationResult
    {
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public decimal MAKYCONG { get; set; }
        public decimal GrossEarnings { get; set; }
        public decimal NetPay { get; set; }
        public decimal InsuranceEmployee { get; set; }
        public decimal InsuranceEmployer { get; set; }
        public decimal UnionEmployee { get; set; }
        public decimal UnionEmployer { get; set; }
        public decimal TaxWithheld { get; set; }
        public decimal TotalEmployerCost { get; set; }
        public string ComplianceStatus { get; set; }
        public List<PayrollDetailItemDto> DetailItems { get; set; } = new List<PayrollDetailItemDto>();
        public OtComplianceSnapshotDto OtCompliance { get; set; }
        public PayrollInsuranceTraceDto InsuranceTrace { get; set; }
        public PayrollUnionTraceDto UnionTrace { get; set; }
        public List<PayrollTaxTraceDto> TaxTraces { get; set; } = new List<PayrollTaxTraceDto>();
        public TaxCalculationResult TaxTrace { get; set; }

        public decimal CongChuan { get; set; }
        public decimal CongThucTe { get; set; }
        public decimal CongLamNgay { get; set; }
        public decimal CongLamDem { get; set; }
        public decimal TongCong { get; set; }
        public decimal DailyRate { get; set; }
        public decimal DailyAllowance { get; set; }
        public decimal LuongCongThucTe { get; set; }
        public decimal PhuCapCongThucTe { get; set; }
        public decimal TienTangCa { get; set; }
        public decimal TienChuyenCan { get; set; }
        public decimal TienAnCa { get; set; }
        public decimal KhoanCongKhac { get; set; }
        public decimal TienTamUng { get; set; }
        public decimal KhoanTruKhac { get; set; }
        /// <summary>Phần tạm ứng vượt thực lĩnh được chuyển trừ kỳ sau khi bật cờ D6.</summary>
        public decimal CarryOverAdvanceNextPeriod { get; set; }
    }

    public interface IPayrollEngine
    {
        PayrollRunDto ExecuteFullPayrollRecalculation(int nam, int thang, string executedBy);
        PayrollRunResult ExecutePayroll(int nam, int thang, string executedBy, IReadOnlyCollection<decimal> onlyEmployees,
            Action<int, int, string> progress, CancellationToken cancellationToken);
        PayrollCalculationResult CalculateSingleEmployeePayroll(
            EmployeePayrollInput input,
            SalaryPolicyDto salaryPolicy,
            InsurancePolicyDto insurancePolicy,
            InsuranceRegionDto region,
            UnionPolicyDto unionPolicy,
            TaxPolicyDto taxPolicy,
            List<TaxBracketDto> monthTaxBrackets,
            EmployeeInsuranceProfileDto insProfile,
            EmployeeUnionProfileDto unionProfile,
            EmployeeTaxProfileDto taxProfile,
            List<DependentDto> dependents,
            decimal? runId = null
        );
    }

    /// <summary>
    /// Bộ điều phối tính lương gọn nhẹ (Phần 3/4/5):
    /// Nạp theo lô (<see cref="PayrollDataLoader"/>) → Kiểm tra dùng chung (<see cref="PayrollValidator"/>)
    /// → Tính thuần (<see cref="PayrollCalculator"/>) → Khóa &amp; đối chiếu mã băm (tự thử lại 1 lần khi gặp P11)
    /// → Ghi theo lô (<see cref="PayrollWriter"/>).
    /// </summary>
    public class PayrollEngine : IPayrollEngine
    {
        private const int MaxP11RetryAttempts = 1;

        private readonly PayrollDataLoader _loader;
        private readonly PayrollCalculator _calculator;
        private readonly PayrollWriter _writer;

        public PayrollEngine(
            IPolicyResolver policyResolver = null,
            IEmployeeProfileResolver profileResolver = null,
            IOtComplianceEngine otEngine = null,
            IInsuranceEngine insuranceEngine = null,
            IUnionEngine unionEngine = null,
            ITaxEngine taxEngine = null)
        {
            _loader = new PayrollDataLoader();
            _calculator = new PayrollCalculator(otEngine, insuranceEngine, unionEngine, taxEngine);
            _writer = new PayrollWriter();
        }

        public PayrollRunDto ExecuteFullPayrollRecalculation(int nam, int thang, string executedBy)
        {
            return ExecutePayroll(nam, thang, executedBy, null, null, CancellationToken.None);
        }

        public PayrollRunResult ExecutePayroll(int nam, int thang, string executedBy, IReadOnlyCollection<decimal> onlyEmployees,
            Action<int, int, string> progress, CancellationToken cancellationToken)
        {
            int period = nam * 100 + thang;
            bool partialRun = onlyEmployees != null;
            if (partialRun && onlyEmployees.Count == 0)
                throw new ArgumentException("Chưa chọn nhân viên nào để tính bổ sung.", nameof(onlyEmployees));

            DateTime startedAt = DateTime.Now;
            var issueStore = new PayrollRunIssueService();

            using (var db = new MyEntities())
            {
                // 1. Nạp dữ liệu theo lô & kiểm tra cấp kỳ (fail-fast trước khi mở RUN_ID)
                progress?.Invoke(0, 1, "Đang nạp dữ liệu kỳ lương theo lô...");
                var periodData = _loader.Load(db, period, onlyEmployees);
                var validation = PayrollValidator.Validate(periodData);
                if (!validation.CanCalculate)
                    throw new PayrollBlockedException(period, validation.PeriodIssues);

                // 2. Tạo bản ghi lần tính IN_PROGRESS
                decimal runId = db.Database.SqlQuery<decimal>("SELECT SEQ_PAYROLL_CALC_RUN.NEXTVAL FROM DUAL").First();
                db.Database.ExecuteSqlCommand(@"
                    INSERT INTO TB_PAYROLL_CALCULATION_RUN (
                        RUN_ID, MAKYCONG, NAM, THANG, EXECUTION_TYPE, STATUS, STARTED_AT, EXECUTED_BY
                    ) VALUES (
                        :p0, :p1, :p2, :p3, :p4, 'IN_PROGRESS', SYSTIMESTAMP, :p5
                    )",
                    new OracleParameter("p0", runId),
                    new OracleParameter("p1", (decimal)period),
                    new OracleParameter("p2", nam),
                    new OracleParameter("p3", thang),
                    new OracleParameter("p4", partialRun ? PayrollRunResult.TypePartial : PayrollRunResult.TypeFull),
                    new OracleParameter("p5", executedBy ?? "SYSTEM"));

                try
                {
                    int attempt = 0;
                    while (true)
                    {
                        if (attempt > 0)
                        {
                            progress?.Invoke(0, 1, "Dữ liệu vừa thay đổi, đang nạp và tính lại tự động...");
                            periodData = _loader.Load(db, period, onlyEmployees);
                            validation = PayrollValidator.Validate(periodData);
                            if (!validation.CanCalculate)
                            {
                                MarkRunStatus(runId, "FAILED", validation.PeriodIssues.First().ToString());
                                issueStore.SaveRunIssues(runId, period, validation.PeriodIssues);
                                throw new PayrollBlockedException(period, validation.PeriodIssues);
                            }
                        }

                        // 3. Tính thuần trong bộ nhớ cho mọi nhân viên hợp lệ
                        var employeeIssues = validation.AllEmployeeIssues.ToList();
                        var warnings = validation.Warnings.ToList();
                        var calculatedList = new List<CalculatedEmployeeRecord>();
                        int total = periodData.Employees.Count;
                        int done = 0;

                        foreach (var emp in periodData.Employees)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            progress?.Invoke(done, Math.Max(1, total), $"Đang tính {done + 1}/{total}: {emp.HoTen}");
                            if (!validation.IsEmployeeSkipped(emp.Manv))
                            {
                                try
                                {
                                    var result = _calculator.Calculate(emp, periodData.Policies, period, runId);
                                    calculatedList.Add(new CalculatedEmployeeRecord
                                    {
                                        Employee = emp,
                                        Result = result,
                                        InsuranceProfile = emp.SingleInsuranceProfile,
                                        UnionProfile = emp.SingleUnionProfile,
                                        TaxProfile = emp.SingleTaxProfile,
                                        DependentCount = emp.ActiveDependents.Count
                                    });
                                    CollectCalculationWarnings(warnings, emp, result);
                                }
                                catch (OperationCanceledException) { throw; }
                                catch (Exception ex)
                                {
                                    var issue = ToEmployeeIssue(ex, emp.Manv, emp.HoTen);
                                    if (issue.Scope == PayrollIssueScope.Period)
                                    {
                                        MarkRunStatus(runId, "FAILED", issue.ToString());
                                        issueStore.SaveRunIssues(runId, period, new[] { issue });
                                        throw PayrollBlockedException.Single(period, issue, ex);
                                    }
                                    employeeIssues.Add(issue);
                                }
                            }
                            done++;
                        }

                        var skippedSet = new HashSet<decimal>(employeeIssues.Where(i => i.Manv.HasValue).Select(i => i.Manv.Value));
                        cancellationToken.ThrowIfCancellationRequested();
                        progress?.Invoke(total, Math.Max(1, total), $"Đang ghi bảng lương ({calculatedList.Count} nhân viên)...");

                        // 4. Giao dịch ghi nguyên tử: khóa kỳ FOR UPDATE → nạp lại đối chiếu mã băm → ghi theo lô
                        bool retryP11 = false;
                        using (var tx = db.Database.BeginTransaction(IsolationLevel.ReadCommitted))
                        {
                            try
                            {
                                // Khóa hàng kỳ công để ngăn chỉnh sửa đồng thời
                                db.Database.SqlQuery<decimal>(
                                    "SELECT MAKYCONG FROM TB_KYCONG WHERE MAKYCONG = :p0 FOR UPDATE",
                                    new OracleParameter("p0", (decimal)period)).Single();

                                // Nạp lại bằng cùng bộ nạp theo lô (~16 truy vấn) rồi so mã băm
                                var reloaded = _loader.Load(db, period, onlyEmployees);
                                if (reloaded.Header.IsFrozen || reloaded.Header.PublishedSlipCount > 0)
                                    throw new PayrollIssueException(PayrollIssueCatalog.PayrollPublished(period));

                                string diff = periodData.Fingerprint.DescribeDifference(reloaded.Fingerprint);
                                if (diff != null)
                                {
                                    if (attempt < MaxP11RetryAttempts)
                                    {
                                        tx.Rollback();
                                        retryP11 = true;
                                    }
                                    else
                                    {
                                        throw new PayrollIssueException(PayrollIssueCatalog.ChangedDuringCalculation(diff));
                                    }
                                }

                                if (!retryP11)
                                {
                                    var deletedSlips = _writer.WriteBatch(
                                        db, tx, period, runId,
                                        reloaded.Header.AttendanceInputRev,
                                        reloaded.Header.AttendancePublishRev,
                                        periodData.Policies,
                                        calculatedList,
                                        skippedSet);

                                    foreach (var old in deletedSlips)
                                    {
                                        var first = employeeIssues.FirstOrDefault(i => i.Manv == old.MANV);
                                        first?.With("OLD_IDBL", old.IDBL).With("OLD_THUC_LINH", old.THUC_LINH).With("OLD_RUN_ID", old.RUN_ID);
                                    }

                                    string status = skippedSet.Count > 0 ? PayrollRunResult.StatusPartial : PayrollRunResult.StatusSuccess;
                                    string summary = skippedSet.Count == 0 ? null : Cut(string.Join("; ", employeeIssues.Take(10).Select(i => i.ToString())), 1000);
                                    db.Database.ExecuteSqlCommand(@"
                                        UPDATE TB_PAYROLL_CALCULATION_RUN
                                        SET TOTAL_EMPLOYEES = :p0, SUCCESS_COUNT = :p1, WARNING_COUNT = :p2, ERROR_COUNT = :p3,
                                            STATUS = :p4, ERROR_SUMMARY = :p5, FINISHED_AT = SYSTIMESTAMP
                                        WHERE RUN_ID = :p6",
                                        new OracleParameter("p0", total + periodData.NoContractEmployees.Count),
                                        new OracleParameter("p1", calculatedList.Count),
                                        new OracleParameter("p2", warnings.Where(w => w.Manv.HasValue).Select(w => w.Manv.Value).Distinct().Count()),
                                        new OracleParameter("p3", skippedSet.Count),
                                        new OracleParameter("p4", status),
                                        new OracleParameter("p5", (object)summary ?? DBNull.Value),
                                        new OracleParameter("p6", runId));

                                    tx.Commit();
                                }
                            }
                            catch (Exception ex)
                            {
                                try { tx.Rollback(); } catch { }
                                MarkRunStatus(runId, "FAILED", ex.Message);
                                if (ex is PayrollIssueException issueError)
                                    throw PayrollBlockedException.Single(period, issueError.Issue, ex);
                                if (Bu.CLASS_SYSTEM.ErrorHelper.IsPayrollFrozen(ex))
                                    throw PayrollBlockedException.Single(period, PayrollIssueCatalog.PayrollPublished(period), ex);
                                throw new InvalidOperationException("Lỗi giao dịch khi lưu bảng lương kỳ " + period + ": " + ex.Message, ex);
                            }
                        }

                        if (retryP11)
                        {
                            attempt++;
                            continue;
                        }

                        issueStore.SaveRunIssues(runId, period, employeeIssues.Concat(warnings));
                        progress?.Invoke(total, Math.Max(1, total), $"Hoàn tất: tính {calculatedList.Count}, bỏ qua {skippedSet.Count} nhân viên.");

                        var runResult = new PayrollRunResult
                        {
                            RUN_ID = runId,
                            MAKYCONG = period,
                            NAM = nam,
                            THANG = thang,
                            EXECUTION_TYPE = partialRun ? PayrollRunResult.TypePartial : PayrollRunResult.TypeFull,
                            TOTAL_EMPLOYEES = total + periodData.NoContractEmployees.Count,
                            SUCCESS_COUNT = calculatedList.Count,
                            ERROR_COUNT = skippedSet.Count,
                            STATUS = skippedSet.Count > 0 ? PayrollRunResult.StatusPartial : PayrollRunResult.StatusSuccess,
                            STARTED_AT = startedAt,
                            FINISHED_AT = DateTime.Now,
                            EXECUTED_BY = executedBy,
                            CalculatedEmployees = calculatedList.Select(c => c.Employee.Manv).ToList(),
                            Skipped = employeeIssues,
                            Warnings = warnings
                        };
                        runResult.WARNING_COUNT = runResult.WarningEmployeeCount;
                        return runResult;
                    }
                }
                catch (OperationCanceledException)
                {
                    MarkRunStatus(runId, "CANCELLED", "Người dùng hủy trước khi ghi bảng lương.");
                    throw;
                }
            }
        }

        public PayrollCalculationResult CalculateSingleEmployeePayroll(
            EmployeePayrollInput input,
            SalaryPolicyDto salaryPolicy,
            InsurancePolicyDto insurancePolicy,
            InsuranceRegionDto region,
            UnionPolicyDto unionPolicy,
            TaxPolicyDto taxPolicy,
            List<TaxBracketDto> monthTaxBrackets,
            EmployeeInsuranceProfileDto insProfile,
            EmployeeUnionProfileDto unionProfile,
            EmployeeTaxProfileDto taxProfile,
            List<DependentDto> dependents,
            decimal? runId = null)
        {
            var policies = PayrollDataLoader.BuildPeriodPolicies(
                salaryPolicy, salaryPolicy, insurancePolicy,
                region != null ? new[] { region } : Array.Empty<InsuranceRegionDto>(),
                unionPolicy, taxPolicy, monthTaxBrackets, null);
            return _calculator.CalculateFromInput(input, policies, region, insProfile, unionProfile, taxProfile, dependents, runId);
        }

        private static void CollectCalculationWarnings(List<PayrollIssue> warnings, EmployeePeriodData emp, PayrollCalculationResult result)
        {
            if (result.NetPay < 0m)
            {
                var w = PayrollIssueCatalog.NegativeNetPay(result.NetPay, result.TienTamUng);
                w.Manv = emp.Manv; w.HoTen = emp.HoTen;
                warnings.Add(w);
            }
            var ot = result.OtCompliance;
            if (ot != null && string.Equals(ot.COMPLIANCE_STATUS, "EXCEEDED_LEGAL_CAP", StringComparison.OrdinalIgnoreCase))
            {
                var w = PayrollIssueCatalog.OtOverLimit(ot.ACTUAL_HOURS_MONTH, ot.ACTUAL_HOURS_YTD, ot.COMPLIANCE_STATUS);
                w.Manv = emp.Manv; w.HoTen = emp.HoTen;
                warnings.Add(w);
            }
        }

        internal static PayrollIssue ToEmployeeIssue(Exception ex, decimal manv, string hoTen)
        {
            var issue = PayrollIssueCatalog.FromPolicyException(ex)
                ?? PayrollIssueCatalog.Unexpected(Bu.CLASS_SYSTEM.ErrorHelper.ResolveUserFriendlyMessage(ex, "tính lương"));
            if (issue.Scope == PayrollIssueScope.Employee)
            {
                issue.Manv = manv;
                issue.HoTen = hoTen;
            }
            if (issue.Code == PayrollIssueCatalog.E99)
                System.Diagnostics.Trace.TraceError($"[PayrollEngine] NV {manv}: {ex}");
            return issue;
        }

        private static bool? _hasTrangThaiInKtkl;
        internal static bool CheckTrangThaiColumnInKtkl(MyEntities db)
        {
            if (_hasTrangThaiInKtkl.HasValue) return _hasTrangThaiInKtkl.Value;
            try
            {
                int cnt = db.Database.SqlQuery<int>(
                    "SELECT COUNT(*) FROM USER_TAB_COLS WHERE TABLE_NAME = 'TB_KHENTHUONG_KYLUAT' AND COLUMN_NAME = 'TRANG_THAI'").FirstOrDefault();
                _hasTrangThaiInKtkl = cnt > 0;
            }
            catch { _hasTrangThaiInKtkl = false; }
            return _hasTrangThaiInKtkl.Value;
        }

        private static string Cut(string s, int max) => s == null ? null : (s.Length > max ? s.Substring(0, max) : s);

        private static void MarkRunStatus(decimal runId, string status, string summary)
        {
            try
            {
                using (var failDb = new MyEntities())
                {
                    failDb.Database.ExecuteSqlCommand(
                        "UPDATE TB_PAYROLL_CALCULATION_RUN SET STATUS=:p0, ERROR_SUMMARY=:p1, FINISHED_AT=SYSTIMESTAMP WHERE RUN_ID=:p2",
                        new OracleParameter("p0", status),
                        new OracleParameter("p1", (object)Cut(summary, 1000) ?? DBNull.Value),
                        new OracleParameter("p2", runId));
                }
            }
            catch (Exception logError)
            {
                System.Diagnostics.Trace.TraceError($"[PayrollEngine] Không cập nhật được trạng thái lần tính {runId}: {logError.Message}");
            }
        }
    }
}
