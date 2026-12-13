using System;
using System.Collections.Generic;
using System.Linq;

namespace Bu.CLASS_PAYROLL
{
    public enum PayrollPreparationTarget { Period, Contracts, Policies, Insurance, Union, Tax, Attendance, PublishAttendance, Occurrences, Database }

    public sealed class PayrollPreparationStep
    {
        public string Title { get; set; }
        public string Status { get; set; }
        public string Guidance { get; set; }
        public bool Blocking { get; set; }
        public PayrollPreparationTarget Target { get; set; }
        public List<PayrollPreparationIssue> Issues { get; set; } = new List<PayrollPreparationIssue>();
    }

    public sealed class PayrollPreparationIssue
    {
        public decimal EmployeeId { get; set; }
        public string EmployeeName { get; set; }
        public DateTime? Day { get; set; }
        public string Reason { get; set; }
        public string ActionTable { get; set; }
        /// <summary>Mã lỗi trong <see cref="PayrollIssueCatalog"/> (ví dụ E07_NGAY_BAT_THUONG); dùng để gộp nhóm trên UI.</summary>
        public string Code { get; set; }
        /// <summary>Chặn cả kỳ / bỏ qua NV / chỉ cảnh báo. Luôn được gán khi Inspect trả về.</summary>
        public PayrollIssueSeverity Severity { get; set; } = PayrollIssueSeverity.SkipEmployee;
    }

    public sealed class PayrollReadinessReport
    {
        public int Period { get; set; }
        public DateTime CheckedAt { get; set; }
        /// <summary>Null = kiểm tra cả kỳ; có giá trị = chỉ kiểm tra lại các NV này (Inspect(period, manvs)).</summary>
        public IReadOnlyCollection<decimal> OnlyEmployees { get; set; }
        public List<PayrollPreparationStep> Steps { get; set; } = new List<PayrollPreparationStep>();
        public PayrollReadinessSummary Summary { get; set; } = new PayrollReadinessSummary();
        public bool CanCalculate => Steps.Count > 0 && !Steps.Any(s => s.Blocking);
    }

    /// <summary>
    /// Màn hình kiểm tra trước khi tính lương (Phần 3):
    /// gọi đúng <see cref="PayrollDataLoader"/> và <see cref="PayrollValidator"/> dùng chung với <see cref="PayrollEngine"/>,
    /// chỉ chịu trách nhiệm gom vấn đề vào 10 bước để hiển thị trên UI.
    /// </summary>
    public sealed class PayrollReadinessService
    {
        public sealed class EmployeeRow { public decimal MANV { get; set; } public string HOTEN { get; set; } public decimal? BASE_SALARY { get; set; } public DateTime CONTRACT_START { get; set; } public DateTime? CONTRACT_END { get; set; } }
        public sealed class ProfileRow { public decimal MANV { get; set; } public DateTime START_DATE { get; set; } public DateTime? END_DATE { get; set; } }
        public sealed class TaxProfileRow { public decimal ID { get; set; } public decimal MANV { get; set; } public string MA_SO_THUE { get; set; } public string LOAI_DINH_DANH { get; set; } public string SO_HO_CHIEU { get; set; } public decimal IS_CU_TRU { get; set; } public string CAN_CU_CU_TRU { get; set; } public decimal CO_UY_QUYEN_QUYET_TOAN { get; set; } public string TRANG_THAI_HO_SO { get; set; } public DateTime NGAY_HIEU_LUC { get; set; } public DateTime? NGAY_HET_HIEU_LUC { get; set; } }
        public sealed class DependentRow { public decimal ID { get; set; } public decimal MANV { get; set; } public string HO_TEN { get; set; } public string MOI_QUAN_HE { get; set; } public string CCCD { get; set; } public string MA_SO_THUE_NPT { get; set; } public DateTime? NGAY_SINH { get; set; } public string LOAI_GIAY_TO { get; set; } public string SO_GIAY_TO { get; set; } public string MA_DINH_DANH_CA_NHAN { get; set; } public string CAN_CU_GIAM_TRU { get; set; } public string TRANG_THAI_DANG_KY { get; set; } public string TINH_TRANG_HO_SO_CHUNG_MINH { get; set; } public decimal THANG_BAT_DAU_GIAM_TRU { get; set; } public decimal? THANG_KET_THUC_GIAM_TRU { get; set; } }
        public sealed class DependentRegistrationRow { public decimal ID { get; set; } public decimal ID_NPT { get; set; } public decimal MANV { get; set; } public decimal THANG_BAT_DAU { get; set; } public decimal? THANG_KET_THUC { get; set; } public string TRANG_THAI { get; set; } }

