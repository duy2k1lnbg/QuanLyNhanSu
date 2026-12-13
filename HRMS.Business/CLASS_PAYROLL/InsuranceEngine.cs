using System;

namespace Bu.CLASS_PAYROLL
{
    public interface IInsuranceEngine
    {
        PayrollInsuranceTraceDto CalculateInsurance(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal contractualBaseSalary,
            InsurancePolicyDto policy,
            InsuranceRegionDto region,
            EmployeeInsuranceProfileDto profile
        );
    }

    public class InsuranceEngine : IInsuranceEngine
    {
        public PayrollInsuranceTraceDto CalculateInsurance(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal contractualBaseSalary,
            InsurancePolicyDto policy,
            InsuranceRegionDto region,
            EmployeeInsuranceProfileDto profile)
        {
            return CalculateInsurance(idbl, manv, makycong, contractualBaseSalary, policy, region, profile, 2, MidpointRounding.ToEven);
        }

        public PayrollInsuranceTraceDto CalculateInsurance(
            decimal idbl,
            decimal manv,
            decimal makycong,
            decimal contractualBaseSalary,
            InsurancePolicyDto policy,
            InsuranceRegionDto region,
            EmployeeInsuranceProfileDto profile,
            int roundingDecimals,
            MidpointRounding roundingMode)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            if (region == null) throw new ArgumentNullException(nameof(region));
            if (profile == null) throw new ArgumentNullException(nameof(profile));

            decimal rawBase = profile.LUONG_DONG_BHXH_RIENG ?? contractualBaseSalary;

            // Regional minimum wage floor (Law on Social Insurance 2024 Art 31)
            decimal floor = region.LUONG_TOI_THIEU_THANG * region.HE_SO_SAN_DOANH_NGHIEP;

            // Statutory caps: 20x reference salary for BHXH/BHYT/TNLD, 20x regional minimum for BHTN
            decimal capBhxh = policy.AP_DUNG_TRAN_BHXH_BHYT == 1 ? 20.0m * policy.MUC_THAM_CHIEU : decimal.MaxValue;
            decimal capBhtn = policy.AP_DUNG_TRAN_BHTN == 1 ? 20.0m * region.LUONG_TOI_THIEU_THANG : decimal.MaxValue;

            decimal clampedBhxhBase = Math.Min(Math.Max(rawBase, floor), capBhxh);
            decimal clampedBhtnBase = Math.Min(Math.Max(rawBase, floor), capBhtn);

            // D3c: Tách căn cứ BHYT và TNLĐ-BNN khỏi cờ THAM_GIA_BHXH để người chỉ đóng BHYT không bị 0.
            decimal appliedBaseBhxh = (profile.THAM_GIA_BHXH == 1) ? clampedBhxhBase : 0m;
            decimal appliedBaseBhyt = (profile.THAM_GIA_BHYT == 1) ? clampedBhxhBase : 0m;
            decimal appliedBaseTnld = (profile.THAM_GIA_TNLD_BNN == 1) ? clampedBhxhBase : 0m;
            decimal appliedBaseBhtn = (profile.THAM_GIA_BHTN == 1) ? clampedBhtnBase : 0m;

            // Employee Deductions
            decimal tienBhxhNld = profile.THAM_GIA_BHXH == 1 ? Money.Round(appliedBaseBhxh * policy.TY_LE_BHXH_NLD, roundingDecimals, roundingMode) : 0m;
            decimal tienBhytNld = profile.THAM_GIA_BHYT == 1 ? Money.Round(appliedBaseBhyt * policy.TY_LE_BHYT_NLD, roundingDecimals, roundingMode) : 0m;
            decimal tienBhtnNld = profile.THAM_GIA_BHTN == 1 ? Money.Round(appliedBaseBhtn * policy.TY_LE_BHTN_NLD, roundingDecimals, roundingMode) : 0m;
            decimal tongBhNld = tienBhxhNld + tienBhytNld + tienBhtnNld;

            // Employer Contributions (Decree 158/2025 & Decree 58/2020)
            decimal tienBhxhNsdld = profile.THAM_GIA_BHXH == 1 ? Money.Round(appliedBaseBhxh * policy.TY_LE_BHXH_NSDLD, roundingDecimals, roundingMode) : 0m;
            decimal tienBhytNsdld = profile.THAM_GIA_BHYT == 1 ? Money.Round(appliedBaseBhyt * policy.TY_LE_BHYT_NSDLD, roundingDecimals, roundingMode) : 0m;
            decimal tienBhtnNsdld = profile.THAM_GIA_BHTN == 1 ? Money.Round(appliedBaseBhtn * policy.TY_LE_BHTN_NSDLD, roundingDecimals, roundingMode) : 0m;

            decimal tyLeTnld = profile.HUONG_TY_LE_TNLD_UU_DAI == 1 ? policy.TY_LE_TNLD_BNN_UU_DAI : policy.TY_LE_TNLD_BNN_NSDLD;
            decimal tienTnldNsdld = profile.THAM_GIA_TNLD_BNN == 1 ? Money.Round(appliedBaseTnld * tyLeTnld, roundingDecimals, roundingMode) : 0m;
            decimal tongBhNsdld = tienBhxhNsdld + tienBhytNsdld + tienBhtnNsdld + tienTnldNsdld;

            return new PayrollInsuranceTraceDto
            {
                IDBL = idbl,
                MANV = manv,
                MAKYCONG = makycong,
                POLICY_BHXH_ID = policy.ID,
                PROFILE_BH_ID = profile.ID,
                MUC_THAM_CHIEU = policy.MUC_THAM_CHIEU,
                VUNG_LUONG = region.VUNG_LUONG,
                LUONG_TOI_THIEU_VUNG = region.LUONG_TOI_THIEU_THANG,
                LUONG_DONG_BHXH_GOC = rawBase,
                LUONG_DONG_BHXH_AP_DUNG = appliedBaseBhxh,
                LUONG_DONG_BHTN_AP_DUNG = appliedBaseBhtn,
                TY_LE_BHXH_NLD = policy.TY_LE_BHXH_NLD,
                TIEN_BHXH_NLD = tienBhxhNld,
                TY_LE_BHYT_NLD = policy.TY_LE_BHYT_NLD,
                TIEN_BHYT_NLD = tienBhytNld,
                TY_LE_BHTN_NLD = policy.TY_LE_BHTN_NLD,
                TIEN_BHTN_NLD = tienBhtnNld,
                TONG_BH_NLD = tongBhNld,
                TY_LE_BHXH_NSDLD = policy.TY_LE_BHXH_NSDLD,
                TIEN_BHXH_NSDLD = tienBhxhNsdld,
                TY_LE_BHYT_NSDLD = policy.TY_LE_BHYT_NSDLD,
                TIEN_BHYT_NSDLD = tienBhytNsdld,
                TY_LE_BHTN_NSDLD = policy.TY_LE_BHTN_NSDLD,
                TIEN_BHTN_NSDLD = tienBhtnNsdld,
                TY_LE_TNLD_BNN_NSDLD = tyLeTnld,
                TIEN_TNLD_BNN_NSDLD = tienTnldNsdld,
                TONG_BH_NSDLD = tongBhNsdld
            };
        }
    }
}
