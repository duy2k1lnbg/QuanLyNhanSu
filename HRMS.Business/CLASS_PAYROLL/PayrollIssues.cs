using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Bu.CLASS_SYSTEM;

namespace Bu.CLASS_PAYROLL
{
    public enum PayrollIssueScope { Period, Employee }

    /// <summary>Mức độ: chặn cả kỳ, bỏ qua một nhân viên, hoặc chỉ cảnh báo.</summary>
    public enum PayrollIssueSeverity { BlockPeriod, SkipEmployee, Warning }

    /// <summary>
    /// Một vấn đề cụ thể khi tính lương: cái gì sai (Detail), ở đâu (Manv/Ngay/Args)
    /// và cần làm gì (ActionCode/ActionLabel). Dùng chung cho engine, kiểm tra trước và UI.
    /// </summary>
    public sealed class PayrollIssue
    {
        public string Code { get; set; }
        public PayrollIssueScope Scope { get; set; }
        public PayrollIssueSeverity Severity { get; set; }
        public decimal? Manv { get; set; }
        public string HoTen { get; set; }
        public DateTime? Ngay { get; set; }
        /// <summary>Nhóm lỗi hiển thị (tiêu đề ngắn của mã lỗi).</summary>
        public string Title { get; set; }
        /// <summary>Mô tả cụ thể, có số liệu.</summary>
        public string Detail { get; set; }
        /// <summary>Khóa hành động để UI mở đúng nơi xử lý (xem <see cref="PayrollIssueActions"/>).</summary>
        public string ActionCode { get; set; }
        /// <summary>Chữ trên nút / hướng dẫn việc cần làm tiếp theo.</summary>
        public string ActionLabel { get; set; }
        public Dictionary<string, object> Args { get; set; } = new Dictionary<string, object>();

        public PayrollIssue With(string key, object value) { if (value != null) Args[key] = value; return this; }

        public string EmployeeText => Manv.HasValue ? $"NV {Manv.Value:0}" + (string.IsNullOrWhiteSpace(HoTen) ? "" : " - " + HoTen) : "";

        public override string ToString()
        {
            var sb = new StringBuilder();
            if (Manv.HasValue) sb.Append('[').Append(EmployeeText).Append("] ");
            sb.Append(Detail);
            if (!string.IsNullOrWhiteSpace(ActionLabel)) sb.Append(" → ").Append(ActionLabel);
            return sb.ToString();
        }
    }

    /// <summary>Các khóa hành động; Desktop ánh xạ sang form cụ thể.</summary>
    public static class PayrollIssueActions
    {
        public const string OpenAttendancePeriod = "OPEN_BANGCONG";
        public const string OpenAttendanceDetail = "OPEN_BANGCONG_CHITIET";
        public const string PublishAttendance = "PUBLISH_ATTENDANCE";
        public const string OpenContracts = "OPEN_HOPDONG";
        public const string OpenSalaryAdjustment = "OPEN_DIEUCHINHLUONG";
        public const string Recalculate = "RECALCULATE";
        public const string ContactAdmin = "CONTACT_ADMIN";
        /// <summary>Mở FrmPayrollDataEditor với bảng trong Args["TABLE"].</summary>
        public const string OpenData = "OPEN_DATA";
        /// <summary>Mở bước Sinh hồ sơ theo hợp đồng (Args["MANV"] nếu chỉ một người).</summary>
        public const string GenerateProfiles = "GENERATE_PROFILES";
        /// <summary>Mở form Công ty (khai báo vùng lương).</summary>
        public const string OpenCompany = "OPEN_CONGTY";
        /// <summary>Mở Ứng lương của nhân viên (Args["MANV"]).</summary>
        public const string OpenAdvances = "OPEN_UNGLUONG";
    }

