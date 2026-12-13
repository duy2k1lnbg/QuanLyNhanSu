using System;

namespace Bu.CLASS_PAYROLL
{
    public interface IOtComplianceEngine
    {
        OtComplianceSnapshotDto EvaluateCompliance(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal actualHoursMonth,
            decimal actualHoursYtdPrior,
            decimal totalOtPayment,
            decimal standardHourlyRate,
            int? extendedEligible = null,
            int? employeeConsent = null,
            int? notificationFiled = null
        );
    }

    public class OtComplianceEngine : IOtComplianceEngine
    {
        public const decimal MONTHLY_STANDARD_LIMIT = 40.0m;
        public const decimal ANNUAL_STANDARD_LIMIT = 200.0m;
        public const decimal ANNUAL_EXTENDED_LIMIT = 300.0m;

        public OtComplianceSnapshotDto EvaluateCompliance(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal actualHoursMonth,
            decimal actualHoursYtdPrior,
            decimal totalOtPayment,
            decimal standardHourlyRate,
            int? extendedEligible = null,
            int? employeeConsent = null,
            int? notificationFiled = null)
        {
            return EvaluateCompliance(
                idbl, manv, makycong, actualHoursMonth, actualHoursYtdPrior, totalOtPayment, standardHourlyRate,
                extendedEligible, employeeConsent, notificationFiled,
                limits: null,
                otTaxExemptionMode: "TOAN_BO_TRONG_GIOI_HAN",
                ignoreComplianceStatus: false,
                roundingDecimals: 2,
                roundingMode: MidpointRounding.ToEven);
        }

        public OtComplianceSnapshotDto EvaluateCompliance(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal actualHoursMonth,
            decimal actualHoursYtdPrior,
            decimal totalOtPayment,
            decimal standardHourlyRate,
            int? extendedEligible,
            int? employeeConsent,
            int? notificationFiled,
            OtLimits limits,
            string otTaxExemptionMode,
            bool ignoreComplianceStatus,
            int roundingDecimals,
            MidpointRounding roundingMode)
        {
            decimal monthlyLimit = limits?.MonthlyStandardLimit ?? MONTHLY_STANDARD_LIMIT;
            decimal annualLimit = limits?.AnnualStandardLimit ?? ANNUAL_STANDARD_LIMIT;
            decimal annualExtended = limits?.AnnualExtendedLimit ?? ANNUAL_EXTENDED_LIMIT;

            decimal actualHoursYtdTotal = actualHoursYtdPrior + actualHoursMonth;

            // Determine effective annual ceiling
            decimal effectiveAnnualLimit = annualLimit;
            bool isExtendedApproved = extendedEligible == 1 && employeeConsent == 1;
            if (isExtendedApproved)
            {
                effectiveAnnualLimit = annualExtended;
            }

            // Legal monthly hours allowed
            decimal remainingAnnualQuota = Math.Max(0m, effectiveAnnualLimit - actualHoursYtdPrior);
            decimal legalHoursAllowed = Math.Min(actualHoursMonth, Math.Min(monthlyLimit, remainingAnnualQuota));
            decimal excessHours = Math.Max(0m, actualHoursMonth - legalHoursAllowed);

            // Compliance status evaluation (D9: hỗ trợ chế độ chỉ cảnh báo vượt giờ, không đòi cờ đồng ý/thông báo)
            string status;
            if (ignoreComplianceStatus)
            {
                status = (actualHoursMonth > monthlyLimit || actualHoursYtdTotal > annualLimit)
                    ? "EXCEEDED_LEGAL_CAP"
                    : "COMPLIANT";
            }
            else if (actualHoursMonth > monthlyLimit || actualHoursYtdTotal > effectiveAnnualLimit)
            {
                status = "EXCEEDED_LEGAL_CAP";
            }
            else if (actualHoursYtdTotal > annualLimit && (!extendedEligible.HasValue || !employeeConsent.HasValue))
            {
                status = "INSUFFICIENT_DATA";
            }
            else if (actualHoursYtdTotal > annualLimit && !isExtendedApproved)
            {
                status = "UNAPPROVED_EXTENSION";
            }
            else if (actualHoursYtdTotal > annualLimit && (notificationFiled == 0 || !notificationFiled.HasValue))
            {
                status = "UNNOTIFIED_EXTENSION";
            }
            else
            {
                status = "COMPLIANT";
            }

            // D4a: Hỗ trợ 2 chế độ miễn thuế OT qua cột chính sách CACH_MIEN_THUE_OT:
            //   - TOAN_BO_TRONG_GIOI_HAN (mặc định giữ nguyên hành vi cũ): miễn toàn bộ phần tiền OT trong giới hạn giờ hợp pháp.
            //   - CHI_PHAN_CHENH_LECH: chỉ miễn phần trả cao hơn lương giờ bình thường (premium = legalPayment - legalHours * standardHourlyRate).
            decimal legalAllowedPayment = 0m;
            decimal exemptPayment = 0m;
            decimal taxableExcess = 0m;

            if (actualHoursMonth > 0m && totalOtPayment > 0m)
            {
                decimal legalRatio = legalHoursAllowed / actualHoursMonth;
                legalAllowedPayment = Money.Round(totalOtPayment * legalRatio, roundingDecimals, roundingMode);

                if (string.Equals(otTaxExemptionMode, "CHI_PHAN_CHENH_LECH", StringComparison.OrdinalIgnoreCase))
                {
                    decimal basePayForLegalHours = Money.Round(legalHoursAllowed * standardHourlyRate, roundingDecimals, roundingMode);
                    exemptPayment = Math.Max(0m, Math.Min(legalAllowedPayment, legalAllowedPayment - basePayForLegalHours));
                }
                else
                {
                    exemptPayment = legalAllowedPayment;
                }
                taxableExcess = Math.Max(0m, totalOtPayment - exemptPayment);
            }

            return new OtComplianceSnapshotDto
            {
                IDBL = idbl,
                MANV = manv,
                MAKYCONG = makycong,
                MONTHLY_STANDARD_LIMIT = monthlyLimit,
                ANNUAL_STANDARD_LIMIT = annualLimit,
                ANNUAL_EXTENDED_LIMIT = annualExtended,
                ACTUAL_HOURS_MONTH = actualHoursMonth,
                ACTUAL_HOURS_YTD = actualHoursYtdTotal,
                LEGAL_HOURS_MONTH = legalHoursAllowed,
                EXCESS_HOURS_MONTH = excessHours,
                EXTENDED_ELIGIBLE = extendedEligible,
                EMPLOYEE_CONSENT = employeeConsent,
                NOTIFICATION_FILED = notificationFiled,
                COMPLIANCE_STATUS = status,
                TOTAL_OT_PAYMENT = totalOtPayment,
                LEGAL_ALLOWED_PAYMENT = legalAllowedPayment,
                EXEMPT_OT_PAYMENT = exemptPayment,
                TAXABLE_EXCESS_PAYMENT = taxableExcess
            };
        }
    }
}
