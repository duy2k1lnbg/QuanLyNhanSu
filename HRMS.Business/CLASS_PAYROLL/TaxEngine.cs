using System;
using System.Collections.Generic;
using System.Linq;

namespace Bu.CLASS_PAYROLL
{
    public class TaxCalculationResult
    {
        public decimal TotalTax { get; set; }
        public decimal GrossTaxableIncome { get; set; }
        public decimal PersonalDeduction { get; set; }
        public decimal DependentDeduction { get; set; }
        public decimal InsuranceDeduction { get; set; }
        public decimal TotalDeductions { get; set; }
        public decimal TaxableAssessableIncome { get; set; }
        public List<PayrollTaxTraceDto> BracketTraces { get; set; } = new List<PayrollTaxTraceDto>();
    }

    public interface ITaxEngine
    {
        TaxCalculationResult CalculateMonthlyTax(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal grossTaxableIncome,
            int dependentCount,
            decimal insuranceDeduction,
            TaxPolicyDto policy,
            List<TaxBracketDto> brackets,
            bool isResident = true
        );
    }

    public class TaxEngine : ITaxEngine
    {
        public TaxCalculationResult CalculateMonthlyTax(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal grossTaxableIncome,
            int dependentCount,
            decimal insuranceDeduction,
            TaxPolicyDto policy,
            List<TaxBracketDto> brackets,
            bool isResident = true)
        {
            return CalculateMonthlyTax(
                idbl, manv, makycong, grossTaxableIncome, dependentCount, insuranceDeduction,
                policy, brackets, isResident,
                withholdingMethod: null,
                hasCommitment08: false,
                nonResidentTaxRate: policy?.THUE_SUAT_KHONG_CU_TRU ?? 0.20m,
                roundingDecimals: 2,
                roundingMode: MidpointRounding.ToEven);
        }

        public TaxCalculationResult CalculateMonthlyTax(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal grossTaxableIncome,
            int dependentCount,
            decimal insuranceDeduction,
            TaxPolicyDto policy,
            List<TaxBracketDto> brackets,
            bool isResident,
            string withholdingMethod,
            bool hasCommitment08,
            decimal nonResidentTaxRate,
            int roundingDecimals,
            MidpointRounding roundingMode)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            if (brackets == null || brackets.Count == 0) throw new ArgumentNullException(nameof(brackets));

            // 1. Cá nhân không cư trú (D4c): không áp giảm trừ gia cảnh/bảo hiểm, thuế suất cố định lấy từ chính sách (mặc định 20%)
            if (!isResident || string.Equals(withholdingMethod, "KHONG_CU_TRU", StringComparison.OrdinalIgnoreCase))
            {
                decimal taxable = Math.Max(0m, grossTaxableIncome);
                decimal rate = nonResidentTaxRate > 0m ? nonResidentTaxRate : (policy.THUE_SUAT_KHONG_CU_TRU ?? 0.20m);
                return new TaxCalculationResult
                {
                    GrossTaxableIncome = grossTaxableIncome,
                    PersonalDeduction = 0m,
                    DependentDeduction = 0m,
                    InsuranceDeduction = 0m,
                    TotalDeductions = 0m,
                    TaxableAssessableIncome = taxable,
                    TotalTax = Money.Round(taxable * rate, roundingDecimals, roundingMode)
                };
            }

            // 2. Hợp đồng dưới 3 tháng / thử việc: khấu trừ 10% tại nguồn từ ngưỡng trở lên trừ khi có cam kết 08 (D4b)
            if (string.Equals(withholdingMethod, "KHAU_TRU_10", StringComparison.OrdinalIgnoreCase))
            {
                decimal threshold = policy.NGUONG_KHAU_TRU_10 ?? 2000000m;
                decimal rate10 = policy.THUE_SUAT_KHAU_TRU_10 ?? 0.10m;
                decimal taxable = Math.Max(0m, grossTaxableIncome);
                decimal tax = (!hasCommitment08 && taxable >= threshold)
                    ? Money.Round(taxable * rate10, roundingDecimals, roundingMode)
                    : 0m;
                return new TaxCalculationResult
                {
                    GrossTaxableIncome = grossTaxableIncome,
                    PersonalDeduction = 0m,
                    DependentDeduction = 0m,
                    InsuranceDeduction = 0m,
                    TotalDeductions = 0m,
                    TaxableAssessableIncome = taxable,
                    TotalTax = tax
                };
            }

            // 3. Cá nhân cư trú, hợp đồng từ 3 tháng trở lên: biểu lũy tiến từng phần
            var result = new TaxCalculationResult
            {
                GrossTaxableIncome = grossTaxableIncome,
                PersonalDeduction = policy.GIAM_TRU_BAN_THAN_THANG,
                DependentDeduction = dependentCount * policy.GIAM_TRU_PHU_THUOC_THANG,
                InsuranceDeduction = insuranceDeduction
            };

            result.TotalDeductions = result.PersonalDeduction + result.DependentDeduction + result.InsuranceDeduction;
            result.TaxableAssessableIncome = Math.Max(0m, grossTaxableIncome - result.TotalDeductions);

            if (result.TaxableAssessableIncome <= 0m)
            {
                result.TotalTax = 0m;
                return result;
            }

            decimal totalTax = 0m;
            var orderedBrackets = brackets.OrderBy(b => b.BAC_THUE).ToList();

            foreach (var b in orderedBrackets)
            {
                decimal canDuoi = b.CAN_DUOI;
                decimal canTren = b.CAN_TREN ?? decimal.MaxValue;

                if (result.TaxableAssessableIncome > canDuoi)
                {
                    decimal incomeInBracket = Math.Min(result.TaxableAssessableIncome, canTren) - canDuoi;
                    decimal taxInBracket = Money.Round(incomeInBracket * b.THUE_SUAT, roundingDecimals, roundingMode);
                    totalTax += taxInBracket;

                    result.BracketTraces.Add(new PayrollTaxTraceDto
                    {
                        IDBL = idbl,
                        MANV = manv,
                        MAKYCONG = makycong,
                        POLICY_THUE_ID = policy.ID,
                        BAC_THUE = b.BAC_THUE,
                        CAN_DUOI = canDuoi,
                        CAN_TREN = b.CAN_TREN,
                        THU_NHAP_CHIU_THUE_BAC = incomeInBracket,
                        THUE_SUAT = b.THUE_SUAT,
                        TIEN_THUE_BAC = taxInBracket
                    });
                }
            }

            result.TotalTax = totalTax;
            return result;
        }
    }
}