    /// <summary>Danh mục mã lỗi và câu chữ chuẩn. Mọi thông báo nêu rõ ai / ngày / giá trị / mở đâu.</summary>
    public static partial class PayrollIssueCatalog
    {
        private static readonly CultureInfo Vi = new CultureInfo("vi-VN");
        private static string D(DateTime d) => d.ToString("dd/MM/yyyy", Vi);
        private static string P(decimal period) => $"{(int)period % 100:00}/{(int)period / 100}";

        // ---- Chặn cả kỳ ----
        public const string P01 = "P01_KY_KHONG_TON_TAI";
        public const string P02 = "P02_KY_CHUA_KHOA";
        public const string P03 = "P03_LUONG_DA_CONG_BO";
        public const string P04 = "P04_THIEU_CHINH_SACH";
        public const string P05 = "P05_TRUNG_CHINH_SACH";
        public const string P06 = "P06_THIEU_VUNG_LUONG";
        public const string P07 = "P07_BAC_THUE_SAI";
        public const string P08 = "P08_CONG_CHUA_CONG_BO";
        public const string P09 = "P09_KHONG_CO_NV_HOP_LE";
        public const string P11 = "P11_DU_LIEU_DOI_KHI_TINH";
        public const string P12 = "P12_CSDL";
        // ---- Theo nhân viên ----
        public const string E01 = "E01_KHONG_HOP_DONG";
        public const string E02 = "E02_LUONG_BANG_0";
        public const string E03 = "E03_HOP_DONG_CHONG_LAN";
        public const string E05 = "E05_KHONG_CO_NGAY_CONG";
        public const string E06 = "E06_NGAY_CHUA_CONG_BO";
        public const string E07 = "E07_NGAY_BAT_THUONG";
        public const string E08 = "E08_CONG_LECH_PHIEN_BAN";
        public const string E09 = "E09_THIEU_HE_SO_OT";
        public const string E10 = "E10_OT_KHONG_KHOP";
        public const string E11 = "E11_THIEU_HO_SO";
        public const string E12 = "E12_TRUNG_HO_SO";
        public const string E13 = "E13_LOI_NPT";
        public const string E99 = "E99_LOI_KHAC";
        // ---- Cảnh báo (vẫn tính lương) ----
        public const string W01 = "W01_NN_CHUA_KHAI_CU_TRU";
        public const string W02 = "W02_THIEU_CCCD";
        public const string W03 = "W03_HO_SO_TU_DONG";
        public const string W05 = "W05_OT_VUOT_GIOI_HAN";
        public const string W06 = "W06_THUC_LINH_AM";

        private static PayrollIssue Period(string code, string title, string detail, string action, string label) =>
            new PayrollIssue { Code = code, Scope = PayrollIssueScope.Period, Severity = PayrollIssueSeverity.BlockPeriod, Title = title, Detail = detail, ActionCode = action, ActionLabel = label };

        private static PayrollIssue Employee(string code, string title, string detail, string action, string label) =>
            new PayrollIssue { Code = code, Scope = PayrollIssueScope.Employee, Severity = PayrollIssueSeverity.SkipEmployee, Title = title, Detail = detail, ActionCode = action, ActionLabel = label };

        private static PayrollIssue Warning(string code, string title, string detail, string action, string label) =>
            new PayrollIssue { Code = code, Scope = PayrollIssueScope.Employee, Severity = PayrollIssueSeverity.Warning, Title = title, Detail = detail, ActionCode = action, ActionLabel = label };

        public static PayrollIssue PeriodMissing(decimal period) =>
            Period(P01, "Chưa có kỳ công", $"Chưa có kỳ công {P(period)} trong hệ thống.",
                PayrollIssueActions.OpenAttendancePeriod, $"Mở Bảng công → Thêm kỳ {P(period)}").With("PERIOD", period);

