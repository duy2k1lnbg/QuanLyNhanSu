using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Bu.CLASS_SYSTEM;

namespace Bu.CLASS_PAYROLL
{
    /// <summary>
    /// Một dòng dữ liệu ngày công dùng để kiểm tra điều kiện khóa sổ kỳ công (A1).
    /// </summary>
    public sealed class PeriodLockDayRow
    {
        public decimal MANV { get; set; }
        public string HOTEN { get; set; }
        public DateTime NGAY { get; set; }
        public decimal UNPUBLISHED { get; set; }
        public decimal ANOMALY { get; set; }
        public decimal STALE { get; set; }
        public string ANOMALY_DETAIL { get; set; }
    }

    /// <summary>
    /// Chi tiết từng ngày/nhân viên chặn khóa sổ kỳ công (hiển thị trên lưới "Xem danh sách").
    /// </summary>
    public sealed class PeriodLockBlockerItem
    {
        public decimal Manv { get; set; }
        public string HoTen { get; set; }
        public DateTime Ngay { get; set; }
        public string ReasonCode { get; set; }
        public string ReasonText { get; set; }
    }

    /// <summary>
    /// Kết quả đánh giá tổng hợp điều kiện khóa sổ kỳ công.
    /// </summary>
    public sealed class PeriodLockAssessment
    {
        public int Period { get; set; }
        public int TotalDays { get; set; }
        public int UnpublishedDays { get; set; }
        public int UnpublishedEmployees { get; set; }
        public int AnomalyDays { get; set; }
        public int AnomalyEmployees { get; set; }
        public int StaleDays { get; set; }
        public int StaleEmployees { get; set; }
        public List<PeriodLockBlockerItem> Items { get; set; } = new List<PeriodLockBlockerItem>();

        public int BlockedDays => Items.Select(i => new { i.Manv, Day = i.Ngay.Date }).Distinct().Count();
        public bool IsReady => TotalDays > 0 && UnpublishedDays == 0 && AnomalyDays == 0 && StaleDays == 0;
    }

    /// <summary>
    /// Ảnh chụp hợp đồng dùng cho kiểm tra hợp lệ thuần (A2).
    /// </summary>
    public sealed class ContractValidationRecord
    {
        public string SoHd { get; set; }
        public decimal Manv { get; set; }
        public string HoTen { get; set; }
        public DateTime? NgayBatDau { get; set; }
        public DateTime? NgayKetThuc { get; set; }
        public decimal? LoaiHd { get; set; }
        public decimal? LuongThoaThuan { get; set; }
        public bool IsDeleted { get; set; }
    }

    /// <summary>
    /// Bản ghi khoảng hiệu lực của chính sách lương/BHXH/công đoàn/thuế (A3).
    /// </summary>
    public sealed class PolicyRangeRecord
    {
        public decimal Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string Status { get; set; }
        public int? TaxYear { get; set; }
    }

    /// <summary>
    /// Bản ghi mức lương tối thiểu vùng của một chính sách BHXH (A3).
    /// </summary>
    public sealed class BhxhRegionRecord
    {
        public decimal PolicyId { get; set; }
        public int VungLuong { get; set; }
        public decimal LuongToiThieuThang { get; set; }
    }

    /// <summary>
    /// Bản ghi bậc thuế TNCN tháng (A3).
    /// </summary>
    public sealed class TaxBracketValidationRecord
    {
        public decimal? Id { get; set; }
        public decimal PolicyId { get; set; }
        public string PeriodType { get; set; }
        public int BacThue { get; set; }
        public decimal CanDuoi { get; set; }
        public decimal? CanTren { get; set; }
        public decimal ThueSuat { get; set; }
    }

    /// <summary>
    /// Hàm kiểm tra thuần và tạo thông báo lỗi cụ thể cho các form nguồn (A1–A4).
    /// Tách riêng khỏi <see cref="PayrollIssueCatalog"/> (chưa là partial) để phối hợp song song.
    /// </summary>
    public static class PayrollValidationIssues
    {
        private static readonly CultureInfo Vi = new CultureInfo("vi-VN");

        public const string E04_THIEU_LOAI_HOP_DONG = PayrollIssueCatalog.E04;
        public const string LOCK_NOT_READY = PayrollIssueCatalog.LockNotReady;
        public const string POLICY_LOCKED_BY_PAYROLL = PayrollIssueCatalog.PolicyLockedByPayroll;
        public const string COMPANY_WAGE_REGION_REQUIRED = PayrollIssueCatalog.CompanyWageRegionRequired;

        private static string D(DateTime d) => d.ToString("dd/MM/yyyy", Vi);
        private static string FormatRange(DateTime start, DateTime? end) =>
            end.HasValue ? $"{D(start)} – {D(end.Value)}" : $"từ {D(start)} (không thời hạn)";
        private static string FormatPeriod(int period) => $"{period % 100:00}/{period / 100}";
        private static string FormatEmployee(decimal manv, string hoTen) =>
            string.IsNullOrWhiteSpace(hoTen) ? $"NV {manv:0}" : $"NV {manv:0} - {hoTen.Trim()}";

        // =========================================================================
        // A1. Kiểm tra điều kiện khóa sổ kỳ công
        // =========================================================================