        public const string TaxReviewWarningCode = PayrollIssueCatalog.W09;

        public static string NormalizeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            var normalized = name.Normalize(System.Text.NormalizationForm.FormD);
            var sb = new System.Text.StringBuilder();
            foreach (var c in normalized)
            {
                var uc = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (uc != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(c);
            }
            return System.Text.RegularExpressions.Regex.Replace(
                sb.ToString().Normalize(System.Text.NormalizationForm.FormC).ToUpperInvariant().Trim(),
                @"\s+", " ");
        }

        public static string AttendanceAction(string code) =>
            code == "VANG_CHUA_XAC_NHAN" ? "TB_YEUCAU_NGHIPHEP" :
            code == "THIEU_GIO_VAO" || code == "THIEU_GIO_RA" ? "TB_YEUCAU_DIEUCHINHCONG" :
            code == "OT_CHUA_DUYET" || code == "OT_VUOT_GIAY_DUYET" ? "TB_YEUCAU_TANGCA" :
            code == "CHAM_NGOAI_LICH" || code == "THIEU_CAU_HINH" ? "TB_LICH_LAMVIEC" : "TB_CHAMCONG_BATTHUONG";

        public static string AttendanceAdvice(string code) =>
            code == "VANG_CHUA_XAC_NHAN" ? "Đối chiếu vắng mặt: lập đơn nghỉ đúng loại hưởng công; nếu quên quẹt thẻ thì lập Điều chỉnh giờ công có căn cứ." :
            code == "THIEU_GIO_VAO" || code == "THIEU_GIO_RA" ? "Bổ sung giờ vào/ra thực tế bằng đơn Điều chỉnh giờ công rồi phê duyệt." :
            code == "OT_CHUA_DUYET" || code == "OT_VUOT_GIAY_DUYET" ? "Đối chiếu khoảng tăng ca, lập/sửa đơn và phê duyệt đúng giờ. Nếu không phải tăng ca, xác minh Không tính tại Xác minh bất thường." :
            code == "CHAM_NGOAI_LICH" ? "Đối chiếu phân ca/ngày nghỉ. Sửa lịch nếu đã làm việc thực tế; nếu không tính công, xác minh tại Xác minh bất thường." :
            code == "THIEU_CAU_HINH" ? "Bổ sung lịch làm việc, ca đã công bố và quy định tính công; kiểm tra Phiên bản ca / Khung giờ." :
            "Đối chiếu nguồn công và nội dung bất thường trước khi công bố lại.";

        public static bool IsValidPeriod(int p) => p / 100 >= 2000 && p / 100 <= 2100 && p % 100 >= 1 && p % 100 <= 12;
        public static DateTime ProfileDate(EmployeeRow e, DateTime end) => e.CONTRACT_END.HasValue && e.CONTRACT_END.Value < end ? e.CONTRACT_END.Value : end;
        public static bool ContractsOverlap(DateTime a, DateTime? b, DateTime c, DateTime? d) => a <= (d ?? DateTime.MaxValue) && c <= (b ?? DateTime.MaxValue);
        public static int EffectiveProfileCount(IEnumerable<ProfileRow> rows, decimal manv, DateTime date) =>
            rows.Count(p => p.MANV == manv && p.START_DATE <= date && (!p.END_DATE.HasValue || p.END_DATE >= date));