        public static PayrollIssue PeriodNotLocked(decimal period, int unpublishedDays, int anomalyDays)
        {
            string pre = unpublishedDays + anomalyDays == 0
                ? "Dữ liệu công đã sẵn sàng để khóa."
                : $"Trước khi khóa cần xử lý: {unpublishedDays} ngày chưa công bố, {anomalyDays} ngày bất thường.";
            return Period(P02, "Kỳ công chưa khóa sổ", $"Kỳ {P(period)} chưa khóa sổ bảng công (tính lương chỉ chạy trên kỳ đã khóa). {pre}",
                PayrollIssueActions.OpenAttendancePeriod, $"Mở Bảng công → chọn kỳ {P(period)} → Khóa sổ").With("PERIOD", period);
        }

        public static PayrollIssue PayrollPublished(decimal period) =>
            Period(P03, "Lương đã công bố", $"Lương kỳ {P(period)} đã công bố và khóa bất biến; không thể tính lại.",
                PayrollIssueActions.OpenSalaryAdjustment, "Lập điều chỉnh lương vào kỳ sau (Điều chỉnh lương)").With("PERIOD", period);

        public static PayrollIssue PolicyMissing(string policyType, DateTime date) =>
            Period(P04, "Thiếu chính sách hiệu lực", $"Không có {PolicyName(policyType)} hiệu lực ngày {D(date)}.",
                PayrollIssueActions.OpenData, $"Mở {PolicyName(policyType)} → gia hạn hoặc thêm bản hiệu lực đến {D(date)}")
                .With("TABLE", PolicyTable(policyType));

        public static PayrollIssue PolicyAmbiguous(string policyType, DateTime date, int count) =>
            Period(P05, "Chính sách trùng hiệu lực", $"Có {count} {PolicyName(policyType)} cùng hiệu lực ngày {D(date)}; hệ thống không biết dùng bản nào.",
                PayrollIssueActions.OpenData, $"Mở {PolicyName(policyType)} → đặt ngày hết hiệu lực cho bản cũ để chỉ còn 1 bản")
                .With("TABLE", PolicyTable(policyType));

        public static PayrollIssue RegionsIncomplete(decimal policyId, int found, IEnumerable<int> missing) =>
            Period(P06, "Thiếu lương tối thiểu vùng", $"Chính sách BHXH (ID {policyId:0}) mới khai báo {found}/4 vùng lương; thiếu vùng {string.Join(", ", missing)}.",
                PayrollIssueActions.OpenData, "Mở Mức lương tối thiểu vùng → bổ sung vùng còn thiếu")
                .With("TABLE", "TB_CHINH_SACH_BHXH_VUNG").With("POLICY_ID", policyId);

        public static PayrollIssue TaxBracketCount(decimal policyId, int found) =>
            Period(P07, "Biểu thuế không hợp lệ", $"Chính sách thuế (ID {policyId:0}) có {found} bậc thuế tháng; cần đúng 5 bậc.",
                PayrollIssueActions.OpenData, "Mở Bậc thuế TNCN → bổ sung/xóa bậc cho đủ 5 bậc")
                .With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId);