        public static PeriodLockAssessment AssessPeriodLockDays(int period, IEnumerable<PeriodLockDayRow> rows)
        {
            var list = (rows ?? Enumerable.Empty<PeriodLockDayRow>()).ToList();
            var assessment = new PeriodLockAssessment
            {
                Period = period,
                TotalDays = list.Count
            };

            var unpublishedEmps = new HashSet<decimal>();
            var anomalyEmps = new HashSet<decimal>();
            var staleEmps = new HashSet<decimal>();

            foreach (var row in list)
            {
                if (row.UNPUBLISHED == 1)
                {
                    assessment.UnpublishedDays++;
                    unpublishedEmps.Add(row.MANV);
                    assessment.Items.Add(new PeriodLockBlockerItem
                    {
                        Manv = row.MANV,
                        HoTen = row.HOTEN ?? "",
                        Ngay = row.NGAY,
                        ReasonCode = "UNPUBLISHED",
                        ReasonText = "Ngày công chưa công bố (cần công bố lại bảng công)."
                    });
                }

                if (row.ANOMALY == 1)
                {
                    assessment.AnomalyDays++;
                    anomalyEmps.Add(row.MANV);
                    string detail = string.IsNullOrWhiteSpace(row.ANOMALY_DETAIL)
                        ? "Ngày công bất thường chưa đủ điều kiện chốt."
                        : row.ANOMALY_DETAIL.Trim();
                    assessment.Items.Add(new PeriodLockBlockerItem
                    {
                        Manv = row.MANV,
                        HoTen = row.HOTEN ?? "",
                        Ngay = row.NGAY,
                        ReasonCode = "ANOMALY",
                        ReasonText = detail
                    });
                }

                if (row.STALE == 1)
                {
                    assessment.StaleDays++;
                    staleEmps.Add(row.MANV);
                    assessment.Items.Add(new PeriodLockBlockerItem
                    {
                        Manv = row.MANV,
                        HoTen = row.HOTEN ?? "",
                        Ngay = row.NGAY,
                        ReasonCode = "STALE_REV",
                        ReasonText = "Dữ liệu nguồn công thay đổi sau lần công bố gần nhất (lệch phiên bản)."
                    });
                }
            }

            assessment.UnpublishedEmployees = unpublishedEmps.Count;
            assessment.AnomalyEmployees = anomalyEmps.Count;
            assessment.StaleEmployees = staleEmps.Count;
            assessment.Items = assessment.Items
                .OrderBy(i => i.Ngay)
                .ThenBy(i => i.Manv)
                .ThenBy(i => i.ReasonCode, StringComparer.Ordinal)
                .ToList();

            return assessment;
        }

        public static string BuildPeriodLockNotReadyMessage(int period, PeriodLockAssessment assessment)
        {
            string p = FormatPeriod(period);
            if (assessment == null || assessment.TotalDays <= 0)
            {
                return $"Kỳ {p} chưa khóa được: chưa có dữ liệu bảng công chi tiết được phát sinh. " +
                       $"Mở Bảng công chi tiết để phát sinh, công bố công rồi khóa lại.";
            }

            var parts = new List<string>();
            if (assessment.UnpublishedDays > 0)
                parts.Add($"{assessment.UnpublishedDays:N0} ngày chưa công bố ({assessment.UnpublishedEmployees:N0} nhân viên)");
            if (assessment.AnomalyDays > 0)
                parts.Add($"{assessment.AnomalyDays:N0} ngày bất thường ({assessment.AnomalyEmployees:N0} nhân viên)");
            if (assessment.StaleDays > 0)
                parts.Add($"{assessment.StaleDays:N0} ngày lệch phiên bản ({assessment.StaleEmployees:N0} nhân viên)");

            if (parts.Count == 0)
                return $"Kỳ {p} đã đủ điều kiện khóa sổ.";

            return $"Kỳ {p} chưa khóa được: {string.Join(", ", parts)}. Công bố lại công và xử lý bất thường rồi khóa lại.";
        }

        // =========================================================================
        // A2. Kiểm tra hợp đồng lao động khi lưu
        // =========================================================================

