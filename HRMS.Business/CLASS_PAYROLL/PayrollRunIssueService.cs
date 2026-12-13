using Bu.CLASS_SYSTEM;
using DA;
using Newtonsoft.Json;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace Bu.CLASS_PAYROLL
{
    /// <summary>
    /// Vấn đề của từng lần tính lương, danh sách "nhân viên chưa tính" và loại trừ "Không trả lương kỳ này".
    /// Bảng: TB_PAYROLL_RUN_ISSUE, TB_PAYROLL_EXCLUSION (migration V1_50). Khi DB chưa chạy V1_50:
    /// đọc trả về rỗng, ghi vấn đề bị bỏ qua (chỉ log), thao tác loại trừ báo lỗi rõ ràng.
    /// </summary>
    public class PayrollRunIssueService
    {
        public const int MinReasonLength = 5;
        private const string SchemaMissingMessage = "Cơ sở dữ liệu chưa có bảng TB_PAYROLL_RUN_ISSUE / TB_PAYROLL_EXCLUSION. Quản trị viên cần chạy database/migrations/V1_50__payroll_run_issue_and_exclusion.sql.";

        private static readonly object SchemaLock = new object();
        private static bool? _schemaReady;

        /// <summary>DB đã có hai bảng của V1_50 chưa (kết quả "có" được lưu lại cho cả tiến trình).</summary>
        public bool IsSchemaReady()
        {
            lock (SchemaLock)
            {
                if (_schemaReady == true) return true;
                using (var db = new MyEntities())
                {
                    int n = db.Database.SqlQuery<int>("SELECT COUNT(*) FROM USER_TABLES WHERE TABLE_NAME IN ('TB_PAYROLL_RUN_ISSUE','TB_PAYROLL_EXCLUSION')").Single();
                    bool ready = n == 2;
                    if (ready) _schemaReady = true;
                    return ready;
                }
            }
        }

        // ------------------------------------------------------------------
        // Nhân viên chưa tính
        // ------------------------------------------------------------------

        /// <summary>
        /// NV có hợp đồng trong kỳ nhưng chưa có phiếu lương và chưa được loại trừ, kèm lý do của lần tính gần nhất.
        /// </summary>
        public List<PayrollPendingEmployee> GetPendingEmployees(int period)
        {
            RequireValidPeriod(period);
            bool schema = IsSchemaReady();
            using (var db = new MyEntities())
            {
                var rows = QueryPending(db, period, schema);
                if (rows.Count == 0 || !schema) return rows;

                var issues = LoadLatestEmployeeIssues(db, period);
                foreach (var row in rows)
                {
                    List<IssueRow> mine;
                    if (!issues.TryGetValue(row.Manv, out mine)) continue;
                    row.LastIssues = mine.Select(ToIssue).ToList();
                    row.LastRunId = mine[0].RUN_ID;
                    row.LastRunAt = mine[0].RUN_STARTED_AT;
                }
                return rows;
            }
        }

        public int CountPending(int period)
        {
            RequireValidPeriod(period);
            using (var db = new MyEntities())
                return QueryPending(db, period, IsSchemaReady()).Count;
        }

        /// <summary>Danh sách vấn đề đã lưu của một lần tính (bỏ qua, cảnh báo, chặn kỳ).</summary>
        public List<PayrollIssue> GetRunIssues(decimal runId)
        {
            if (!IsSchemaReady()) return new List<PayrollIssue>();
            using (var db = new MyEntities())
            {
                return db.Database.SqlQuery<IssueRow>(IssueSelect + " WHERE i.RUN_ID = :p0 ORDER BY i.ID",
                    new OracleParameter("p0", runId)).ToList().Select(ToIssue).ToList();
            }
        }

        // ------------------------------------------------------------------
        // Loại trừ "Không trả lương kỳ này"
        // ------------------------------------------------------------------

        public List<PayrollExclusionDto> GetExclusions(int period)
        {
            RequireValidPeriod(period);
            if (!IsSchemaReady()) return new List<PayrollExclusionDto>();
            using (var db = new MyEntities())
            {
                return db.Database.SqlQuery<ExclusionRow>(@"
                    SELECT x.ID, x.MAKYCONG, x.MANV, nv.HOTEN, x.LY_DO, x.CREATED_BY, CAST(x.CREATED_AT AS DATE) AS CREATED_AT
                    FROM TB_PAYROLL_EXCLUSION x LEFT JOIN TB_NHANVIEN nv ON nv.MANV = x.MANV
                    WHERE x.MAKYCONG = :p0 AND x.REVOKED_AT IS NULL ORDER BY x.MANV",
                    new OracleParameter("p0", period)).ToList()
                    .Select(r => new PayrollExclusionDto
                    {
                        Id = r.ID, Period = (int)r.MAKYCONG, Manv = r.MANV, HoTen = r.HOTEN, LyDo = r.LY_DO,
                        CreatedBy = r.CREATED_BY, CreatedAt = r.CREATED_AT
                    }).ToList();
            }
        }

        /// <summary>
        /// Đánh dấu "Không trả lương kỳ này" cho các NV đang chưa có phiếu. Bắt buộc lý do (≥ 5 ký tự).
        /// Từ chối NV đã có phiếu, NV không thuộc kỳ, hoặc kỳ đã công bố. Ghi trong một giao dịch.
        /// </summary>
        public int ExcludeEmployees(int period, IEnumerable<decimal> manvs, string reason, decimal actorId)
        {
            RequireValidPeriod(period);
            RequireSchema();
            string lyDo = (reason ?? "").Trim();
            if (lyDo.Length < MinReasonLength)
                throw new BusinessException("EXCLUSION_REASON_REQUIRED", $"Cần nhập lý do không trả lương kỳ này (tối thiểu {MinReasonLength} ký tự).", "LY_DO");
            var targets = (manvs ?? Enumerable.Empty<decimal>()).Distinct().ToList();
            if (targets.Count == 0)
                throw new BusinessException("EXCLUSION_NO_EMPLOYEE", "Chưa chọn nhân viên nào để đánh dấu không trả lương kỳ này.");

            using (var db = new MyEntities())
            using (var tx = db.Database.BeginTransaction(IsolationLevel.ReadCommitted))
            {
                EnsurePeriodOpen(db, period);
                var pending = QueryPending(db, period, true).Select(p => p.Manv).ToList();
                var invalid = targets.Where(m => !pending.Contains(m)).ToList();
                if (invalid.Count > 0)
                    throw new BusinessException("EXCLUSION_NOT_PENDING",
                        $"Chỉ đánh dấu được nhân viên chưa có phiếu lương kỳ {P(period)} và chưa bị loại trừ. Không hợp lệ: NV {string.Join(", ", invalid.Take(10).Select(m => m.ToString("0")))}{(invalid.Count > 10 ? " …" : "")}.");

                foreach (var manv in targets)
                {
                    db.Database.ExecuteSqlCommand(
                        "INSERT INTO TB_PAYROLL_EXCLUSION (MAKYCONG, MANV, LY_DO, CREATED_BY) VALUES (:p0, :p1, :p2, :p3)",
                        new OracleParameter("p0", period), new OracleParameter("p1", manv),
                        new OracleParameter("p2", lyDo), new OracleParameter("p3", actorId));
                }
                tx.Commit();
                return targets.Count;
            }
        }

        /// <summary>Thu hồi loại trừ (giữ dấu vết bằng REVOKED_*). Bắt buộc lý do.</summary>
        public void RevokeExclusion(int period, decimal manv, string reason, decimal actorId)
        {
            RequireValidPeriod(period);
            RequireSchema();
            string lyDo = (reason ?? "").Trim();
            if (lyDo.Length < MinReasonLength)
                throw new BusinessException("EXCLUSION_REASON_REQUIRED", $"Cần nhập lý do thu hồi (tối thiểu {MinReasonLength} ký tự).", "LY_DO");
            using (var db = new MyEntities())
            using (var tx = db.Database.BeginTransaction(IsolationLevel.ReadCommitted))
            {
                EnsurePeriodOpen(db, period);
                int changed = db.Database.ExecuteSqlCommand(@"
                    UPDATE TB_PAYROLL_EXCLUSION SET REVOKED_BY = :p0, REVOKED_AT = SYSTIMESTAMP, REVOKE_REASON = :p1
                    WHERE MAKYCONG = :p2 AND MANV = :p3 AND REVOKED_AT IS NULL",
                    new OracleParameter("p0", actorId), new OracleParameter("p1", lyDo),
                    new OracleParameter("p2", period), new OracleParameter("p3", manv));
                if (changed == 0)
                    throw new BusinessException("EXCLUSION_NOT_FOUND", $"NV {manv:0} không có loại trừ còn hiệu lực ở kỳ {P(period)}.");
                tx.Commit();
            }
        }

        // ------------------------------------------------------------------
        // Ghi vấn đề của lần tính (engine gọi). Không bao giờ ném lỗi ra ngoài.
        // ------------------------------------------------------------------

        internal void SaveRunIssues(decimal runId, decimal period, IEnumerable<PayrollIssue> issues)
        {
            var list = (issues ?? Enumerable.Empty<PayrollIssue>()).Where(i => i != null).ToList();
            if (list.Count == 0) return;
            try
            {
                if (!IsSchemaReady())
                {
                    System.Diagnostics.Trace.TraceWarning($"[PayrollRunIssue] Bỏ qua lưu {list.Count} vấn đề của lần tính {runId}: chưa chạy V1_50.");
                    return;
                }
                using (var db = new MyEntities())
                using (var tx = db.Database.BeginTransaction(IsolationLevel.ReadCommitted))
                {
                    foreach (var i in list)
                    {
                        db.Database.ExecuteSqlCommand(@"
                            INSERT INTO TB_PAYROLL_RUN_ISSUE (RUN_ID, MAKYCONG, MANV, CODE, SEVERITY, TITLE, DETAIL, ACTION_CODE, ACTION_LABEL, ISSUE_DATE, ARGS_JSON)
                            VALUES (:p0, :p1, :p2, :p3, :p4, :p5, :p6, :p7, :p8, :p9, :p10)",
                            new OracleParameter("p0", runId),
                            new OracleParameter("p1", period),
                            new OracleParameter("p2", (object)i.Manv ?? DBNull.Value),
                            new OracleParameter("p3", Cut(i.Code ?? PayrollIssueCatalog.E99, 60)),
                            new OracleParameter("p4", SeverityCode(i.Severity)),
                            new OracleParameter("p5", (object)Cut(i.Title, 200) ?? DBNull.Value),
                            new OracleParameter("p6", (object)Cut(i.Detail, 2000) ?? DBNull.Value),
                            new OracleParameter("p7", (object)Cut(i.ActionCode, 60) ?? DBNull.Value),
                            new OracleParameter("p8", (object)Cut(i.ActionLabel, 500) ?? DBNull.Value),
                            new OracleParameter("p9", (object)i.Ngay ?? DBNull.Value),
                            new OracleParameter("p10", OracleDbType.Clob) { Value = ArgsJson(i) });
                    }
                    tx.Commit();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError($"[PayrollRunIssue] Không lưu được vấn đề của lần tính {runId}: {ex}");
            }
        }

        // ------------------------------------------------------------------
        // Nội bộ
        // ------------------------------------------------------------------

        private static List<PayrollPendingEmployee> QueryPending(MyEntities db, int period, bool exclusionTableExists)
        {
            var start = new DateTime(period / 100, period % 100, 1);
            var end = start.AddMonths(1).AddDays(-1);
            string exclusion = exclusionTableExists
                ? " AND NOT EXISTS (SELECT 1 FROM TB_PAYROLL_EXCLUSION x WHERE x.MAKYCONG = :p_period AND x.MANV = e.MANV AND x.REVOKED_AT IS NULL)"
                : "";
            string sql = $@"
                SELECT e.MANV, e.HOTEN, pb.TENPB FROM ({PayrollSql.EligibleEmployees}) e
                LEFT JOIN TB_PHONGBAN pb ON pb.IDPB = e.IDPB
                WHERE NOT EXISTS (SELECT 1 FROM TB_BANGLUONG b WHERE b.MAKYCONG = :p_period AND b.MANV = e.MANV){exclusion}
                ORDER BY e.MANV";
            return PayrollPreparationSql.Query<PendingRow>(db, sql,
                    new OracleParameter("p_start", start), new OracleParameter("p_end", end), new OracleParameter("p_period", period))
                .Select(r => new PayrollPendingEmployee { Manv = r.MANV, HoTen = r.HOTEN, TenPhongBan = r.TENPB })
                .ToList();
        }

        /// <summary>
        /// Bản ADO.NET (dùng chung giao dịch của bước công bố) của danh sách NV chưa tính, kèm lý do lần tính gần nhất.
        /// <paramref name="company"/> khác null: chỉ NV thuộc công ty đó (người dùng Web bị giới hạn công ty).
        /// </summary>
        internal static List<PayrollPendingEmployee> QueryPending(OracleConnection conn, OracleTransaction tx, int period, decimal? company)
        {
            var start = new DateTime(period / 100, period % 100, 1);
            var end = start.AddMonths(1).AddDays(-1);
            bool schema;
            using (var cmd = new OracleCommand("SELECT COUNT(*) FROM USER_TABLES WHERE TABLE_NAME IN ('TB_PAYROLL_RUN_ISSUE','TB_PAYROLL_EXCLUSION')", conn))
            {
                cmd.Transaction = tx;
                schema = Convert.ToInt32(cmd.ExecuteScalar()) == 2;
            }
            string exclusion = schema ? " AND NOT EXISTS (SELECT 1 FROM TB_PAYROLL_EXCLUSION x WHERE x.MAKYCONG = :p_period AND x.MANV = e.MANV AND x.REVOKED_AT IS NULL)" : "";
            string companyFilter = company.HasValue ? " AND nv.IDCTY = :p_company" : "";
            string lastIssue = schema ? @",
                    (SELECT LISTAGG(i.DETAIL, ' | ' ON OVERFLOW TRUNCATE) WITHIN GROUP (ORDER BY i.ID) FROM TB_PAYROLL_RUN_ISSUE i
                      WHERE i.MAKYCONG = :p_period AND i.MANV = e.MANV AND i.SEVERITY = 'SKIP'
                        AND i.RUN_ID = (SELECT MAX(j.RUN_ID) FROM TB_PAYROLL_RUN_ISSUE j WHERE j.MAKYCONG = :p_period AND j.MANV = e.MANV)) AS LAST_DETAIL" : ", CAST(NULL AS NVARCHAR2(10)) AS LAST_DETAIL";
            string sql = $@"
                SELECT e.MANV, e.HOTEN, pb.TENPB{lastIssue}
                FROM ({PayrollSql.EligibleEmployees}) e
                JOIN TB_NHANVIEN nv ON nv.MANV = e.MANV
                LEFT JOIN TB_PHONGBAN pb ON pb.IDPB = e.IDPB
                WHERE NOT EXISTS (SELECT 1 FROM TB_BANGLUONG b WHERE b.MAKYCONG = :p_period AND b.MANV = e.MANV){exclusion}{companyFilter}
                ORDER BY e.MANV";
            var result = new List<PayrollPendingEmployee>();
            using (var cmd = new OracleCommand(sql, conn))
            {
                cmd.Transaction = tx;
                cmd.BindByName = true;
                cmd.Parameters.Add("p_start", start);
                cmd.Parameters.Add("p_end", end);
                cmd.Parameters.Add("p_period", period);
                if (company.HasValue) cmd.Parameters.Add("p_company", company.Value);
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        var item = new PayrollPendingEmployee
                        {
                            Manv = Convert.ToDecimal(r["MANV"]),
                            HoTen = r["HOTEN"] as string,
                            TenPhongBan = r["TENPB"] as string
                        };
                        var detail = r["LAST_DETAIL"] as string;
                        if (!string.IsNullOrWhiteSpace(detail))
                            item.LastIssues.Add(new PayrollIssue { Code = PayrollIssueCatalog.E99, Scope = PayrollIssueScope.Employee, Severity = PayrollIssueSeverity.SkipEmployee, Manv = item.Manv, HoTen = item.HoTen, Detail = detail });
                        result.Add(item);
                    }
                }
            }
            return result;
        }

        private const string IssueSelect = @"
            SELECT i.ID, i.RUN_ID, i.MAKYCONG, i.MANV, nv.HOTEN, i.CODE, i.SEVERITY, i.TITLE, i.DETAIL, i.ACTION_CODE, i.ACTION_LABEL,
                   i.ISSUE_DATE, DBMS_LOB.SUBSTR(i.ARGS_JSON, 2000, 1) AS ARGS_JSON, CAST(r.STARTED_AT AS DATE) AS RUN_STARTED_AT
            FROM TB_PAYROLL_RUN_ISSUE i
            LEFT JOIN TB_NHANVIEN nv ON nv.MANV = i.MANV
            LEFT JOIN TB_PAYROLL_CALCULATION_RUN r ON r.RUN_ID = i.RUN_ID";

        private static Dictionary<decimal, List<IssueRow>> LoadLatestEmployeeIssues(MyEntities db, int period)
        {
            var rows = db.Database.SqlQuery<IssueRow>(IssueSelect + @"
                WHERE i.MAKYCONG = :p0 AND i.MANV IS NOT NULL
                  AND i.RUN_ID = (SELECT MAX(j.RUN_ID) FROM TB_PAYROLL_RUN_ISSUE j WHERE j.MAKYCONG = i.MAKYCONG AND j.MANV = i.MANV)
                ORDER BY i.MANV, i.ID", new OracleParameter("p0", period)).ToList();
            return rows.GroupBy(r => r.MANV.Value).ToDictionary(g => g.Key, g => g.ToList());
        }

        private static PayrollIssue ToIssue(IssueRow r)
        {
            var issue = new PayrollIssue
            {
                Code = r.CODE,
                Severity = r.SEVERITY == "BLOCK_PERIOD" ? PayrollIssueSeverity.BlockPeriod : r.SEVERITY == "WARNING" ? PayrollIssueSeverity.Warning : PayrollIssueSeverity.SkipEmployee,
                Scope = r.MANV.HasValue ? PayrollIssueScope.Employee : PayrollIssueScope.Period,
                Manv = r.MANV,
                HoTen = r.HOTEN,
                Ngay = r.ISSUE_DATE,
                Title = r.TITLE,
                Detail = r.DETAIL,
                ActionCode = r.ACTION_CODE,
                ActionLabel = r.ACTION_LABEL
            };
            if (!string.IsNullOrWhiteSpace(r.ARGS_JSON))
            {
                try
                {
                    var args = JsonConvert.DeserializeObject<Dictionary<string, object>>(r.ARGS_JSON);
                    if (args != null) issue.Args = args;
                }
                catch (JsonException) { /* ARGS_JSON bị cắt hoặc hỏng: bỏ qua, vẫn hiển thị được Detail */ }
            }
            return issue;
        }

        internal static string SeverityCode(PayrollIssueSeverity severity) =>
            severity == PayrollIssueSeverity.BlockPeriod ? "BLOCK_PERIOD" : severity == PayrollIssueSeverity.Warning ? "WARNING" : "SKIP";

        private static string ArgsJson(PayrollIssue issue) =>
            issue.Args == null || issue.Args.Count == 0 ? "{}" : JsonConvert.SerializeObject(issue.Args);

        private static string Cut(string s, int max) => s == null ? null : (s.Length > max ? s.Substring(0, max) : s);

        private static void EnsurePeriodOpen(MyEntities db, int period)
        {
            var locked = db.Database.SqlQuery<decimal?>("SELECT NVL(LUONG_CONGBO_LOCKED,0) FROM TB_KYCONG WHERE MAKYCONG = :p0 FOR UPDATE",
                new OracleParameter("p0", period)).FirstOrDefault();
            if (locked == null)
                throw new BusinessException("PERIOD_NOT_FOUND", $"Không tìm thấy kỳ công {P(period)}.");
            if (locked == 1)
                throw new BusinessException("PAYROLL_FROZEN", ErrorHelper.PayrollFrozenMessage);
        }

        private void RequireSchema()
        {
            if (!IsSchemaReady()) throw new BusinessException("PAYROLL_SCHEMA_MISSING", SchemaMissingMessage);
        }

        private static void RequireValidPeriod(int period)
        {
            if (!PayrollReadinessService.IsValidPeriod(period))
                throw new BusinessException("INVALID_PERIOD", $"Kỳ {period} không hợp lệ (định dạng yyyyMM).");
        }

        private static string P(int period) => $"{period % 100:00}/{period / 100}";

        private sealed class PendingRow
        {
            public decimal MANV { get; set; }
            public string HOTEN { get; set; }
            public string TENPB { get; set; }
        }

        private sealed class ExclusionRow
        {
            public decimal ID { get; set; }
            public decimal MAKYCONG { get; set; }
            public decimal MANV { get; set; }
            public string HOTEN { get; set; }
            public string LY_DO { get; set; }
            public decimal CREATED_BY { get; set; }
            public DateTime CREATED_AT { get; set; }
        }

        private sealed class IssueRow
        {
            public decimal ID { get; set; }
            public decimal RUN_ID { get; set; }
            public decimal MAKYCONG { get; set; }
            public decimal? MANV { get; set; }
            public string HOTEN { get; set; }
            public string CODE { get; set; }
            public string SEVERITY { get; set; }
            public string TITLE { get; set; }
            public string DETAIL { get; set; }
            public string ACTION_CODE { get; set; }
            public string ACTION_LABEL { get; set; }
            public DateTime? ISSUE_DATE { get; set; }
            public string ARGS_JSON { get; set; }
            public DateTime? RUN_STARTED_AT { get; set; }
        }
    }
}