        public static bool ValidMonthlyBrackets(IList<TaxBracketDto> rows)
        {
            if (rows == null || rows.Count != 5 || rows[0].CAN_DUOI != 0 || rows[4].CAN_TREN.HasValue) return false;
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].BAC_THUE != i + 1 || rows[i].THUE_SUAT < 0 || rows[i].THUE_SUAT > 1 ||
                    (i < 4 && (!rows[i].CAN_TREN.HasValue || rows[i].CAN_TREN <= rows[i].CAN_DUOI || rows[i].CAN_TREN != rows[i + 1].CAN_DUOI)))
                    return false;
            return true;
        }

        public PayrollReadinessReport Inspect(int period) => Inspect(period, null);

        public PayrollReadinessReport Inspect(int period, IReadOnlyCollection<decimal> onlyEmployees)
        {
            try
            {
                var loader = new PayrollDataLoader();
                var data = loader.Load(period, onlyEmployees);
                return BuildReport(data, PayrollValidator.Validate(data));
            }
            catch (Exception error)
            {
                var report = new PayrollReadinessReport { Period = period, CheckedAt = DateTime.Now, OnlyEmployees = onlyEmployees };
                var reference = "PAYCHECK-" + Guid.NewGuid().ToString("N").Substring(0, 10);
                System.Diagnostics.Trace.TraceError("[{0}] Payroll readiness: {1}", reference, error);
                Add(report, "Không đọc đủ dữ liệu kiểm tra", PayrollPreparationTarget.Database, true,
                    "Kiểm tra kết nối/schema và quyền truy cập Oracle. Không thể kết luận đủ điều kiện khi truy vấn lỗi. Mã đối chiếu: " + reference);
                report.Summary.BlockingIssues = 1;
                return report;
            }
        }

        /// <summary>Hàm thuần chuyển kết quả <see cref="PayrollValidator.Validate"/> sang báo cáo 10 bước (dễ test đối chiếu không cần DB).</summary>
        public static PayrollReadinessReport BuildReport(PayrollPeriodData data, PayrollValidationResult validation)
        {
            var h = data.Header;
            var report = new PayrollReadinessReport
            {
                Period = h.Period,
                CheckedAt = DateTime.Now,
                OnlyEmployees = data.OnlyEmployees
            };

            if (!IsValidPeriod(h.Period))
            {
                Add(report, "Kỳ công", PayrollPreparationTarget.Period, true, "Chọn tháng và năm hợp lệ.",
                    validation.PeriodIssues.Select(ToPrepIssue).ToList());
                report.Summary.BlockingIssues = validation.PeriodIssues.Count;
                return report;
            }

            var periodStepIssues = validation.PeriodIssues
                .Where(i => i.Code == PayrollIssueCatalog.P01 || i.Code == PayrollIssueCatalog.P02 || i.Code == PayrollIssueCatalog.P03)
                .ToList();
            string periodGuidance = !h.Exists ? "Mở Bảng công, thêm kỳ " + h.Period + "." :
                (h.IsFrozen || h.PublishedSlipCount > 0) ? "Lương đã công bố và khóa bất biến. Không được tính toán lại." :
                !h.IsLocked ? "Bảng công chưa khóa sổ. Cần mở Bảng công và khóa kỳ công trước khi tính lương." :
                "Bảng công đã khóa sổ. Sẵn sàng tính lương.";
            Add(report, "1. Kỳ công", PayrollPreparationTarget.Period, periodStepIssues.Count > 0, periodGuidance,
                periodStepIssues.Select(ToPrepIssue).ToList());

            var policyStepIssues = validation.PeriodIssues
                .Where(i => (i.Code == PayrollIssueCatalog.P04 || i.Code == PayrollIssueCatalog.P05 || i.Code == PayrollIssueCatalog.P06 || i.Code == PayrollIssueCatalog.P07)
                         && !IsOtStartPolicyIssue(i))
                .ToList();
            Add(report, "2. Chính sách áp dụng cuối kỳ", PayrollPreparationTarget.Policies, policyStepIssues.Count > 0,
                "Quản lý chính sách lương, BHXH/vùng, công đoàn, giảm trừ và bậc thuế. Dùng phiên bản đúng ngày hiệu lực; không thay thế số liệu lịch sử.",
                policyStepIssues.Select(ToPrepIssue).ToList());

            if (!h.Exists)
            {
                PopulateSummary(report, data, validation);
                return report;
            }

            var allEmpIssues = validation.AllEmployeeIssues.ToList();
            var allWarnings = validation.Warnings.ToList();

            // 3. Hợp đồng và mức lương
            var contractPeriodIssues = validation.PeriodIssues.Where(i => i.Code == PayrollIssueCatalog.P09).ToList();
            var contractIssues = contractPeriodIssues
                .Concat(allEmpIssues.Where(i => i.Code == PayrollIssueCatalog.E01 || i.Code == PayrollIssueCatalog.E02 || i.Code == PayrollIssueCatalog.E03))
                .Select(ToPrepIssue).ToList();
            Add(report, "3. Hợp đồng và mức lương", PayrollPreparationTarget.Contracts, contractPeriodIssues.Count > 0,
                data.Employees.Count == 0
                    ? "Chưa có nhân viên có hợp đồng trong kỳ. Mở Hợp đồng lao động để khai báo."
                    : $"{data.Employees.Count} nhân viên có hợp đồng trong kỳ. Nhân viên không có hợp đồng không được tự thêm vào bảng lương.",
                contractIssues);

            // 4. Hồ sơ bảo hiểm
            var insIssues = FilterProfileIssues(allEmpIssues, allWarnings, PayrollProfileTypes.Insurance);
            Add(report, "4. Hồ sơ bảo hiểm", PayrollPreparationTarget.Insurance, false,
                $"{insIssues.Count} mục cần bổ sung/xác nhận hồ sơ bảo hiểm. Khai báo rõ Có/Không; không suy đoán tình trạng tham gia.",
                insIssues);

            // 5. Hồ sơ công đoàn
            var unionIssues = FilterProfileIssues(allEmpIssues, allWarnings, PayrollProfileTypes.Union);
            Add(report, "5. Hồ sơ công đoàn", PayrollPreparationTarget.Union, false,
                $"{unionIssues.Count} mục cần bổ sung/xác nhận hồ sơ công đoàn.",
                unionIssues);

            // 6. Hồ sơ thuế và người phụ thuộc
            var taxIssues = FilterProfileIssues(allEmpIssues, allWarnings, PayrollProfileTypes.Tax)
                .Concat(allEmpIssues.Where(i => i.Code == PayrollIssueCatalog.E13).Select(ToPrepIssue))
                .Concat(allWarnings.Where(i => i.Code == PayrollIssueCatalog.W01 || i.Code == PayrollIssueCatalog.W02 || i.Code == PayrollIssueCatalog.W09).Select(ToPrepIssue))
                .ToList();
            int totalDeps = data.Employees.Sum(e => e.ActiveDependents.Count);
            Add(report, "6. Hồ sơ thuế và người phụ thuộc", PayrollPreparationTarget.Tax, false,
                taxIssues.Count == 0
                    ? $"Đã kiểm tra. {data.Employees.Count} nhân viên có {totalDeps} người phụ thuộc áp dụng giảm trừ gia cảnh."
                    : $"{taxIssues.Count} mục cần bổ sung/xác minh hồ sơ thuế và người phụ thuộc.",
                taxIssues);

            // 7. Xử lý công và đơn yêu cầu (E05, E07)
            var attIssues = allEmpIssues
                .Where(i => i.Code == PayrollIssueCatalog.E05 || i.Code == PayrollIssueCatalog.E07)
                .Select(ToPrepIssue).ToList();
            Add(report, "7. Xử lý công và đơn yêu cầu", PayrollPreparationTarget.Attendance, false,
                $"{attIssues.Count} mục cần xử lý. Chọn nhân viên/ngày rồi cập nhật công, phân ca hoặc lập và phê duyệt đơn có căn cứ.",
                attIssues);

            // 8. Công bố bảng công (P08, E06, E08)
            var pubPeriodIssues = validation.PeriodIssues.Where(i => i.Code == PayrollIssueCatalog.P08).ToList();
            var pubIssues = pubPeriodIssues
                .Concat(allEmpIssues.Where(i => i.Code == PayrollIssueCatalog.E06 || i.Code == PayrollIssueCatalog.E08))
                .Select(ToPrepIssue).ToList();
            Add(report, "8. Công bố bảng công", PayrollPreparationTarget.PublishAttendance, pubPeriodIssues.Count > 0,
                $"{pubIssues.Count} mục cần công bố lại. Công bố đọc nguồn đã xác nhận; không tự duyệt đơn hoặc xóa bất thường.",
                pubIssues);

            // 9. Đơn giá và hệ số tăng ca (E09, E10 + P04/P05 đầu kỳ cho OT)
            var otPeriodIssues = validation.PeriodIssues.Where(IsOtStartPolicyIssue).ToList();
            var otIssues = otPeriodIssues
                .Concat(allEmpIssues.Where(i => i.Code == PayrollIssueCatalog.E09 || i.Code == PayrollIssueCatalog.E10))
                .Select(ToPrepIssue).ToList();
            Add(report, "9. Đơn giá và hệ số tăng ca", PayrollPreparationTarget.Policies, otPeriodIssues.Count > 0,
                "Mở nơi xử lý, chọn Hệ số trả lương tăng ca. Mỗi phân đoạn công bố phải có đúng một quy định trả lương hiệu lực.",
                otIssues);

            // 10. Phụ cấp, phát sinh và tạm ứng
            Add(report, "10. Phụ cấp, phát sinh và tạm ứng", PayrollPreparationTarget.Occurrences, false,
                "Rà soát thu nhập/khấu trừ đúng kỳ. Khoản nháp chưa duyệt không được tính; phụ cấp hợp đồng quản lý tại Phụ cấp, tạm ứng tại Ứng lương.");

            PopulateSummary(report, data, validation);
            return report;
        }

        private static bool IsOtStartPolicyIssue(PayrollIssue issue) =>
            issue != null && (issue.Code == PayrollIssueCatalog.P04 || issue.Code == PayrollIssueCatalog.P05)
            && issue.Title != null && issue.Title.IndexOf("OT", StringComparison.OrdinalIgnoreCase) >= 0;

        private static List<PayrollPreparationIssue> FilterProfileIssues(List<PayrollIssue> empIssues, List<PayrollIssue> warnings, string profileType)
        {
            Func<PayrollIssue, bool> match = i =>
                i.Args != null && i.Args.TryGetValue("PROFILE_TYPE", out var pt) && string.Equals(Convert.ToString(pt), profileType, StringComparison.OrdinalIgnoreCase);

            return empIssues.Where(i => (i.Code == PayrollIssueCatalog.E11 || i.Code == PayrollIssueCatalog.E12) && match(i))
                .Concat(warnings.Where(i => i.Code == PayrollIssueCatalog.W03 && match(i)))
                .Select(ToPrepIssue).ToList();
        }

        private static PayrollPreparationIssue ToPrepIssue(PayrollIssue i)
        {
            string table = null;
            if (i.Args != null && i.Args.TryGetValue("TABLE", out var t)) table = Convert.ToString(t);
            DateTime? day = i.Ngay;
            if (!day.HasValue && i.Args != null && i.Args.TryGetValue("NGAY", out var d) && d is DateTime dt) day = dt;
            return new PayrollPreparationIssue
            {
                EmployeeId = i.Manv ?? 0m,
                EmployeeName = i.HoTen,
                Day = day,
                Reason = i.Detail,
                ActionTable = table,
                Code = i.Code,
                Severity = i.Severity
            };
        }

        private static void PopulateSummary(PayrollReadinessReport report, PayrollPeriodData data, PayrollValidationResult validation)
        {
            var skippedManvs = new HashSet<decimal>(validation.EmployeeIssues.Keys);
            var warnedManvs = new HashSet<decimal>(validation.Warnings.Where(w => w.Manv.HasValue).Select(w => w.Manv.Value));
            int total = data.Employees.Count + data.NoContractEmployees.Count;

            report.Summary = new PayrollReadinessSummary
            {
                TotalEmployees = total,
                SkippedEmployees = skippedManvs.Count,
                WarningEmployees = warnedManvs.Count(m => !skippedManvs.Contains(m)),
                EligibleEmployees = Math.Max(0, data.Employees.Count(e => !skippedManvs.Contains(e.Manv))),
                BlockingIssues = validation.PeriodIssues.Count
            };
        }

        private static PayrollReadinessReport Classify(PayrollReadinessReport report, IReadOnlyCollection<decimal> onlyEmployees)
        {
            HashSet<decimal> filter = onlyEmployees == null ? null : new HashSet<decimal>(onlyEmployees);
            foreach (var step in report.Steps)
            {
                foreach (var issue in step.Issues)
                {
                    bool periodLevel = issue.EmployeeId <= 0;
                    if (step.Target == PayrollPreparationTarget.Period || step.Target == PayrollPreparationTarget.Database || (periodLevel && step.Target == PayrollPreparationTarget.Policies))
                        issue.Severity = PayrollIssueSeverity.BlockPeriod;
                    else if (step.Target == PayrollPreparationTarget.Tax && issue.Code != PayrollIssueCatalog.E11 && issue.Code != PayrollIssueCatalog.E12)
                    {
                        issue.Severity = PayrollIssueSeverity.Warning;
                        if (issue.Code == null) issue.Code = TaxReviewWarningCode;
                    }
                    else if (issue.Severity != PayrollIssueSeverity.BlockPeriod)
                        issue.Severity = PayrollIssueSeverity.SkipEmployee;
                }
                if (filter != null)
                    step.Issues = step.Issues.Where(i => i.EmployeeId <= 0 || filter.Contains(i.EmployeeId)).ToList();
            }
            var all = report.Steps.SelectMany(s => s.Issues).ToList();
            var skipped = new HashSet<decimal>(all.Where(i => i.EmployeeId > 0 && i.Severity == PayrollIssueSeverity.SkipEmployee).Select(i => i.EmployeeId));
            var warned = new HashSet<decimal>(all.Where(i => i.EmployeeId > 0 && i.Severity == PayrollIssueSeverity.Warning).Select(i => i.EmployeeId));
            var summary = report.Summary ?? new PayrollReadinessSummary();
            if (filter != null) summary.TotalEmployees = filter.Count;
            summary.SkippedEmployees = skipped.Count;
            summary.WarningEmployees = warned.Where(m => !skipped.Contains(m)).Count();
            summary.EligibleEmployees = Math.Max(0, summary.TotalEmployees - skipped.Count);
            summary.BlockingIssues = report.Steps.Count(s => s.Blocking) + all.Count(i => i.Severity == PayrollIssueSeverity.BlockPeriod && i.EmployeeId <= 0 && !report.Steps.Any(s => s.Blocking && s.Issues.Contains(i)));
            report.Summary = summary;
            return report;
        }

        private static void Add(PayrollReadinessReport r, string title, PayrollPreparationTarget target, bool blocked, string text, List<PayrollPreparationIssue> issues = null) =>
            r.Steps.Add(new PayrollPreparationStep
            {
                Title = title,
                Target = target,
                Blocking = blocked,
                Status = blocked ? "Cần xử lý" : (issues != null && issues.Count > 0 ? "Cần lưu ý" : "Đã kiểm tra"),
                Guidance = text,
                Issues = issues ?? new List<PayrollPreparationIssue>()
            });
    }
}
