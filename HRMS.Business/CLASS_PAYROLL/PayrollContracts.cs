using System;
using System.Collections.Generic;
using System.Linq;

namespace Bu.CLASS_PAYROLL
{
    // =====================================================================================
    // HỢP ĐỒNG API (13/12/2026) giữa phần lõi (Claude Code) và phần giao diện (Antigravity).
    // Giao diện chỉ dùng các kiểu và hàm khai báo ở đây. Chữ ký được giữ ổn định; mọi thay
    // đổi ghi vào mục "Nhật ký hợp đồng" của docs/ke-hoach-chi-tiet-tai-cau-truc-tinh-luong-20261213.md.
    // =====================================================================================

    /// <summary>Kết quả một lần tính lương (đầy đủ hoặc bổ sung).</summary>
    public sealed class PayrollRunResult : PayrollRunDto
    {
        public const string StatusSuccess = "SUCCESS";
        public const string StatusPartial = "PARTIAL_SUCCESS";
        public const string TypeFull = "FULL_RECALC";
        public const string TypePartial = "PARTIAL_RECALC";

        /// <summary>Mã NV đã được tính và ghi phiếu trong lần này.</summary>
        public List<decimal> CalculatedEmployees { get; set; } = new List<decimal>();

        /// <summary>Vấn đề khiến nhân viên bị bỏ qua (Severity = SkipEmployee). Một NV có thể có nhiều dòng.</summary>
        public List<PayrollIssue> Skipped { get; set; } = new List<PayrollIssue>();

        /// <summary>Cảnh báo (Severity = Warning); nhân viên vẫn được tính.</summary>
        public List<PayrollIssue> Warnings { get; set; } = new List<PayrollIssue>();

        public bool IsPartial => string.Equals(STATUS, StatusPartial, StringComparison.OrdinalIgnoreCase);

        public int SkippedEmployeeCount => Skipped.Where(i => i.Manv.HasValue).Select(i => i.Manv.Value).Distinct().Count();

        public int WarningEmployeeCount => Warnings.Where(i => i.Manv.HasValue).Select(i => i.Manv.Value).Distinct().Count();
    }

    /// <summary>Nhân viên có hợp đồng trong kỳ nhưng chưa có phiếu lương (chưa tính hoặc bị bỏ qua).</summary>
    public sealed class PayrollPendingEmployee
    {
        public decimal Manv { get; set; }
        public string HoTen { get; set; }
        public string TenPhongBan { get; set; }
        /// <summary>Lý do của lần tính gần nhất có nhân viên này; rỗng nếu chưa từng tính.</summary>
        public List<PayrollIssue> LastIssues { get; set; } = new List<PayrollIssue>();
        public decimal? LastRunId { get; set; }
        public DateTime? LastRunAt { get; set; }
    }

    /// <summary>Nhân viên được đánh dấu "Không trả lương kỳ này" (có lý do), không chặn công bố.</summary>
    public sealed class PayrollExclusionDto
    {
        public decimal Id { get; set; }
        public int Period { get; set; }
        public decimal Manv { get; set; }
        public string HoTen { get; set; }
        public string LyDo { get; set; }
        public decimal CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>Mã chặn công bố bổ sung (dùng chung Desktop/Web/API).</summary>
    public static class PayrollPublicationBlockerCodes
    {
        /// <summary>Còn nhân viên có hợp đồng trong kỳ nhưng chưa có phiếu và chưa được loại trừ.</summary>
        public const string SkippedEmployees = "SKIPPED_EMPLOYEES";
    }

    // ------------------------------------------------------------------
    // Sinh hồ sơ BH/CĐ/thuế theo hợp đồng (Phần 2)
    // ------------------------------------------------------------------
    public static class PayrollProfileTypes
    {
        public const string Insurance = "BAOHIEM";
        public const string Union = "CONGDOAN";
        public const string Tax = "THUE";
    }

    public static class PayrollProfileOrigins
    {
        public const string Unspecified = "UNSPECIFIED";
        public const string GeneratedFromContract = "TU_DONG_THEO_HD";
        public const string ConfirmedByHr = "NHAN_SU_XAC_NHAN";
    }

    public sealed class ProfileGenerationItem
    {
        public decimal Manv { get; set; }
        public string HoTen { get; set; }
        public string SoHd { get; set; }
        /// <summary>Một trong <see cref="PayrollProfileTypes"/>.</summary>
        public string ProfileType { get; set; }
        public DateTime EffectiveFrom { get; set; }
        /// <summary>Tóm tắt giá trị sẽ tạo, ví dụ "Vùng I; BHXH/BHYT/BHTN: Có; TNLĐ: Có".</summary>
        public string Summary { get; set; }
        /// <summary>Lý do không tạo được (null nếu tạo được).</summary>
        public string RejectReason { get; set; }
        /// <summary>Cảnh báo kèm theo (ví dụ thiếu CCCD nên MST để trống).</summary>
        public string Warning { get; set; }
    }

    public sealed class ProfileGenerationPreview
    {
        public int Period { get; set; }
        public DateTime PreparedAt { get; set; }
        public List<ProfileGenerationItem> ToCreate { get; set; } = new List<ProfileGenerationItem>();
        public List<ProfileGenerationItem> Rejected { get; set; } = new List<ProfileGenerationItem>();
        public int CountOf(string profileType) => ToCreate.Count(i => i.ProfileType == profileType);
    }

    public sealed class ProfileGenerationResult
    {
        public int Period { get; set; }
        public int InsuranceCreated { get; set; }
        public int UnionCreated { get; set; }
        public int TaxCreated { get; set; }
        /// <summary>Mục trong bản xem trước không tạo nữa vì đã có hồ sơ (người khác vừa tạo).</summary>
        public int SkippedAlreadyExists { get; set; }
        public int Total => InsuranceCreated + UnionCreated + TaxCreated;
    }

    // ------------------------------------------------------------------
    // Tóm tắt cho FrmPayrollWorkflow (Phần 3/8)
    // ------------------------------------------------------------------
    public sealed class PayrollReadinessSummary
    {
        /// <summary>Số NV có hợp đồng trong kỳ (phạm vi kiểm tra).</summary>
        public int TotalEmployees { get; set; }
        /// <summary>Số NV sẽ được tính (không có vấn đề bỏ qua).</summary>
        public int EligibleEmployees { get; set; }
        /// <summary>Số NV sẽ bị bỏ qua nếu tính ngay.</summary>
        public int SkippedEmployees { get; set; }
        /// <summary>Số NV có cảnh báo (vẫn tính).</summary>
        public int WarningEmployees { get; set; }
        /// <summary>Số vấn đề chặn cả kỳ.</summary>
        public int BlockingIssues { get; set; }
    }
}