        public static void ValidateContractForSave(
            ContractValidationRecord candidate,
            IEnumerable<ContractValidationRecord> existingContracts)
        {
            if (candidate == null)
                throw new BusinessException("VALIDATION_FAILED", "Thông tin hợp đồng lao động không được để trống.");

            string empLabel = FormatEmployee(candidate.Manv, candidate.HoTen);
            string soHdLabel = string.IsNullOrWhiteSpace(candidate.SoHd) ? "(hợp đồng mới)" : candidate.SoHd.Trim();

            if (candidate.Manv <= 0)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = "E01_KHONG_HOP_DONG",
                    Scope = PayrollIssueScope.Employee,
                    Severity = PayrollIssueSeverity.SkipEmployee,
                    Title = "Chưa chọn nhân viên",
                    Detail = $"Hợp đồng {soHdLabel} chưa chọn nhân viên áp dụng.",
                    ActionCode = PayrollIssueActions.OpenContracts,
                    ActionLabel = "Chọn nhân viên hợp lệ tại màn hình Hợp đồng lao động trước khi lưu."
                }.With("FIELD", "MANV"));
            }

            if (!candidate.LoaiHd.HasValue || candidate.LoaiHd.Value <= 0)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = E04_THIEU_LOAI_HOP_DONG,
                    Scope = PayrollIssueScope.Employee,
                    Severity = PayrollIssueSeverity.SkipEmployee,
                    Manv = candidate.Manv,
                    HoTen = candidate.HoTen,
                    Title = "Thiếu loại hợp đồng",
                    Detail = $"Hợp đồng {soHdLabel} của {empLabel} chưa chọn loại hợp đồng nên không xác định được quy tắc bảo hiểm và thuế TNCN.",
                    ActionCode = PayrollIssueActions.OpenContracts,
                    ActionLabel = "Chọn Loại hợp đồng tại màn hình Hợp đồng lao động trước khi lưu."
                }.With("SOHD", soHdLabel).With("FIELD", "LOAIHD"));
            }

            if (!candidate.LuongThoaThuan.HasValue || candidate.LuongThoaThuan.Value <= 0)
            {
                decimal currentSalary = candidate.LuongThoaThuan ?? 0m;
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.E02,
                    Scope = PayrollIssueScope.Employee,
                    Severity = PayrollIssueSeverity.SkipEmployee,
                    Manv = candidate.Manv,
                    HoTen = candidate.HoTen,
                    Title = "Thiếu mức lương thỏa thuận",
                    Detail = $"Hợp đồng {soHdLabel} của {empLabel} đang có lương thỏa thuận = {currentSalary:N0} đ (bắt buộc lớn hơn 0).",
                    ActionCode = PayrollIssueActions.OpenContracts,
                    ActionLabel = "Nhập Lương thỏa thuận > 0 tại màn hình Hợp đồng lao động trước khi lưu."
                }.With("SOHD", soHdLabel).With("FIELD", "LUONG_THOA_THUAN"));
            }

            if (!candidate.NgayBatDau.HasValue)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.E03,
                    Scope = PayrollIssueScope.Employee,
                    Severity = PayrollIssueSeverity.SkipEmployee,
                    Manv = candidate.Manv,
                    HoTen = candidate.HoTen,
                    Title = "Thiếu ngày bắt đầu hợp đồng",
                    Detail = $"Hợp đồng {soHdLabel} của {empLabel} chưa có ngày bắt đầu hiệu lực.",
                    ActionCode = PayrollIssueActions.OpenContracts,
                    ActionLabel = "Nhập Ngày bắt đầu hợp lệ tại màn hình Hợp đồng lao động."
                }.With("SOHD", soHdLabel).With("FIELD", "NGAYBATDAU"));
            }

            DateTime start = candidate.NgayBatDau.Value.Date;
            DateTime? end = candidate.NgayKetThuc?.Date;
            if (end.HasValue && end.Value < start)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.E03,
                    Scope = PayrollIssueScope.Employee,
                    Severity = PayrollIssueSeverity.SkipEmployee,
                    Manv = candidate.Manv,
                    HoTen = candidate.HoTen,
                    Ngay = start,
                    Title = "Khoảng ngày hợp đồng không hợp lệ",
                    Detail = $"Hợp đồng {soHdLabel} của {empLabel} có ngày kết thúc ({D(end.Value)}) trước ngày bắt đầu ({D(start)}).",
                    ActionCode = PayrollIssueActions.OpenContracts,
                    ActionLabel = "Sửa Ngày kết thúc từ ngày bắt đầu trở đi (hoặc chọn Vô thời hạn)."
                }.With("SOHD", soHdLabel).With("FIELD", "NGAYKETTHUC"));
            }

            string normalizedSelf = (candidate.SoHd ?? "").Trim();
            var others = (existingContracts ?? Enumerable.Empty<ContractValidationRecord>())
                .Where(c => c != null
                            && !c.IsDeleted
                            && c.Manv == candidate.Manv
                            && c.NgayBatDau.HasValue
                            && !string.Equals((c.SoHd ?? "").Trim(), normalizedSelf, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.NgayBatDau.Value)
                .ToList();

            foreach (var other in others)
            {
                DateTime otherStart = other.NgayBatDau.Value.Date;
                DateTime? otherEnd = other.NgayKetThuc?.Date;

                if (DatesOverlap(start, end, otherStart, otherEnd))
                {
                    string otherSoHd = string.IsNullOrWhiteSpace(other.SoHd) ? "(không rõ số HĐ)" : other.SoHd.Trim();
                    DateTime suggestedEnd;
                    string targetContractToEnd;
                    if (start > otherStart)
                    {
                        suggestedEnd = start.AddDays(-1);
                        targetContractToEnd = otherSoHd;
                    }
                    else if (otherStart > start)
                    {
                        suggestedEnd = otherStart.AddDays(-1);
                        targetContractToEnd = soHdLabel;
                    }
                    else
                    {
                        suggestedEnd = start.AddDays(-1);
                        targetContractToEnd = otherSoHd;
                    }

                    string detail = $"Hợp đồng {soHdLabel} ({FormatRange(start, end)}) của {empLabel} chồng lấn với hợp đồng {otherSoHd} ({FormatRange(otherStart, otherEnd)}).";
                    string actionLabel = $"Đặt ngày kết thúc hợp đồng {targetContractToEnd} thành {D(suggestedEnd)} (ngày bắt đầu hợp đồng mới − 1) tại màn hình Hợp đồng lao động.";

                    throw new PayrollIssueException(new PayrollIssue
                    {
                        Code = PayrollIssueCatalog.E03,
                        Scope = PayrollIssueScope.Employee,
                        Severity = PayrollIssueSeverity.SkipEmployee,
                        Manv = candidate.Manv,
                        HoTen = candidate.HoTen,
                        Ngay = start,
                        Title = "Hợp đồng chồng lấn thời gian hiệu lực",
                        Detail = detail,
                        ActionCode = PayrollIssueActions.OpenContracts,
                        ActionLabel = actionLabel
                    }
                    .With("SOHD", soHdLabel)
                    .With("CONFLICT_SOHD", otherSoHd)
                    .With("SUGGESTED_END_DATE", suggestedEnd)
                    .With("TARGET_SOHD_TO_END", targetContractToEnd));
                }
            }
        }

        // =========================================================================
        // A3. Kiểm tra chính sách lương, BHXH, công đoàn, thuế khi lưu
        // =========================================================================

        public static bool DatesOverlap(DateTime startA, DateTime? endA, DateTime startB, DateTime? endB)
        {
            DateTime aStart = startA.Date;
            DateTime aEnd = endA?.Date ?? DateTime.MaxValue.Date;
            DateTime bStart = startB.Date;
            DateTime bEnd = endB?.Date ?? DateTime.MaxValue.Date;
            return aStart <= bEnd && bStart <= aEnd;
        }

        public static void ValidatePolicyDateOverlap(
            string policyType,
            PolicyRangeRecord candidate,
            IEnumerable<PolicyRangeRecord> existingPolicies)
        {
            if (candidate == null)
                throw new BusinessException("VALIDATION_FAILED", "Thông tin chính sách không được để trống.");

            if (candidate.EndDate.HasValue && candidate.EndDate.Value.Date < candidate.StartDate.Date)
            {
                string label = FormatPolicyLabel(policyType, candidate.Code, candidate.Id);
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P05,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Khoảng hiệu lực chính sách không hợp lệ",
                    Detail = $"{label} có ngày hết hiệu lực ({D(candidate.EndDate.Value)}) trước ngày bắt đầu hiệu lực ({D(candidate.StartDate)}).",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Mở {PayrollIssueCatalog.PolicyName(policyType)} → sửa Ngày hết hiệu lực từ {D(candidate.StartDate)} trở đi."
                }.With("TABLE", PayrollIssueCatalog.PolicyTable(policyType)));
            }

            if (!string.Equals(candidate.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                return;

            var activeOthers = (existingPolicies ?? Enumerable.Empty<PolicyRangeRecord>())
                .Where(p => p != null
                            && p.Id != candidate.Id
                            && string.Equals(p.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.StartDate)
                .ToList();

            foreach (var other in activeOthers)
            {
                if (DatesOverlap(candidate.StartDate, candidate.EndDate, other.StartDate, other.EndDate))
                {
                    string policyName = PayrollIssueCatalog.PolicyName(policyType);
                    string candidateLabel = FormatPolicyLabel(policyType, candidate.Code, candidate.Id);
                    string otherLabel = FormatPolicyLabel(policyType, other.Code, other.Id);

                    DateTime suggestedEnd = candidate.StartDate.Date > other.StartDate.Date
                        ? candidate.StartDate.Date.AddDays(-1)
                        : other.StartDate.Date.AddDays(-1);
                    string olderLabel = candidate.StartDate.Date > other.StartDate.Date ? otherLabel : candidateLabel;

                    string detail = $"Có 2 {policyName} cùng hiệu lực trùng khoảng ngày: {candidateLabel} ({FormatRange(candidate.StartDate, candidate.EndDate)}) trùng với {otherLabel} ({FormatRange(other.StartDate, other.EndDate)}).";
                    string actionLabel = $"Mở {policyName} → đặt ngày hết hiệu lực cho {olderLabel} là {D(suggestedEnd)} để không trùng khoảng ngày.";

                    throw new PayrollIssueException(new PayrollIssue
                    {
                        Code = PayrollIssueCatalog.P05,
                        Scope = PayrollIssueScope.Period,
                        Severity = PayrollIssueSeverity.BlockPeriod,
                        Title = "Chính sách trùng khoảng hiệu lực",
                        Detail = detail,
                        ActionCode = PayrollIssueActions.OpenData,
                        ActionLabel = actionLabel
                    }
                    .With("TABLE", PayrollIssueCatalog.PolicyTable(policyType))
                    .With("CONFLICT_POLICY_ID", other.Id)
                    .With("CONFLICT_POLICY_CODE", other.Code ?? "")
                    .With("SUGGESTED_END_DATE", suggestedEnd));
                }
            }
        }

        public static void ValidateBhxhRegionsComplete(
            decimal policyId,
            string policyCode,
            IEnumerable<BhxhRegionRecord> regions)
        {
            var list = (regions ?? Enumerable.Empty<BhxhRegionRecord>())
                .Where(r => r != null)
                .ToList();
            string policyLabel = string.IsNullOrWhiteSpace(policyCode) ? $"ID {policyId:0}" : $"{policyCode.Trim()} (ID {policyId:0})";

            var invalidRegions = list.Where(r => r.VungLuong < 1 || r.VungLuong > 4).Select(r => r.VungLuong).Distinct().OrderBy(v => v).ToList();
            if (invalidRegions.Count > 0)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P06,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Vùng lương tối thiểu không hợp lệ",
                    Detail = $"Chính sách BHXH {policyLabel} có vùng lương không hợp lệ: {string.Join(", ", invalidRegions)} (chỉ chấp nhận vùng 1 đến 4).",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = "Mở Mức lương tối thiểu vùng (TB_CHINH_SACH_BHXH_VUNG) → sửa vùng lương trong khoảng 1..4."
                }.With("TABLE", "TB_CHINH_SACH_BHXH_VUNG").With("POLICY_ID", policyId));
            }

            var duplicates = list.GroupBy(r => r.VungLuong).Where(g => g.Count() > 1).Select(g => g.Key).OrderBy(v => v).ToList();
            if (duplicates.Count > 0)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P06,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Trùng vùng lương tối thiểu",
                    Detail = $"Chính sách BHXH {policyLabel} bị khai báo trùng vùng {string.Join(", ", duplicates)}.",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Mở Mức lương tối thiểu vùng (TB_CHINH_SACH_BHXH_VUNG) → giữ đúng 1 dòng cho mỗi vùng {string.Join(", ", duplicates)}."
                }.With("TABLE", "TB_CHINH_SACH_BHXH_VUNG").With("POLICY_ID", policyId));
            }

            var present = new HashSet<int>(list.Select(r => r.VungLuong));
            var missing = new[] { 1, 2, 3, 4 }.Where(v => !present.Contains(v)).ToList();
            if (missing.Count > 0)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P06,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Thiếu lương tối thiểu vùng",
                    Detail = $"Chính sách BHXH {policyLabel} mới có {present.Count}/4 vùng lương; thiếu vùng {string.Join(", ", missing)}.",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Mở Mức lương tối thiểu vùng (TB_CHINH_SACH_BHXH_VUNG) cho chính sách {policyLabel} → bổ sung đủ vùng {string.Join(", ", missing)} trước khi kích hoạt (ACTIVE)."
                }.With("TABLE", "TB_CHINH_SACH_BHXH_VUNG").With("POLICY_ID", policyId));
            }
        }

        public static void ValidateMonthlyTaxBrackets(
            decimal policyId,
            string policyCode,
            IEnumerable<TaxBracketValidationRecord> brackets)
        {
            var monthly = (brackets ?? Enumerable.Empty<TaxBracketValidationRecord>())
                .Where(b => b != null && (string.IsNullOrWhiteSpace(b.PeriodType) || string.Equals(b.PeriodType, "MONTH", StringComparison.OrdinalIgnoreCase)))
                .OrderBy(b => b.BacThue)
                .ToList();

            string policyLabel = string.IsNullOrWhiteSpace(policyCode) ? $"ID {policyId:0}" : $"{policyCode.Trim()} (ID {policyId:0})";

            var duplicateLevels = monthly.GroupBy(b => b.BacThue).Where(g => g.Count() > 1).Select(g => g.Key).OrderBy(x => x).ToList();
            if (duplicateLevels.Count > 0)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Biểu thuế tháng trùng bậc",
                    Detail = $"Chính sách thuế {policyLabel} bị trùng bậc thuế tháng: bậc {string.Join(", ", duplicateLevels)}.",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Mở Bậc thuế TNCN (TB_THUE_TNCN_BAC) của {policyLabel} → chỉ giữ 1 bản ghi cho mỗi bậc 1..5."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            if (monthly.Count != 5)
            {
                var presentLevels = new HashSet<int>(monthly.Select(b => b.BacThue));
                var missingLevels = Enumerable.Range(1, 5).Where(lv => !presentLevels.Contains(lv)).ToList();
                string missingHint = missingLevels.Count > 0 ? $" (thiếu bậc {string.Join(", ", missingLevels)})" : "";
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Biểu thuế tháng không đủ 5 bậc",
                    Detail = $"Chính sách thuế {policyLabel} hiện có {monthly.Count}/5 bậc thuế tháng{missingHint}; biểu thuế tháng bắt buộc đủ đúng 5 bậc từ 1 đến 5.",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Mở Bậc thuế TNCN (TB_THUE_TNCN_BAC) của {policyLabel} → khai báo đủ 5 bậc liên tục rồi kích hoạt chính sách."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            for (int i = 0; i < 5; i++)
            {
                int expectedBac = i + 1;
                var cur = monthly[i];
                if (cur.BacThue != expectedBac)
                {
                    throw new PayrollIssueException(new PayrollIssue
                    {
                        Code = PayrollIssueCatalog.P07,
                        Scope = PayrollIssueScope.Period,
                        Severity = PayrollIssueSeverity.BlockPeriod,
                        Title = "Số thứ tự bậc thuế không liên tục",
                        Detail = $"Chính sách thuế {policyLabel} thiếu bậc {expectedBac} (tìm thấy bậc {cur.BacThue}); cần đủ bậc 1..5.",
                        ActionCode = PayrollIssueActions.OpenData,
                        ActionLabel = $"Mở Bậc thuế TNCN (TB_THUE_TNCN_BAC) của {policyLabel} → chỉnh đúng số bậc 1 đến 5."
                    }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
                }

                if (cur.ThueSuat < 0 || cur.ThueSuat > 1)
                {
                    throw new PayrollIssueException(new PayrollIssue
                    {
                        Code = PayrollIssueCatalog.P07,
                        Scope = PayrollIssueScope.Period,
                        Severity = PayrollIssueSeverity.BlockPeriod,
                        Title = "Thuế suất không hợp lệ",
                        Detail = $"Chính sách thuế {policyLabel}, bậc {cur.BacThue} có thuế suất {cur.ThueSuat} (phải nằm trong 0..1).",
                        ActionCode = PayrollIssueActions.OpenData,
                        ActionLabel = $"Mở Bậc thuế TNCN → sửa thuế suất bậc {cur.BacThue} (ví dụ 0,05 tương ứng 5%)."
                    }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
                }

                if (i == 0 && cur.CanDuoi != 0)
                {
                    throw new PayrollIssueException(new PayrollIssue
                    {
                        Code = PayrollIssueCatalog.P07,
                        Scope = PayrollIssueScope.Period,
                        Severity = PayrollIssueSeverity.BlockPeriod,
                        Title = "Cận dưới bậc 1 không bắt đầu từ 0",
                        Detail = $"Chính sách thuế {policyLabel}: bậc 1 bắt đầu từ {cur.CanDuoi.ToString("N0", Vi)} đ thay vì 0 đ.",
                        ActionCode = PayrollIssueActions.OpenData,
                        ActionLabel = $"Mở Bậc thuế TNCN (TB_THUE_TNCN_BAC) của {policyLabel} → đặt cận dưới bậc 1 bằng 0."
                    }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
                }

                if (i < 4)
                {
                    if (!cur.CanTren.HasValue)
                    {
                        throw new PayrollIssueException(new PayrollIssue
                        {
                            Code = PayrollIssueCatalog.P07,
                            Scope = PayrollIssueScope.Period,
                            Severity = PayrollIssueSeverity.BlockPeriod,
                            Title = "Thiếu cận trên bậc thuế",
                            Detail = $"Chính sách thuế {policyLabel}: bậc {cur.BacThue} đang để trống cận trên (chỉ bậc 5 được để trống cận trên).",
                            ActionCode = PayrollIssueActions.OpenData,
                            ActionLabel = $"Mở Bậc thuế TNCN (TB_THUE_TNCN_BAC) của {policyLabel} → nhập cận trên bậc {cur.BacThue}."
                        }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
                    }

                    if (cur.CanTren.Value <= cur.CanDuoi)
                    {
                        throw new PayrollIssueException(new PayrollIssue
                        {
                            Code = PayrollIssueCatalog.P07,
                            Scope = PayrollIssueScope.Period,
                            Severity = PayrollIssueSeverity.BlockPeriod,
                            Title = "Cận trên phải lớn hơn cận dưới",
                            Detail = $"Chính sách thuế {policyLabel}: bậc {cur.BacThue} có cận trên ({cur.CanTren.Value.ToString("N0", Vi)}) không lớn hơn cận dưới ({cur.CanDuoi.ToString("N0", Vi)}).",
                            ActionCode = PayrollIssueActions.OpenData,
                            ActionLabel = $"Mở Bậc thuế TNCN (TB_THUE_TNCN_BAC) của {policyLabel} → sửa cận bậc {cur.BacThue}."
                        }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
                    }

                    var next = monthly[i + 1];
                    if (cur.CanTren.Value != next.CanDuoi)
                    {
                        decimal gap = next.CanDuoi - cur.CanTren.Value;
                        string relation = gap > 0
                            ? $"hở {gap.ToString("N0", Vi)} đ"
                            : $"chồng {Math.Abs(gap).ToString("N0", Vi)} đ";
                        throw new PayrollIssueException(new PayrollIssue
                        {
                            Code = PayrollIssueCatalog.P07,
                            Scope = PayrollIssueScope.Period,
                            Severity = PayrollIssueSeverity.BlockPeriod,
                            Title = "Biểu thuế tháng không liên tục",
                            Detail = $"Chính sách thuế {policyLabel}: bậc {cur.BacThue} kết thúc ở {cur.CanTren.Value.ToString("N0", Vi)} đ nhưng bậc {next.BacThue} bắt đầu từ {next.CanDuoi.ToString("N0", Vi)} đ ({relation}).",
                            ActionCode = PayrollIssueActions.OpenData,
                            ActionLabel = $"Mở Bậc thuế TNCN (TB_THUE_TNCN_BAC) của {policyLabel} → đặt cận trên bậc {cur.BacThue} = cận dưới bậc {next.BacThue}."
                        }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
                    }
                }
                else if (cur.CanTren.HasValue)
                {
                    throw new PayrollIssueException(new PayrollIssue
                    {
                        Code = PayrollIssueCatalog.P07,
                        Scope = PayrollIssueScope.Period,
                        Severity = PayrollIssueSeverity.BlockPeriod,
                        Title = "Bậc thuế cuối phải để trống cận trên",
                        Detail = $"Chính sách thuế {policyLabel}: bậc 5 (bậc cuối) đang đặt cận trên là {cur.CanTren.Value.ToString("N0", Vi)} đ; bậc cuối bắt buộc để trống cận trên (không giới hạn).",
                        ActionCode = PayrollIssueActions.OpenData,
                        ActionLabel = $"Mở Bậc thuế TNCN (TB_THUE_TNCN_BAC) của {policyLabel} → xóa giá trị cận trên của bậc 5."
                    }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
                }
            }
        }

        /// <summary>
        /// Kiểm tra một bậc thuế tháng đơn lẻ so với các bậc đã có của cùng chính sách
        /// (chặn trùng bậc, cận bậc 1 ≠ 0, bậc 5 có cận trên, hoặc hở/chồng với bậc kề ngay lúc lưu).
        /// </summary>
        public static void ValidateSingleMonthlyTaxBracketAgainstExisting(
            decimal policyId,
            string policyCode,
            TaxBracketValidationRecord candidate,
            IEnumerable<TaxBracketValidationRecord> existingMonthlyBrackets)
        {
            if (candidate == null) return;
            if (!string.IsNullOrWhiteSpace(candidate.PeriodType) &&
                !string.Equals(candidate.PeriodType, "MONTH", StringComparison.OrdinalIgnoreCase))
                return;

            string policyLabel = string.IsNullOrWhiteSpace(policyCode) ? $"ID {policyId:0}" : $"{policyCode.Trim()} (ID {policyId:0})";

            if (candidate.BacThue < 1 || candidate.BacThue > 5)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Số bậc thuế tháng không hợp lệ",
                    Detail = $"Chính sách thuế {policyLabel}: bậc thuế tháng phải nằm từ 1 đến 5 (đang nhập bậc {candidate.BacThue}).",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Sửa BAC_THUE về giá trị 1..5 tại Bậc thuế TNCN của {policyLabel}."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            if (candidate.BacThue == 1 && candidate.CanDuoi != 0)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Cận dưới bậc 1 phải bằng 0",
                    Detail = $"Chính sách thuế {policyLabel}: bậc 1 đang nhập cận dưới {candidate.CanDuoi.ToString("N0", Vi)} đ; bậc 1 bắt buộc bắt đầu từ 0 đ.",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Đặt cận dưới bậc 1 bằng 0 tại Bậc thuế TNCN của {policyLabel}."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            if (candidate.BacThue < 5 && !candidate.CanTren.HasValue)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Thiếu cận trên bậc thuế",
                    Detail = $"Chính sách thuế {policyLabel}: bậc {candidate.BacThue} bắt buộc có cận trên (chỉ bậc 5 được để trống cận trên).",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Nhập cận trên cho bậc {candidate.BacThue} tại Bậc thuế TNCN của {policyLabel}."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            if (candidate.BacThue == 5 && candidate.CanTren.HasValue)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Bậc cuối phải để trống cận trên",
                    Detail = $"Chính sách thuế {policyLabel}: bậc 5 đang có cận trên {candidate.CanTren.Value.ToString("N0", Vi)} đ; bậc cuối phải để trống cận trên.",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Để trống cận trên bậc 5 tại Bậc thuế TNCN của {policyLabel}."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            if (candidate.CanTren.HasValue && candidate.CanTren.Value <= candidate.CanDuoi)
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Cận thuế không hợp lệ",
                    Detail = $"Chính sách thuế {policyLabel}: bậc {candidate.BacThue} có cận trên ({candidate.CanTren.Value.ToString("N0", Vi)} đ) không lớn hơn cận dưới ({candidate.CanDuoi.ToString("N0", Vi)} đ).",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Sửa cận trên lớn hơn cận dưới cho bậc {candidate.BacThue}."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            var others = (existingMonthlyBrackets ?? Enumerable.Empty<TaxBracketValidationRecord>())
                .Where(b => b != null && (!candidate.Id.HasValue || b.Id != candidate.Id))
                .ToList();

            if (others.Any(b => b.BacThue == candidate.BacThue))
            {
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Trùng bậc thuế",
                    Detail = $"Chính sách thuế {policyLabel} đã có bậc thuế tháng số {candidate.BacThue}.",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Chọn dòng bậc {candidate.BacThue} hiện có để sửa thay vì thêm trùng."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            var prev = others.FirstOrDefault(b => b.BacThue == candidate.BacThue - 1);
            if (prev != null && prev.CanTren.HasValue && prev.CanTren.Value != candidate.CanDuoi)
            {
                decimal diff = candidate.CanDuoi - prev.CanTren.Value;
                string rel = diff > 0 ? $"hở {diff.ToString("N0", Vi)} đ" : $"chồng {Math.Abs(diff).ToString("N0", Vi)} đ";
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Cận bậc thuế không nối tiếp",
                    Detail = $"Chính sách thuế {policyLabel}: bậc {prev.BacThue} kết thúc ở {prev.CanTren.Value.ToString("N0", Vi)} đ nhưng bậc {candidate.BacThue} bắt đầu ở {candidate.CanDuoi.ToString("N0", Vi)} đ ({rel}).",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Đặt cận dưới bậc {candidate.BacThue} bằng {prev.CanTren.Value.ToString("N0", Vi)} đ (khớp cận trên bậc {prev.BacThue})."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }

            var next = others.FirstOrDefault(b => b.BacThue == candidate.BacThue + 1);
            if (next != null && candidate.CanTren.HasValue && candidate.CanTren.Value != next.CanDuoi)
            {
                decimal diff = next.CanDuoi - candidate.CanTren.Value;
                string rel = diff > 0 ? $"hở {diff.ToString("N0", Vi)} đ" : $"chồng {Math.Abs(diff).ToString("N0", Vi)} đ";
                throw new PayrollIssueException(new PayrollIssue
                {
                    Code = PayrollIssueCatalog.P07,
                    Scope = PayrollIssueScope.Period,
                    Severity = PayrollIssueSeverity.BlockPeriod,
                    Title = "Cận bậc thuế không nối tiếp",
                    Detail = $"Chính sách thuế {policyLabel}: bậc {candidate.BacThue} kết thúc ở {candidate.CanTren.Value.ToString("N0", Vi)} đ nhưng bậc {next.BacThue} bắt đầu ở {next.CanDuoi.ToString("N0", Vi)} đ ({rel}).",
                    ActionCode = PayrollIssueActions.OpenData,
                    ActionLabel = $"Đặt cận trên bậc {candidate.BacThue} bằng {next.CanDuoi.ToString("N0", Vi)} đ (khớp cận dưới bậc {next.BacThue})."
                }.With("TABLE", "TB_THUE_TNCN_BAC").With("POLICY_ID", policyId));
            }
        }

        /// <summary>
        /// Nhận diện lỗi trigger ORA-20021..20026 (chính sách đã dùng tính lương) và trả về thông báo tiếng Việt rõ hướng dẫn.
        /// Trả về null nếu không phải lỗi ORA-20021..20026.
        /// </summary>
        public static string TryFormatOraclePolicyLockError(Exception ex, string policyLabel = null)
        {
            if (ex == null) return null;

            int? oraNumber = ExtractOracleErrorNumber(ex);
            string fullText = ex.ToString();

            if (!oraNumber.HasValue)
            {
                var match = Regex.Match(fullText, @"ORA-(2002[1-6])", RegexOptions.IgnoreCase);
                if (match.Success && int.TryParse(match.Groups[1].Value, out int parsed))
                    oraNumber = parsed;
            }

            if (!oraNumber.HasValue || oraNumber.Value < 20021 || oraNumber.Value > 20026)
                return null;

            string objectName = !string.IsNullOrWhiteSpace(policyLabel)
                ? policyLabel.Trim()
                : MapPolicyLockTriggerName(oraNumber.Value);

            var endDateMatch = Regex.Match(fullText, @"on or after (\d{4}-\d{2}-\d{2})", RegexOptions.IgnoreCase);
            string dateHint = "";
            if (endDateMatch.Success &&
                DateTime.TryParseExact(endDateMatch.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime minEndDate))
            {
                dateHint = $" Ngày hết hiệu lực (NGAY_HET_HIEU_LUC) phải từ {D(minEndDate)} trở đi (không được cắt vào kỳ lương đã tính).";
            }

            return $"{objectName} đã được dùng để tính lương nên không được sửa nội dung hoặc xóa (mã ORA-{oraNumber.Value}).{dateHint} " +
                   $"Hướng dẫn: tạo chính sách mới có ngày hiệu lực mới, và kết thúc bản cũ (chỉ đặt NGAY_HET_HIEU_LUC cho bản cũ).";
        }

        private static string MapPolicyLockTriggerName(int oraNumber)
        {
            switch (oraNumber)
            {
                case 20021: return "Chính sách lương";
                case 20022: return "Chính sách BHXH";
                case 20023: return "Mức lương tối thiểu vùng BHXH";
                case 20024: return "Chính sách công đoàn";
                case 20025: return "Chính sách giảm trừ thuế TNCN";
                case 20026: return "Bậc thuế TNCN";
                default: return "Chính sách lương/BHXH/thuế";
            }
        }

        private static int? ExtractOracleErrorNumber(Exception ex)
        {
            var current = ex;
            while (current != null)
            {
                var prop = current.GetType().GetProperty("Number");
                if (prop != null)
                {
                    try
                    {
                        return Convert.ToInt32(prop.GetValue(current, null));
                    }
                    catch { }
                }
                current = current.InnerException;
            }
            return null;
        }

        private static string FormatPolicyLabel(string policyType, string code, decimal id)
        {
            string name = PayrollIssueCatalog.PolicyName(policyType);
            if (!string.IsNullOrWhiteSpace(code) && id > 0)
                return $"{name} {code.Trim()} (ID {id:0})";
            if (!string.IsNullOrWhiteSpace(code))
                return $"{name} {code.Trim()}";
            if (id > 0)
                return $"{name} (ID {id:0})";
            return $"{name} (bản mới)";
        }

        // =========================================================================
        // A4. Kiểm tra vùng lương công ty
        // =========================================================================

        public static void ValidateCompanyWageRegion(string companyName, int? vungLuong)
        {
            string label = string.IsNullOrWhiteSpace(companyName) ? "(chưa nhập tên công ty)" : $"'{companyName.Trim()}'";
            if (string.IsNullOrWhiteSpace(companyName))
            {
                throw new BusinessException("COMPANY_NAME_REQUIRED",
                    "Chưa nhập tên công ty. Nhập Tên công ty tại màn hình Công ty (FrmCongTy) trước khi lưu.",
                    "TENCTY");
            }

            if (!vungLuong.HasValue || vungLuong.Value < 1 || vungLuong.Value > 4)
            {
                string currentVal = vungLuong.HasValue ? vungLuong.Value.ToString(CultureInfo.InvariantCulture) : "chưa chọn";
                throw new BusinessException(COMPANY_WAGE_REGION_REQUIRED,
                    $"Công ty {label} chưa có vùng lương hợp lệ (giá trị hiện tại: {currentVal}; bắt buộc chọn Vùng I, II, III hoặc IV). Chọn trường Vùng lương tại màn hình Công ty (FrmCongTy) trước khi lưu.",
                    "VUNG_LUONG");
            }
        }
    }
}