        public static PayrollIssue TaxBracketGap(decimal policyId, decimal bac, decimal? canTren, decimal nextBac, decimal nextCanDuoi) =>
            Period(P07, "Biểu thuế không hợp lệ",
                $"Chính sách thuế (ID {policyId:0}): bậc {bac:0} kết thúc {(canTren.HasValue ? canTren.Value.ToString("N0", Vi) : "(trống)")} nhưng bậc {nextBac:0} bắt đầu {nextCanDuoi.ToString("N0", Vi)}; các bậc phải nối liền.",
                PayrollIssueActions.OpenData, $"Mở Bậc thuế TNCN → sửa cận trên bậc {bac:0} = cận dưới bậc {nextBac:0}")
                .With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId);

        public static PayrollIssue UnpublishedDays(decimal period, decimal days, bool periodLocked) =>
            Period(P08, "Còn ngày công chưa công bố",
                $"Kỳ {P(period)} còn {days:0} ngày công chưa công bố." + (periodLocked ? " Kỳ đang khóa nên không công bố được." : ""),
                PayrollIssueActions.PublishAttendance,
                periodLocked ? $"Mở Bảng công → Mở khóa kỳ {P(period)} → Công bố lại công → Khóa sổ lại" : "Công bố lại công")
                .With("PERIOD", period);

        public static PayrollIssue NoEligibleEmployees(decimal period) =>
            Period(P09, "Không có nhân viên hợp lệ", $"Không có nhân viên nào có hợp đồng lao động hiệu lực trong kỳ {P(period)}.",
                PayrollIssueActions.OpenContracts, "Mở Hợp đồng lao động → kiểm tra ngày hiệu lực hợp đồng");

        public static PayrollIssue ChangedDuringCalculation(string what) =>
            Period(P11, "Dữ liệu thay đổi trong lúc tính", $"{what} đã thay đổi trong lúc tính lương. Chưa ghi bảng lương nào; bảng lương cũ được giữ nguyên.",
                PayrollIssueActions.Recalculate, "Bấm Tính lương lại");

        public static PayrollIssue Database(string detail) =>
            Period(P12, "Lỗi cơ sở dữ liệu", detail, PayrollIssueActions.ContactAdmin, "Gửi chi tiết lỗi cho quản trị viên/DBA");

        // ---- Theo nhân viên ----
        public static PayrollIssue ContractOverlap(string sohd1, DateTime? end1, string sohd2, DateTime start2) =>
            Employee(E03, "Hợp đồng chồng lấn",
                $"Hợp đồng {sohd1} ({(end1.HasValue ? "đến " + D(end1.Value) : "không thời hạn")}) trùng thời gian với hợp đồng {sohd2} (từ {D(start2)}).",
                PayrollIssueActions.OpenContracts,
                $"Mở Hợp đồng lao động → đặt ngày kết thúc {sohd1} là {D(start2.AddDays(-1))}")
                .With("SOHD", sohd1);

        public static PayrollIssue NoContract(decimal period) =>
            Employee(E01, "Không có hợp đồng hiệu lực", $"Không có hợp đồng lao động hiệu lực trong kỳ {P(period)}; không tính lương và xóa phiếu tính trước (nếu có).",
                PayrollIssueActions.OpenContracts, "Mở Hợp đồng lao động → gia hạn hoặc thêm hợp đồng");

        public static PayrollIssue MissingProfile(string profileType, DateTime date) =>
            Employee(E11, "Thiếu hồ sơ " + ProfileName(profileType), $"Chưa có hồ sơ {ProfileName(profileType)} hiệu lực ngày {D(date)}.",
                PayrollIssueActions.GenerateProfiles, "Bấm Sinh hồ sơ theo hợp đồng (hoặc mở hồ sơ để khai báo)")
                .With("TABLE", ProfileTable(profileType)).With("PROFILE_TYPE", profileType).With("NGAY", date);

        public static PayrollIssue DuplicateProfile(string profileType, DateTime date, IEnumerable<decimal> ids) =>
            Employee(E12, "Trùng hồ sơ " + ProfileName(profileType),
                $"Có {ids.Count()} hồ sơ {ProfileName(profileType)} cùng hiệu lực ngày {D(date)} (ID {string.Join(", ", ids.Select(i => i.ToString("0")))}).",
                PayrollIssueActions.OpenData, "Mở hồ sơ → đặt ngày kết thúc cho bản cũ để chỉ còn 1 bản")
                .With("TABLE", ProfileTable(profileType)).With("PROFILE_TYPE", profileType).With("NGAY", date);

        public static PayrollIssue NegativeNetPay(decimal netPay, decimal advances) =>
            Warning(W06, "Thực lĩnh âm", $"Thực lĩnh {netPay.ToString("N0", Vi)} đ (tạm ứng {advances.ToString("N0", Vi)} đ).",
                PayrollIssueActions.OpenAdvances, "Mở Ứng lương để đối chiếu khoản tạm ứng");

        public static PayrollIssue OtOverLimit(decimal hoursMonth, decimal hoursYtd, string status) =>
            Warning(W05, "Tăng ca vượt giới hạn", $"Tăng ca {hoursMonth:0.##} giờ trong tháng, lũy kế năm {hoursYtd:0.##} giờ (trạng thái {status}).",
                PayrollIssueActions.OpenData, "Mở Đơn tăng ca để đối chiếu").With("TABLE", "TB_YEUCAU_TANGCA");

        public static string ProfileName(string profileType) =>
            profileType == PayrollProfileTypes.Insurance ? "bảo hiểm" : profileType == PayrollProfileTypes.Union ? "công đoàn" : profileType == PayrollProfileTypes.Tax ? "thuế" : profileType;

        public static string ProfileTable(string profileType) =>
            profileType == PayrollProfileTypes.Insurance ? "TB_NHANVIEN_BAOHIEM_THAM_GIA" : profileType == PayrollProfileTypes.Union ? "TB_NHANVIEN_CONG_DOAN_THAM_GIA" : "TB_NHANVIEN_THUE";

        public static PayrollIssue ZeroSalary() =>
            Employee(E02, "Thiếu mức lương", "Hợp đồng hiệu lực không có lương thỏa thuận và không có mức lương hiệu lực trong kỳ.",
                PayrollIssueActions.OpenContracts, "Mở Hợp đồng lao động → nhập lương thỏa thuận (hoặc Nâng lương)");

        public static PayrollIssue NoAttendanceDays(decimal period) =>
            Employee(E05, "Chưa có ngày công", $"Không có dòng công nào trong kỳ {P(period)} (chưa phân ca / chưa phát sinh bảng công).",
                PayrollIssueActions.OpenData, "Mở Phân ca / ngày nghỉ → phân ca cho nhân viên rồi công bố lại công")
                .With("TABLE", "TB_LICH_LAMVIEC");

        public static PayrollIssue UnpublishedEmployeeDays(IList<DateTime> days) =>
            Employee(E06, "Ngày công chưa công bố", $"{days.Count} ngày chưa công bố: {DayList(days)}.",
                PayrollIssueActions.PublishAttendance, "Công bố lại công (nếu kỳ đang khóa: mở khóa → công bố → khóa lại)")
                .With("NGAY", days.FirstOrDefault());

        public static PayrollIssue AnomalyDays(IList<AnomalyDay> days)
        {
            var first = days.First();
            string list = string.Join("; ", days.Take(5).Select(d => $"{D(d.Ngay)}: {d.MoTa}")) + (days.Count > 5 ? $"; … (+{days.Count - 5} ngày)" : "");
            var issue = Employee(E07, "Ngày công bất thường chưa xử lý", $"{days.Count} ngày chưa đủ điều kiện chốt – {list}.",
                PayrollIssueActions.OpenData, $"Mở {first.ActionTitle} ngày {D(first.Ngay)} để xác minh/lập đơn, rồi công bố lại công")
                .With("TABLE", first.ActionTable);
            issue.Ngay = first.Ngay;
            return issue;
        }

        public static PayrollIssue StaleDays(IList<DateTime> days) =>
            Employee(E08, "Công thay đổi sau khi công bố", $"{days.Count} ngày có dữ liệu nguồn thay đổi sau lần công bố gần nhất: {DayList(days)}.",
                PayrollIssueActions.PublishAttendance, "Công bố lại công cho kỳ này")
                .With("NGAY", days.FirstOrDefault());

        public static PayrollIssue MissingOtRule(DateTime start, string loaiNgay, bool night, int matches) =>
            Employee(E09, "Thiếu hệ số tăng ca",
                $"Ngày {D(start)} có giờ tăng ca loại '{loaiNgay}'{(night ? " – ban đêm" : "")} nhưng " +
                (matches == 0 ? "chưa có hệ số tăng ca hiệu lực" : $"có {matches} hệ số trùng hiệu lực") + ".",
                PayrollIssueActions.OpenData, $"Mở Hệ số trả lương tăng ca → khai báo đúng 1 hệ số cho loại '{loaiNgay}'{(night ? " ban đêm" : "")}")
                .With("TABLE", "TB_HESO_TANGCA").With("NGAY", start);

        public static PayrollIssue OtMismatch(decimal computedHours, decimal publishedHours) =>
            Employee(E10, "Giờ tăng ca không khớp",
                $"Giờ tăng ca theo phân đoạn là {computedHours:0.##} giờ nhưng bảng công đã công bố ghi {publishedHours:0.##} giờ.",
                PayrollIssueActions.PublishAttendance, "Công bố lại công cho kỳ này");

        public static PayrollIssue DependentsUnreadable(string detail) =>
            Employee(E13, "Không đọc được người phụ thuộc", "Không đọc được dữ liệu người phụ thuộc: " + detail,
                PayrollIssueActions.OpenData, "Mở Đăng ký giảm trừ NPT → kiểm tra tháng bắt đầu/kết thúc")
                .With("TABLE", "TB_DANG_KY_GIAM_TRU_NPT");

        public static PayrollIssue Unexpected(string friendlyMessage) =>
            Employee(E99, "Lỗi khác", friendlyMessage, PayrollIssueActions.ContactAdmin, "Gửi chi tiết lỗi cho quản trị viên");

        public sealed class AnomalyDay
        {
            public DateTime Ngay { get; set; }
            public string MoTa { get; set; }
            public string ActionTable { get; set; }
            public string ActionTitle { get; set; }
        }

        private static string DayList(IList<DateTime> days) =>
            string.Join(", ", days.Take(8).Select(d => d.ToString("dd/MM", Vi))) + (days.Count > 8 ? $" … (+{days.Count - 8})" : "");

        public static string PolicyName(string type)
        {
            string t = (type ?? "").ToUpperInvariant();
            if (t.StartsWith("SALARY")) return "chính sách lương";
            if (t.StartsWith("INSURANCE_REGION")) return "lương tối thiểu vùng " + t.Substring("INSURANCE_REGION_".Length);
            if (t.StartsWith("INSURANCE")) return "chính sách BHXH";
            if (t.StartsWith("UNION")) return "chính sách công đoàn";
            if (t.StartsWith("TAX")) return "chính sách giảm trừ thuế TNCN" + (t.Length > 4 ? " năm " + t.Substring(4) : "");
            return "chính sách " + type;
        }

        public static string PolicyTable(string type)
        {
            string t = (type ?? "").ToUpperInvariant();
            if (t.StartsWith("SALARY")) return "TB_CHINH_SACH_LUONG";
            if (t.StartsWith("INSURANCE_REGION")) return "TB_CHINH_SACH_BHXH_VUNG";
            if (t.StartsWith("INSURANCE")) return "TB_CHINH_SACH_BHXH";
            if (t.StartsWith("UNION")) return "TB_CHINH_SACH_CONG_DOAN";
            if (t.StartsWith("TAX")) return "TB_THUE_TNCN_CHINH_SACH";
            return "TB_CHINH_SACH_LUONG";
        }

        /// <summary>Chuyển một lỗi bất kỳ thành vấn đề cấp kỳ (dùng khi lỗi xảy ra trước khi tính từng người).</summary>
        public static PayrollIssue FromPolicyException(Exception error)
        {
            switch (error)
            {
                case PayrollIssueException issueError: return issueError.Issue;
                case PolicyNotFoundException nf: return PolicyMissing(nf.PolicyType, nf.EffectiveDate);
                case AmbiguousPolicyException am: return PolicyAmbiguous(am.PolicyType, am.EffectiveDate, am.MatchCount);
                default: return null;
            }
        }
    }

    /// <summary>Lỗi nghiệp vụ mang theo một <see cref="PayrollIssue"/> cụ thể.</summary>
    public class PayrollIssueException : BusinessException
    {
        public PayrollIssue Issue { get; }
        public PayrollIssueException(PayrollIssue issue, Exception inner = null)
            : base(issue?.Code ?? "PAYROLL_ISSUE", issue?.ToString() ?? "Lỗi tính lương.", null, inner)
        {
            Issue = issue ?? throw new ArgumentNullException(nameof(issue));
        }
    }

    /// <summary>
    /// Tính lương bị dừng. Chứa toàn bộ danh sách vấn đề (cấp kỳ hoặc từng nhân viên) để UI liệt kê
    /// và dẫn người dùng tới đúng nơi xử lý.
    /// </summary>
    public class PayrollBlockedException : BusinessException
    {
        public decimal Period { get; }
        public int TotalEmployees { get; }
        public int CalculatedEmployees { get; }
        public IReadOnlyList<PayrollIssue> Issues { get; }

        public PayrollBlockedException(decimal period, IEnumerable<PayrollIssue> issues, int totalEmployees = 0, int calculatedEmployees = 0, Exception inner = null)
            : this(period, (issues ?? Enumerable.Empty<PayrollIssue>()).ToList(), totalEmployees, calculatedEmployees, inner) { }

        private PayrollBlockedException(decimal period, List<PayrollIssue> issues, int total, int calculated, Exception inner)
            : base("PAYROLL_BLOCKED", BuildMessage(period, issues, total), null, inner)
        {
            Period = period; Issues = issues; TotalEmployees = total; CalculatedEmployees = calculated;
        }

        public static PayrollBlockedException Single(decimal period, PayrollIssue issue, Exception inner = null) =>
            new PayrollBlockedException(period, new[] { issue }, 0, 0, inner);

        public int EmployeeCount => Issues.Where(i => i.Manv.HasValue).Select(i => i.Manv.Value).Distinct().Count();

        /// <summary>Nội dung văn bản (dùng cho Web/API, log và khi UI không có form riêng): gộp theo mã lỗi.</summary>
        public static string BuildMessage(decimal period, IList<PayrollIssue> issues, int total)
        {
            var sb = new StringBuilder();
            string p = $"{(int)period % 100:00}/{(int)period / 100}";
            var periodIssues = issues.Where(i => i.Scope == PayrollIssueScope.Period).ToList();
            var employeeIssues = issues.Where(i => i.Scope == PayrollIssueScope.Employee).ToList();
            if (periodIssues.Count > 0)
                sb.AppendLine($"Chưa tính được lương kỳ {p}. Chưa ghi bảng lương nào.");
            else
                sb.AppendLine($"Chưa tính được lương kỳ {p}: {employeeIssues.Select(i => i.Manv).Distinct().Count()}/{total} nhân viên còn thiếu dữ liệu.");
            sb.AppendLine();
            sb.AppendLine("CẦN LÀM TIẾP:");
            int n = 1;
            foreach (var i in periodIssues)
                sb.AppendLine($"{n++}. {i.Detail}\n   → {i.ActionLabel}");
            foreach (var g in employeeIssues.GroupBy(i => i.Code).OrderByDescending(g => g.Count()))
            {
                var first = g.First();
                var names = g.Take(5).Select(i => i.EmployeeText).ToList();
                sb.AppendLine($"{n++}. {first.Title}: {g.Count()} nhân viên ({string.Join("; ", names)}{(g.Count() > 5 ? "; …" : "")})");
                sb.AppendLine($"   Ví dụ: {first.Detail}");
                sb.AppendLine($"   → {first.ActionLabel}");
            }
            return sb.ToString().TrimEnd();
        }
    }
}
