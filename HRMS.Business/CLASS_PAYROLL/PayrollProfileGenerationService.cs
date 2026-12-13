using Bu.CLASS_SYSTEM;
using DA;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bu.CLASS_PAYROLL
{
    /// <summary>
    /// Bước riêng "Sinh hồ sơ theo hợp đồng" (thay cho việc engine tự tạo hồ sơ ngầm khi tính).
    /// Chỉ tạo cho NV có hợp đồng trong kỳ mà CHƯA có hồ sơ hiệu lực tại ngày tính; không sửa hồ sơ có sẵn.
    ///
    /// Mặc định (quy tắc đã chốt 03/12/2026):
    ///  - Công đoàn: không phải đoàn viên (LA_DOAN_VIEN = 0).
    ///  - Thuế: MST lấy từ CCCD (12 số), cư trú = 1, ủy quyền quyết toán = 0; không tạo người phụ thuộc.
    ///  - Bảo hiểm: vùng lương lấy từ công ty (TB_CONGTY.VUNG_LUONG, V1_49).
    ///  - Tham gia BH theo loại hợp đồng (Q3 – CHỜ KẾ TOÁN XÁC NHẬN): hợp đồng thử việc (LOAIHD = 1) không tham gia;
    ///    hợp đồng khác tham gia BHXH/BHYT/TNLĐ; BHTN không áp dụng cho người nước ngoài.
    /// Hồ sơ sinh ra có DATA_ORIGIN = 'TU_DONG_THEO_HD' để nhân sự rà soát / người lao động tự khai thay thế.
    /// </summary>
    public class PayrollProfileGenerationService
    {
        public const decimal ProbationContractType = 1m;

        public ProfileGenerationPreview Preview(int period, IReadOnlyCollection<decimal> onlyEmployees = null)
        {
            RequireValidPeriod(period);
            using (var db = new MyEntities())
                return BuildPreview(db, period, onlyEmployees);
        }

        /// <summary>
        /// Tạo đúng các mục trong bản xem trước, trong một giao dịch. Mục nào đã có hồ sơ (người khác vừa tạo) thì bỏ qua.
        /// </summary>
        public ProfileGenerationResult Generate(ProfileGenerationPreview preview, decimal actorId)
        {
            if (preview == null) throw new ArgumentNullException(nameof(preview));
            RequireValidPeriod(preview.Period);
            var result = new ProfileGenerationResult { Period = preview.Period };
            if (preview.ToCreate.Count == 0) return result;

            using (var db = new MyEntities())
            using (var tx = db.Database.BeginTransaction(IsolationLevel.ReadCommitted))
            {
                bool hasOrigin = HasOriginColumns(db);
                foreach (var manv in preview.ToCreate.Select(i => i.Manv).Distinct().OrderBy(m => m))
                    db.Database.SqlQuery<decimal>("SELECT MANV FROM TB_NHANVIEN WHERE MANV = :p0 FOR UPDATE", new OracleParameter("p0", manv)).ToList();

                // Đọc lại dữ liệu nguồn ngay trong giao dịch, không tin giá trị trong bản xem trước do UI giữ.
                var fresh = BuildPreview(db, preview.Period, preview.ToCreate.Select(i => i.Manv).Distinct().ToList());
                var freshKeys = new HashSet<string>(fresh.ToCreate.Select(Key));
                var sources = LoadSources(db, preview.Period, preview.ToCreate.Select(i => i.Manv).Distinct().ToList()).ToDictionary(s => s.MANV);

                foreach (var item in preview.ToCreate)
                {
                    if (!freshKeys.Contains(Key(item)) || !sources.ContainsKey(item.Manv)) { result.SkippedAlreadyExists++; continue; }
                    var src = sources[item.Manv];
                    var plan = fresh.ToCreate.First(i => Key(i) == Key(item));
                    string note = $"Sinh theo HĐ {src.SOHD} từ {plan.EffectiveFrom:dd/MM/yyyy} (người thực hiện {actorId:0})";
                    switch (item.ProfileType)
                    {
                        case PayrollProfileTypes.Insurance:
                            InsertInsurance(db, src, plan.EffectiveFrom, hasOrigin, note); result.InsuranceCreated++; break;
                        case PayrollProfileTypes.Union:
                            InsertUnion(db, src, plan.EffectiveFrom, hasOrigin, note); result.UnionCreated++; break;
                        case PayrollProfileTypes.Tax:
                            InsertTax(db, src, plan.EffectiveFrom, hasOrigin, note); result.TaxCreated++; break;
                    }
                }
                tx.Commit();
            }
            return result;
        }

        /// <summary>Nhân sự xác nhận hồ sơ tự sinh là đúng (đổi DATA_ORIGIN sang NHAN_SU_XAC_NHAN). Không đổi giá trị hồ sơ.</summary>
        public int ConfirmProfiles(string profileType, IEnumerable<decimal> profileIds, decimal actorId)
        {
            string table = TableOf(profileType);
            var ids = (profileIds ?? Enumerable.Empty<decimal>()).Distinct().ToList();
            if (ids.Count == 0) return 0;
            using (var db = new MyEntities())
            {
                if (!HasOriginColumns(db))
                    throw new BusinessException("PAYROLL_SCHEMA_MISSING", "Cơ sở dữ liệu chưa có cột DATA_ORIGIN (V1_38). Quản trị viên cần chạy database/migrations/V1_38__payroll_profile_source_metadata.sql.");
                using (var tx = db.Database.BeginTransaction(IsolationLevel.ReadCommitted))
                {
                    int changed = 0;
                    foreach (var id in ids)
                    {
                        changed += db.Database.ExecuteSqlCommand(
                            $"UPDATE {table} SET DATA_ORIGIN = :p0, SOURCE_NOTE = :p1 WHERE ID = :p2 AND DATA_ORIGIN = :p3",
                            new OracleParameter("p0", PayrollProfileOrigins.ConfirmedByHr),
                            new OracleParameter("p1", $"Nhân sự xác nhận {DateTime.Now:dd/MM/yyyy HH:mm} (người thực hiện {actorId:0})"),
                            new OracleParameter("p2", id),
                            new OracleParameter("p3", PayrollProfileOrigins.GeneratedFromContract));
                    }
                    tx.Commit();
                    return changed;
                }
            }
        }

        // ------------------------------------------------------------------
        // Quy tắc thuần (có test riêng, không cần DB)
        // ------------------------------------------------------------------

        /// <summary>Kết quả tham gia BH theo loại hợp đồng và quốc tịch (Q3 – chờ kế toán xác nhận).</summary>
        public static InsuranceParticipation DecideParticipation(decimal? contractType, bool isForeign)
        {
            if (contractType == ProbationContractType)
                return new InsuranceParticipation { Bhxh = 0, Bhyt = 0, Bhtn = 0, Tnld = 0, Note = "HĐ thử việc: không tham gia BH bắt buộc" };
            return new InsuranceParticipation { Bhxh = 1, Bhyt = 1, Bhtn = isForeign ? 0 : 1, Tnld = 1, Note = isForeign ? "Người nước ngoài: không tham gia BHTN" : null };
        }

        /// <summary>MST lấy từ CCCD khi CCCD đúng 12 chữ số; ngược lại để trống (cảnh báo W02).</summary>
        public static string TaxCodeFromCitizenId(string cccd)
        {
            string digits = Regex.Replace(cccd ?? "", @"\s", "");
            return Regex.IsMatch(digits, @"^\d{12}$") ? digits : null;
        }

        public static bool IsForeignNationality(string tenQuocTich)
        {
            if (string.IsNullOrWhiteSpace(tenQuocTich)) return false;
            // NormalizeName bỏ dấu và trả chữ HOA ("Việt Nam" → "VIET NAM").
            string n = PayrollReadinessService.NormalizeName(tenQuocTich).Replace(" ", "").ToLowerInvariant();
            return !(n.Contains("vietnam") || n == "vn");
        }

        /// <summary>Ngày bắt đầu hồ sơ mới: ngày bắt đầu HĐ, nhưng không trùng hồ sơ cũ đã kết thúc sau ngày đó.</summary>
        public static DateTime EffectiveFrom(DateTime contractStart, DateTime? latestExistingEnd)
        {
            var start = contractStart.Date;
            if (latestExistingEnd.HasValue && latestExistingEnd.Value.Date >= start) start = latestExistingEnd.Value.Date.AddDays(1);
            return start;
        }

        public sealed class InsuranceParticipation
        {
            public int Bhxh { get; set; }
            public int Bhyt { get; set; }
            public int Bhtn { get; set; }
            public int Tnld { get; set; }
            public string Note { get; set; }
        }

        // ------------------------------------------------------------------
        // Nội bộ
        // ------------------------------------------------------------------

        private ProfileGenerationPreview BuildPreview(MyEntities db, int period, IReadOnlyCollection<decimal> onlyEmployees)
        {
            var preview = new ProfileGenerationPreview { Period = period, PreparedAt = DateTime.Now };
            var sources = LoadSources(db, period, onlyEmployees);
            if (sources.Count == 0) return preview;
            var manvs = sources.Select(s => s.MANV).ToList();
            var dates = ProfileDates(db, period, manvs);
            bool regionColumn = HasCompanyRegionColumn(db);

            var ins = LoadProfiles(db, "TB_NHANVIEN_BAOHIEM_THAM_GIA", "NGAY_BAT_DAU", "NGAY_KET_THUC");
            var uni = LoadProfiles(db, "TB_NHANVIEN_CONG_DOAN_THAM_GIA", "NGAY_GIA_NHAP", "NGAY_KET_THUC");
            var tax = LoadProfiles(db, "TB_NHANVIEN_THUE", "NGAY_HIEU_LUC", "NGAY_HET_HIEU_LUC");

            foreach (var s in sources)
            {
                DateTime at = dates[s.MANV];
                bool foreign = IsForeignNationality(s.TENQT);

                // Bảo hiểm
                if (!HasEffective(ins, s.MANV, at))
                {
                    var item = NewItem(s, PayrollProfileTypes.Insurance, EffectiveFrom(s.CONTRACT_START, LatestEnd(ins, s.MANV)));
                    if (!regionColumn)
                        item.RejectReason = "Cơ sở dữ liệu chưa có cột TB_CONGTY.VUNG_LUONG. Quản trị viên cần chạy database/migrations/V1_49__company_wage_region.sql.";
                    else if (!s.VUNG_LUONG.HasValue)
                        item.RejectReason = $"Công ty {(string.IsNullOrWhiteSpace(s.TENCTY) ? "(chưa gán công ty)" : s.TENCTY)} chưa khai báo vùng lương. Mở Công ty → Vùng lương.";
                    else
                    {
                        var p = DecideParticipation(s.LOAIHD, foreign);
                        item.Summary = $"Vùng {RegionText(s.VUNG_LUONG.Value)}; BHXH: {YesNo(p.Bhxh)}; BHYT: {YesNo(p.Bhyt)}; BHTN: {YesNo(p.Bhtn)}; TNLĐ-BNN: {YesNo(p.Tnld)}" + (p.Note == null ? "" : " (" + p.Note + ")");
                    }
                    if (item.EffectiveFrom > at && item.RejectReason == null)
                        item.RejectReason = $"Đã có hồ sơ bảo hiểm kết thúc sau ngày {at:dd/MM/yyyy}; cần sửa thời hạn hồ sơ cũ.";
                    (item.RejectReason == null ? preview.ToCreate : preview.Rejected).Add(item);
                }

                // Công đoàn
                if (!HasEffective(uni, s.MANV, at))
                {
                    var item = NewItem(s, PayrollProfileTypes.Union, EffectiveFrom(s.CONTRACT_START, LatestEnd(uni, s.MANV)));
                    item.Summary = "Không phải đoàn viên (mặc định; NLĐ tự khai nếu là đoàn viên)";
                    if (item.EffectiveFrom > at) item.RejectReason = $"Đã có hồ sơ công đoàn kết thúc sau ngày {at:dd/MM/yyyy}; cần sửa thời hạn hồ sơ cũ.";
                    (item.RejectReason == null ? preview.ToCreate : preview.Rejected).Add(item);
                }

                // Thuế
                if (!HasEffective(tax, s.MANV, at))
                {
                    var item = NewItem(s, PayrollProfileTypes.Tax, EffectiveFrom(s.CONTRACT_START, LatestEnd(tax, s.MANV)));
                    string mst = TaxCodeFromCitizenId(s.CCCD);
                    item.Summary = $"MST: {(mst ?? "(trống)")}; Cư trú: Có; Ủy quyền quyết toán: Không; Người phụ thuộc: 0";
                    var warnings = new List<string>();
                    if (mst == null) warnings.Add("W02: chưa có CCCD 12 số nên MST để trống");
                    if (foreign) warnings.Add("W01: người nước ngoài, đang mặc định cư trú – cần xác minh");
                    item.Warning = warnings.Count == 0 ? null : string.Join("; ", warnings);
                    if (item.EffectiveFrom > at) item.RejectReason = $"Đã có hồ sơ thuế kết thúc sau ngày {at:dd/MM/yyyy}; cần sửa thời hạn hồ sơ cũ.";
                    (item.RejectReason == null ? preview.ToCreate : preview.Rejected).Add(item);
                }
            }
            return preview;
        }

        private static ProfileGenerationItem NewItem(SourceRow s, string type, DateTime from) =>
            new ProfileGenerationItem { Manv = s.MANV, HoTen = s.HOTEN, SoHd = s.SOHD, ProfileType = type, EffectiveFrom = from };

        private static string Key(ProfileGenerationItem i) => i.ProfileType + "|" + i.Manv.ToString("0");

        private static string YesNo(int v) => v == 1 ? "Có" : "Không";

        private static string RegionText(decimal v) => v == 1 ? "I" : v == 2 ? "II" : v == 3 ? "III" : v == 4 ? "IV" : v.ToString("0");

        private static List<SourceRow> LoadSources(MyEntities db, int period, IReadOnlyCollection<decimal> onlyEmployees)
        {
            var start = new DateTime(period / 100, period % 100, 1);
            var end = start.AddMonths(1).AddDays(-1);
            bool regionColumn = HasCompanyRegionColumn(db);
            string region = regionColumn ? "ct.VUNG_LUONG" : "CAST(NULL AS NUMBER)";
            string sql = $@"
                SELECT e.MANV, e.HOTEN, e.CONTRACT_START, e.CONTRACT_END, hd.SOHD, hd.LOAIHD, nv.CCCD, qt.TENQT, ct.TENCTY, {region} AS VUNG_LUONG
                FROM ({PayrollSql.EligibleEmployees}) e
                JOIN TB_NHANVIEN nv ON nv.MANV = e.MANV
                LEFT JOIN TB_HOPDONG hd ON hd.MANV = e.MANV AND hd.DEL_DATE IS NULL AND hd.NGAYBATDAU = e.CONTRACT_START
                LEFT JOIN TB_QUOCTICH qt ON qt.IDQT = nv.IDQT
                LEFT JOIN TB_CONGTY ct ON ct.IDCTY = nv.IDCTY
                ORDER BY e.MANV";
            var rows = PayrollPreparationSql.Query<SourceRow>(db, sql, new OracleParameter("p_start", start), new OracleParameter("p_end", end));
            // Một NV có thể có 2 HĐ cùng ngày bắt đầu (dữ liệu lỗi): giữ dòng đầu, E03 sẽ báo chồng lấn khi tính.
            rows = rows.GroupBy(r => r.MANV).Select(g => g.First()).ToList();
            if (onlyEmployees != null)
            {
                var set = new HashSet<decimal>(onlyEmployees);
                rows = rows.Where(r => set.Contains(r.MANV)).ToList();
            }
            return rows;
        }

        /// <summary>Ngày hồ sơ phải có hiệu lực: cuối kỳ, hoặc ngày kết thúc HĐ nếu sớm hơn (cùng quy tắc engine).</summary>
        private static Dictionary<decimal, DateTime> ProfileDates(MyEntities db, int period, IReadOnlyCollection<decimal> manvs)
        {
            var start = new DateTime(period / 100, period % 100, 1);
            var end = start.AddMonths(1).AddDays(-1);
            var rows = PayrollPreparationSql.Query<SourceRow>(db, $"SELECT e.MANV, e.HOTEN, e.CONTRACT_START, e.CONTRACT_END FROM ({PayrollSql.EligibleEmployees}) e",
                new OracleParameter("p_start", start), new OracleParameter("p_end", end));
            var set = new HashSet<decimal>(manvs);
            return rows.Where(r => set.Contains(r.MANV)).GroupBy(r => r.MANV).ToDictionary(g => g.Key,
                g => PayrollReadinessService.ProfileDate(new PayrollReadinessService.EmployeeRow { CONTRACT_END = g.First().CONTRACT_END }, end));
        }

        private static List<ProfileSpan> LoadProfiles(MyEntities db, string table, string from, string to) =>
            db.Database.SqlQuery<ProfileSpan>($"SELECT MANV, {from} AS START_DATE, {to} AS END_DATE FROM {table} WHERE TRANG_THAI = 'ACTIVE'").ToList();

        private static bool HasEffective(List<ProfileSpan> rows, decimal manv, DateTime at) =>
            rows.Any(p => p.MANV == manv && p.START_DATE <= at && (!p.END_DATE.HasValue || p.END_DATE.Value >= at));

        private static DateTime? LatestEnd(List<ProfileSpan> rows, decimal manv)
        {
            var mine = rows.Where(p => p.MANV == manv).ToList();
            if (mine.Count == 0) return null;
            if (mine.Any(p => !p.END_DATE.HasValue)) return DateTime.MaxValue.Date.AddDays(-1);
            return mine.Max(p => p.END_DATE.Value);
        }

        private static void InsertInsurance(MyEntities db, SourceRow s, DateTime from, bool hasOrigin, string note)
        {
            var p = DecideParticipation(s.LOAIHD, IsForeignNationality(s.TENQT));
            decimal id = db.Database.SqlQuery<decimal>("SELECT SEQ_NV_BAOHIEM_TG.NEXTVAL FROM DUAL").First();
            string extraCols = hasOrigin ? ", DATA_ORIGIN, SOURCE_NOTE" : "";
            string extraVals = hasOrigin ? ", :p8, :p9" : "";
            var args = new List<OracleParameter>
            {
                new OracleParameter("p0", id), new OracleParameter("p1", s.MANV), new OracleParameter("p2", s.VUNG_LUONG.Value),
                new OracleParameter("p3", p.Bhxh), new OracleParameter("p4", p.Bhyt), new OracleParameter("p5", p.Bhtn),
                new OracleParameter("p6", p.Tnld), new OracleParameter("p7", from)
            };
            if (hasOrigin) { args.Add(new OracleParameter("p8", PayrollProfileOrigins.GeneratedFromContract)); args.Add(new OracleParameter("p9", note)); }
            db.Database.ExecuteSqlCommand($@"
                INSERT INTO TB_NHANVIEN_BAOHIEM_THAM_GIA (ID, MANV, VUNG_LUONG, THAM_GIA_BHXH, THAM_GIA_BHYT, THAM_GIA_BHTN,
                    THAM_GIA_TNLD_BNN, HUONG_TY_LE_TNLD_UU_DAI, NGAY_BAT_DAU, TRANG_THAI{extraCols})
                VALUES (:p0, :p1, :p2, :p3, :p4, :p5, :p6, 0, :p7, 'ACTIVE'{extraVals})", args.ToArray());
        }

        private static void InsertUnion(MyEntities db, SourceRow s, DateTime from, bool hasOrigin, string note)
        {
            decimal id = db.Database.SqlQuery<decimal>("SELECT SEQ_NV_CONGDOAN_TG.NEXTVAL FROM DUAL").First();
            string extraCols = hasOrigin ? ", DATA_ORIGIN, SOURCE_NOTE" : "";
            string extraVals = hasOrigin ? ", :p3, :p4" : "";
            var args = new List<OracleParameter> { new OracleParameter("p0", id), new OracleParameter("p1", s.MANV), new OracleParameter("p2", from) };
            if (hasOrigin) { args.Add(new OracleParameter("p3", PayrollProfileOrigins.GeneratedFromContract)); args.Add(new OracleParameter("p4", note)); }
            db.Database.ExecuteSqlCommand($@"
                INSERT INTO TB_NHANVIEN_CONG_DOAN_THAM_GIA (ID, MANV, LA_DOAN_VIEN, NGAY_GIA_NHAP, TRANG_THAI{extraCols})
                VALUES (:p0, :p1, 0, :p2, 'ACTIVE'{extraVals})", args.ToArray());
        }

        private static void InsertTax(MyEntities db, SourceRow s, DateTime from, bool hasOrigin, string note)
        {
            decimal id = db.Database.SqlQuery<decimal>("SELECT SEQ_NV_THUE.NEXTVAL FROM DUAL").First();
            string extraCols = hasOrigin ? ", DATA_ORIGIN, SOURCE_NOTE" : "";
            string extraVals = hasOrigin ? ", :p4, :p5" : "";
            var args = new List<OracleParameter>
            {
                new OracleParameter("p0", id), new OracleParameter("p1", s.MANV),
                new OracleParameter("p2", (object)TaxCodeFromCitizenId(s.CCCD) ?? DBNull.Value), new OracleParameter("p3", from)
            };
            if (hasOrigin) { args.Add(new OracleParameter("p4", PayrollProfileOrigins.GeneratedFromContract)); args.Add(new OracleParameter("p5", note)); }
            db.Database.ExecuteSqlCommand($@"
                INSERT INTO TB_NHANVIEN_THUE (ID, MANV, MA_SO_THUE, IS_CU_TRU, CO_UY_QUYEN_QUYET_TOAN, NGAY_HIEU_LUC, TRANG_THAI{extraCols})
                VALUES (:p0, :p1, :p2, 1, 0, :p3, 'ACTIVE'{extraVals})", args.ToArray());
        }

        private static string TableOf(string profileType)
        {
            switch (profileType)
            {
                case PayrollProfileTypes.Insurance: return "TB_NHANVIEN_BAOHIEM_THAM_GIA";
                case PayrollProfileTypes.Union: return "TB_NHANVIEN_CONG_DOAN_THAM_GIA";
                case PayrollProfileTypes.Tax: return "TB_NHANVIEN_THUE";
                default: throw new ArgumentException("Loại hồ sơ không hợp lệ: " + profileType, nameof(profileType));
            }
        }

        private static bool HasOriginColumns(MyEntities db) =>
            db.Database.SqlQuery<int>(@"SELECT COUNT(*) FROM USER_TAB_COLUMNS WHERE COLUMN_NAME = 'DATA_ORIGIN'
                AND TABLE_NAME IN ('TB_NHANVIEN_BAOHIEM_THAM_GIA','TB_NHANVIEN_CONG_DOAN_THAM_GIA','TB_NHANVIEN_THUE')").Single() == 3;

        private static bool HasCompanyRegionColumn(MyEntities db) =>
            db.Database.SqlQuery<int>("SELECT COUNT(*) FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_CONGTY' AND COLUMN_NAME = 'VUNG_LUONG'").Single() == 1;

        private static void RequireValidPeriod(int period)
        {
            if (!PayrollReadinessService.IsValidPeriod(period))
                throw new BusinessException("INVALID_PERIOD", $"Kỳ {period} không hợp lệ (định dạng yyyyMM).");
        }

        private sealed class SourceRow
        {
            public decimal MANV { get; set; }
            public string HOTEN { get; set; }
            public DateTime CONTRACT_START { get; set; }
            public DateTime? CONTRACT_END { get; set; }
            public string SOHD { get; set; }
            public decimal? LOAIHD { get; set; }
            public string CCCD { get; set; }
            public string TENQT { get; set; }
            public string TENCTY { get; set; }
            public decimal? VUNG_LUONG { get; set; }
        }

        private sealed class ProfileSpan
        {
            public decimal MANV { get; set; }
            public DateTime START_DATE { get; set; }
            public DateTime? END_DATE { get; set; }
        }
    }
}
