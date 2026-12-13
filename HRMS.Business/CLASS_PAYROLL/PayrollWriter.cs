using DA;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity;
using System.Linq;
using System.Text;

namespace Bu.CLASS_PAYROLL
{
    public sealed class CalculatedEmployeeRecord
    {
        public EmployeePeriodData Employee { get; set; }
        public PayrollCalculationResult Result { get; set; }
        public EmployeeInsuranceProfileDto InsuranceProfile { get; set; }
        public EmployeeUnionProfileDto UnionProfile { get; set; }
        public EmployeeTaxProfileDto TaxProfile { get; set; }
        public int DependentCount { get; set; }
    }

    public sealed class DeletedSlipSummary
    {
        public decimal IDBL { get; set; }
        public decimal MANV { get; set; }
        public decimal? THUC_LINH { get; set; }
        public decimal? RUN_ID { get; set; }
    }

    /// <summary>
    /// Bộ ghi bảng lương theo lô (Phần 4 §6.5):
    /// - Dùng <c>SEQ_BANGLUONG</c> (V1_51) thay vì <c>MAX(IDBL)+1</c> từng dòng;
    /// - Cấp phát trước dãy sequence theo lô (<c>CONNECT BY LEVEL</c>);
    /// - Xóa các bảng con theo cụm <c>IDBL IN (...)</c>;
    /// - Chèn/cập nhật bằng ODP.NET <c>ArrayBindCount</c>.
    /// </summary>
    public sealed class PayrollWriter
    {
        private const int DeleteChunkSize = 500;
        private const int ArrayBindChunkSize = 500;

        private sealed class ExistingSlipRow
        {
            public decimal IDBL { get; set; }
            public decimal MANV { get; set; }
            public decimal? THUC_LINH { get; set; }
            public decimal? RUN_ID { get; set; }
        }

        public List<DeletedSlipSummary> WriteBatch(
            MyEntities db,
            DbContextTransaction tx,
            decimal makycong,
            decimal runId,
            decimal inputRev,
            decimal publishRev,
            PeriodPolicies policies,
            IList<CalculatedEmployeeRecord> calculated,
            ISet<decimal> skippedManvs)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));
            if (policies == null) throw new ArgumentNullException(nameof(policies));

            var conn = (OracleConnection)db.Database.Connection;
            if (conn.State != ConnectionState.Open) conn.Open();
            var oracleTx = tx?.UnderlyingTransaction as OracleTransaction;

            // 1. Đọc toàn bộ phiếu hiện có của kỳ trong 1 truy vấn
            var existingSlips = db.Database.SqlQuery<ExistingSlipRow>(
                "SELECT IDBL, MANV, THUC_LINH, RUN_ID FROM TB_BANGLUONG WHERE MAKYCONG = :p0",
                new OracleParameter("p0", makycong)).ToList();
            var existingByManv = existingSlips.ToDictionary(s => s.MANV);

            // 2. Xác định phiếu của nhân viên bị bỏ qua cần xóa hẳn + phiếu tính lại cần xóa bảng con
            var skippedSlips = skippedManvs != null && skippedManvs.Count > 0
                ? existingSlips.Where(s => skippedManvs.Contains(s.MANV)).ToList()
                : new List<ExistingSlipRow>();

            var toUpdate = new List<CalculatedEmployeeRecord>();
            var toInsert = new List<CalculatedEmployeeRecord>();

            foreach (var rec in calculated)
            {
                if (existingByManv.TryGetValue(rec.Employee.Manv, out var ex))
                {
                    rec.Result.IDBL = ex.IDBL;
                    toUpdate.Add(rec);
                }
                else
                {
                    toInsert.Add(rec);
                }
            }

            // 3. Xóa bảng con cho cả nhóm bị bỏ qua + nhóm cập nhật theo lô
            var allChildDeleteIds = skippedSlips.Select(s => s.IDBL)
                .Concat(toUpdate.Select(u => u.Result.IDBL))
                .Distinct()
                .ToList();

            if (allChildDeleteIds.Count > 0)
            {
                DeleteChildTablesBulk(db, allChildDeleteIds);
            }

            // Xóa dòng master của nhân viên bị bỏ qua
            if (skippedSlips.Count > 0)
            {
                DeleteMasterSlipsBulk(db, skippedSlips.Select(s => s.IDBL).ToList());
            }

            // 4. Cấp IDBL mới từ SEQ_BANGLUONG theo lô (hoặc fallback nếu DB chưa chạy V1_51)
            if (toInsert.Count > 0)
            {
                var newIds = AllocateIdblBatch(db, toInsert.Count);
                for (int i = 0; i < toInsert.Count; i++)
                {
                    toInsert[i].Result.IDBL = newIds[i];
                }
            }

            // 5. Cập nhật & chèn TB_BANGLUONG theo lô (ArrayBindCount)
            if (toUpdate.Count > 0)
            {
                UpdateMasterBatch(conn, oracleTx, toUpdate, policies, runId, inputRev, publishRev);
            }
            if (toInsert.Count > 0)
            {
                InsertMasterBatch(conn, oracleTx, toInsert, policies, runId, inputRev, publishRev);
            }

            // 6. Chèn toàn bộ bảng con (CT, CT_SOURCE, OT_COMPLIANCE, BAOHIEM, CONG_DOAN, THUE_CT) theo lô
            if (calculated.Count > 0)
            {
                InsertDetailItemsAndSourcesBatch(db, conn, oracleTx, calculated);
                InsertOtComplianceBatch(db, conn, oracleTx, calculated);
                InsertInsuranceTraceBatch(db, conn, oracleTx, calculated);
                InsertUnionTraceBatch(db, conn, oracleTx, calculated);
                InsertTaxTracesBatch(db, conn, oracleTx, calculated);
            }

            return skippedSlips.Select(s => new DeletedSlipSummary
            {
                IDBL = s.IDBL,
                MANV = s.MANV,
                THUC_LINH = s.THUC_LINH,
                RUN_ID = s.RUN_ID
            }).ToList();
        }

        private static List<decimal> AllocateIdblBatch(MyEntities db, int count)
        {
            if (count <= 0) return new List<decimal>();
            bool hasSeq = db.Database.SqlQuery<int>(
                "SELECT COUNT(*) FROM USER_SEQUENCES WHERE SEQUENCE_NAME = 'SEQ_BANGLUONG'").FirstOrDefault() > 0;
            if (hasSeq)
            {
                return AllocateSequenceBatch(db, "SEQ_BANGLUONG", count);
            }

            decimal next = db.Database.SqlQuery<decimal>("SELECT NVL(MAX(IDBL), 0) + 1 FROM TB_BANGLUONG").First();
            var ids = new List<decimal>(count);
            for (int i = 0; i < count; i++) ids.Add(next + i);
            return ids;
        }

        private static List<decimal> AllocateSequenceBatch(MyEntities db, string seqName, int count)
        {
            if (count <= 0) return new List<decimal>();
            return db.Database.SqlQuery<decimal>(
                $"SELECT {seqName}.NEXTVAL FROM DUAL CONNECT BY LEVEL <= :p0",
                new OracleParameter("p0", count)).ToList();
        }

        private static void DeleteChildTablesBulk(MyEntities db, List<decimal> idbls)
        {
            foreach (var chunk in Chunk(idbls, DeleteChunkSize))
            {
                string inSql = BuildInClause(chunk, out var p1);
                db.Database.ExecuteSqlCommand($"DELETE FROM TB_BANGLUONG_THUE_CT WHERE IDBL IN ({inSql})", CloneParams(p1));
                db.Database.ExecuteSqlCommand($"DELETE FROM TB_BANGLUONG_CONG_DOAN WHERE IDBL IN ({inSql})", CloneParams(p1));
                db.Database.ExecuteSqlCommand($"DELETE FROM TB_BANGLUONG_BAOHIEM WHERE IDBL IN ({inSql})", CloneParams(p1));
                db.Database.ExecuteSqlCommand($"DELETE FROM TB_BANGLUONG_OT_COMPLIANCE WHERE IDBL IN ({inSql})", CloneParams(p1));
                db.Database.ExecuteSqlCommand($"DELETE FROM TB_BANGLUONG_CT_SOURCE WHERE IDBLCT IN (SELECT IDBLCT FROM TB_BANGLUONG_CT WHERE IDBL IN ({inSql}))", CloneParams(p1));
                db.Database.ExecuteSqlCommand($"DELETE FROM TB_BANGLUONG_CT WHERE IDBL IN ({inSql})", CloneParams(p1));
            }
        }

        private static void DeleteMasterSlipsBulk(MyEntities db, List<decimal> idbls)
        {
            foreach (var chunk in Chunk(idbls, DeleteChunkSize))
            {
                string inSql = BuildInClause(chunk, out var p1);
                db.Database.ExecuteSqlCommand($"DELETE FROM TB_BANGLUONG WHERE IDBL IN ({inSql})", p1);
            }
        }

        private static void UpdateMasterBatch(
            OracleConnection conn,
            OracleTransaction tx,
            List<CalculatedEmployeeRecord> items,
            PeriodPolicies policies,
            decimal runId,
            decimal inputRev,
            decimal publishRev)
        {
            const string sql = @"
                UPDATE TB_BANGLUONG
                SET CONG_CHUAN = :p0, CONG_THUCTE = :p1, CONG_LAMNGAY = :p2, CONG_LAMDEM = :p3, TONG_CONG = :p4,
                    DAILY_RATE = :p5, DAILY_ALLOWANCE = :p6, LUONG_CONG_THUCTE = :p7, PHUCAP_CONG_THUCTE = :p8,
                    TIEN_TANGCA = :p9, TIEN_CHUYENCAN = :p10, TIEN_AN_CA = :p11, KHOAN_CONG_KHAC = :p12,
                    TIEN_BHXH_TRICH = :p13, TIEN_TAMUNG = :p14, KHOAN_TRU_KHAC = :p15, THUC_LINH = :p16,
                    LUONG_BHXH = :p17, TIEN_BHXH = :p18, TIEN_BHYT = :p19, TIEN_BHTN = :p20,
                    TIEN_CONG_DOAN = :p21, THUE_TNCN = :p22, HOAN_THUE = :p23, IS_LEGACY = 0, TRANG_THAI = 'CALCULATED',
                    POLICY_LUONG_ID = :p24, POLICY_BHXH_ID = :p25, POLICY_CONGDOAN_ID = :p26, POLICY_THUE_ID = :p27,
                    PROFILE_BH_ID = :p28, PROFILE_CD_ID = :p29, PROFILE_THUE_ID = :p30, VUNG_LUONG = :p31,
                    LUONG_TOI_THIEU_VUNG = :p32, MUC_THAM_CHIEU_BH = :p33, LUONG_DONG_BHXH = :p34,
                    TIEN_BHYT_NLD = :p35, TIEN_BHTN_NLD = :p36, TIEN_BHXH_NSDLD = :p37, TIEN_BHYT_NSDLD = :p38,
                    TIEN_BHTN_NSDLD = :p39, TIEN_TNLD_BNN_NSDLD = :p40, TIEN_DOAN_PHI_NLD = :p41,
                    TIEN_KINH_PHI_CD_NSDLD = :p42, SO_NGUOI_PHU_THUOC = :p43, GIAM_TRU_BAN_THAN = :p44,
                    GIAM_TRU_PHU_THUOC = :p45, GIAM_TRU_BAO_HIEM = :p46, TONG_THU_NHAP_CHIU_THUE = :p47,
                    THU_NHAP_TINH_THUE = :p48, TONG_CHI_PHI_NSDLD = :p49, RUN_ID = :p50,
                    CONG_INPUT_REV_AT_CALC = :p51, CONG_PUBLISH_REV_AT_CALC = :p52, CALCULATED_AT = SYSTIMESTAMP
                WHERE IDBL = :p53";

            foreach (var chunk in Chunk(items, ArrayBindChunkSize))
            {
                using (var cmd = CreateArrayCommand(conn, tx, sql, chunk.Count))
                {
                    AddDec(cmd, "p0", chunk, r => r.Result.CongChuan);
                    AddDec(cmd, "p1", chunk, r => r.Result.CongThucTe);
                    AddDec(cmd, "p2", chunk, r => r.Result.CongLamNgay);
                    AddDec(cmd, "p3", chunk, r => r.Result.CongLamDem);
                    AddDec(cmd, "p4", chunk, r => r.Result.TongCong);
                    AddDec(cmd, "p5", chunk, r => r.Result.DailyRate);
                    AddDec(cmd, "p6", chunk, r => r.Result.DailyAllowance);
                    AddDec(cmd, "p7", chunk, r => r.Result.LuongCongThucTe);
                    AddDec(cmd, "p8", chunk, r => r.Result.PhuCapCongThucTe);
                    AddDec(cmd, "p9", chunk, r => r.Result.TienTangCa);
                    AddDec(cmd, "p10", chunk, r => r.Result.TienChuyenCan);
                    AddDec(cmd, "p11", chunk, r => r.Result.TienAnCa);
                    AddDec(cmd, "p12", chunk, r => r.Result.KhoanCongKhac);
                    AddDec(cmd, "p13", chunk, r => r.Result.InsuranceEmployee);
                    AddDec(cmd, "p14", chunk, r => r.Result.TienTamUng);
                    AddDec(cmd, "p15", chunk, r => r.Result.KhoanTruKhac);
                    AddDec(cmd, "p16", chunk, r => r.Result.NetPay);
                    AddDec(cmd, "p17", chunk, r => r.Result.InsuranceTrace.LUONG_DONG_BHXH_AP_DUNG);
                    AddDec(cmd, "p18", chunk, r => r.Result.InsuranceTrace.TIEN_BHXH_NLD);
                    AddDec(cmd, "p19", chunk, r => r.Result.InsuranceTrace.TIEN_BHYT_NLD);
                    AddDec(cmd, "p20", chunk, r => r.Result.InsuranceTrace.TIEN_BHTN_NLD);
                    AddDec(cmd, "p21", chunk, r => r.Result.UnionEmployee);
                    AddDec(cmd, "p22", chunk, r => r.Result.TaxWithheld);
                    AddDec(cmd, "p23", chunk, r => 0m);
                    AddDec(cmd, "p24", chunk, r => policies.SalaryPolicy.ID);
                    AddDec(cmd, "p25", chunk, r => policies.InsurancePolicy.ID);
                    AddDec(cmd, "p26", chunk, r => policies.UnionPolicy.ID);
                    AddDec(cmd, "p27", chunk, r => policies.TaxPolicy.ID);
                    AddDec(cmd, "p28", chunk, r => r.InsuranceProfile.ID);
                    AddDec(cmd, "p29", chunk, r => r.UnionProfile.ID);
                    AddDec(cmd, "p30", chunk, r => r.TaxProfile.ID);
                    AddDec(cmd, "p31", chunk, r => r.InsuranceProfile.VUNG_LUONG);
                    AddDec(cmd, "p32", chunk, r => r.Result.InsuranceTrace.LUONG_TOI_THIEU_VUNG);
                    AddDec(cmd, "p33", chunk, r => policies.InsurancePolicy.MUC_THAM_CHIEU);
                    AddDec(cmd, "p34", chunk, r => r.Result.InsuranceTrace.LUONG_DONG_BHXH_AP_DUNG);
                    AddDec(cmd, "p35", chunk, r => r.Result.InsuranceTrace.TIEN_BHYT_NLD);
                    AddDec(cmd, "p36", chunk, r => r.Result.InsuranceTrace.TIEN_BHTN_NLD);
                    AddDec(cmd, "p37", chunk, r => r.Result.InsuranceTrace.TIEN_BHXH_NSDLD);
                    AddDec(cmd, "p38", chunk, r => r.Result.InsuranceTrace.TIEN_BHYT_NSDLD);
                    AddDec(cmd, "p39", chunk, r => r.Result.InsuranceTrace.TIEN_BHTN_NSDLD);
                    AddDec(cmd, "p40", chunk, r => r.Result.InsuranceTrace.TIEN_TNLD_BNN_NSDLD);
                    AddDec(cmd, "p41", chunk, r => r.Result.UnionEmployee);
                    AddDec(cmd, "p42", chunk, r => r.Result.UnionEmployer);
                    AddDec(cmd, "p43", chunk, r => r.DependentCount);
                    AddDec(cmd, "p44", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.PersonalDeduction : policies.TaxPolicy.GIAM_TRU_BAN_THAN_THANG);
                    AddDec(cmd, "p45", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.DependentDeduction : r.DependentCount * policies.TaxPolicy.GIAM_TRU_PHU_THUOC_THANG);
                    AddDec(cmd, "p46", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.InsuranceDeduction : r.Result.InsuranceEmployee);
                    AddDec(cmd, "p47", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.GrossTaxableIncome : r.Result.GrossEarnings);
                    AddDec(cmd, "p48", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.TaxableAssessableIncome : 0m);
                    AddDec(cmd, "p49", chunk, r => r.Result.TotalEmployerCost);
                    AddDec(cmd, "p50", chunk, r => runId);
                    AddDec(cmd, "p51", chunk, r => inputRev);
                    AddDec(cmd, "p52", chunk, r => publishRev);
                    AddDec(cmd, "p53", chunk, r => r.Result.IDBL);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertMasterBatch(
            OracleConnection conn,
            OracleTransaction tx,
            List<CalculatedEmployeeRecord> items,
            PeriodPolicies policies,
            decimal runId,
            decimal inputRev,
            decimal publishRev)
        {
            const string sql = @"
                INSERT INTO TB_BANGLUONG (
                    IDBL, MANV, MAKYCONG, THANG, NAM,
                    CONG_CHUAN, CONG_THUCTE, CONG_LAMNGAY, CONG_LAMDEM, TONG_CONG,
                    DAILY_RATE, DAILY_ALLOWANCE, LUONG_CONG_THUCTE, PHUCAP_CONG_THUCTE,
                    TIEN_TANGCA, TIEN_CHUYENCAN, TIEN_AN_CA, KHOAN_CONG_KHAC,
                    TIEN_BHXH_TRICH, TIEN_TAMUNG, KHOAN_TRU_KHAC, THUC_LINH,
                    LUONG_BHXH, TIEN_BHXH, TIEN_BHYT, TIEN_BHTN, TIEN_CONG_DOAN,
                    THUE_TNCN, HOAN_THUE, IS_LEGACY, TRANG_THAI,
                    POLICY_LUONG_ID, POLICY_BHXH_ID, POLICY_CONGDOAN_ID, POLICY_THUE_ID,
                    PROFILE_BH_ID, PROFILE_CD_ID, PROFILE_THUE_ID, VUNG_LUONG,
                    LUONG_TOI_THIEU_VUNG, MUC_THAM_CHIEU_BH, LUONG_DONG_BHXH,
                    TIEN_BHYT_NLD, TIEN_BHTN_NLD, TIEN_BHXH_NSDLD, TIEN_BHYT_NSDLD,
                    TIEN_BHTN_NSDLD, TIEN_TNLD_BNN_NSDLD, TIEN_DOAN_PHI_NLD,
                    TIEN_KINH_PHI_CD_NSDLD, SO_NGUOI_PHU_THUOC, GIAM_TRU_BAN_THAN,
                    GIAM_TRU_PHU_THUOC, GIAM_TRU_BAO_HIEM, TONG_THU_NHAP_CHIU_THUE,
                    THU_NHAP_TINH_THUE, TONG_CHI_PHI_NSDLD, RUN_ID,
                    CONG_INPUT_REV_AT_CALC, CONG_PUBLISH_REV_AT_CALC, CALCULATED_AT
                ) VALUES (
                    :p0, :p1, :p2, :p3, :p4,
                    :p5, :p6, :p7, :p8, :p9,
                    :p10, :p11, :p12, :p13,
                    :p14, :p15, :p16, :p17,
                    :p18, :p19, :p20, :p21,
                    :p22, :p23, :p24, :p25, :p26,
                    :p27, :p28, 0, 'CALCULATED',
                    :p29, :p30, :p31, :p32,
                    :p33, :p34, :p35, :p36,
                    :p37, :p38, :p39,
                    :p40, :p41, :p42, :p43,
                    :p44, :p45, :p46,
                    :p47, :p48, :p49,
                    :p50, :p51, :p52,
                    :p53, :p54, :p55,
                    :p56, :p57, SYSTIMESTAMP
                )";

            foreach (var chunk in Chunk(items, ArrayBindChunkSize))
            {
                using (var cmd = CreateArrayCommand(conn, tx, sql, chunk.Count))
                {
                    AddDec(cmd, "p0", chunk, r => r.Result.IDBL);
                    AddDec(cmd, "p1", chunk, r => r.Result.MANV);
                    AddDec(cmd, "p2", chunk, r => r.Result.MAKYCONG);
                    AddDec(cmd, "p3", chunk, r => (int)(r.Result.MAKYCONG % 100));
                    AddDec(cmd, "p4", chunk, r => (int)(r.Result.MAKYCONG / 100));
                    AddDec(cmd, "p5", chunk, r => r.Result.CongChuan);
                    AddDec(cmd, "p6", chunk, r => r.Result.CongThucTe);
                    AddDec(cmd, "p7", chunk, r => r.Result.CongLamNgay);
                    AddDec(cmd, "p8", chunk, r => r.Result.CongLamDem);
                    AddDec(cmd, "p9", chunk, r => r.Result.TongCong);
                    AddDec(cmd, "p10", chunk, r => r.Result.DailyRate);
                    AddDec(cmd, "p11", chunk, r => r.Result.DailyAllowance);
                    AddDec(cmd, "p12", chunk, r => r.Result.LuongCongThucTe);
                    AddDec(cmd, "p13", chunk, r => r.Result.PhuCapCongThucTe);
                    AddDec(cmd, "p14", chunk, r => r.Result.TienTangCa);
                    AddDec(cmd, "p15", chunk, r => r.Result.TienChuyenCan);
                    AddDec(cmd, "p16", chunk, r => r.Result.TienAnCa);
                    AddDec(cmd, "p17", chunk, r => r.Result.KhoanCongKhac);
                    AddDec(cmd, "p18", chunk, r => r.Result.InsuranceEmployee);
                    AddDec(cmd, "p19", chunk, r => r.Result.TienTamUng);
                    AddDec(cmd, "p20", chunk, r => r.Result.KhoanTruKhac);
                    AddDec(cmd, "p21", chunk, r => r.Result.NetPay);
                    AddDec(cmd, "p22", chunk, r => r.Result.InsuranceTrace.LUONG_DONG_BHXH_AP_DUNG);
                    AddDec(cmd, "p23", chunk, r => r.Result.InsuranceTrace.TIEN_BHXH_NLD);
                    AddDec(cmd, "p24", chunk, r => r.Result.InsuranceTrace.TIEN_BHYT_NLD);
                    AddDec(cmd, "p25", chunk, r => r.Result.InsuranceTrace.TIEN_BHTN_NLD);
                    AddDec(cmd, "p26", chunk, r => r.Result.UnionEmployee);
                    AddDec(cmd, "p27", chunk, r => r.Result.TaxWithheld);
                    AddDec(cmd, "p28", chunk, r => 0m);
                    AddDec(cmd, "p29", chunk, r => policies.SalaryPolicy.ID);
                    AddDec(cmd, "p30", chunk, r => policies.InsurancePolicy.ID);
                    AddDec(cmd, "p31", chunk, r => policies.UnionPolicy.ID);
                    AddDec(cmd, "p32", chunk, r => policies.TaxPolicy.ID);
                    AddDec(cmd, "p33", chunk, r => r.InsuranceProfile.ID);
                    AddDec(cmd, "p34", chunk, r => r.UnionProfile.ID);
                    AddDec(cmd, "p35", chunk, r => r.TaxProfile.ID);
                    AddDec(cmd, "p36", chunk, r => r.InsuranceProfile.VUNG_LUONG);
                    AddDec(cmd, "p37", chunk, r => r.Result.InsuranceTrace.LUONG_TOI_THIEU_VUNG);
                    AddDec(cmd, "p38", chunk, r => policies.InsurancePolicy.MUC_THAM_CHIEU);
                    AddDec(cmd, "p39", chunk, r => r.Result.InsuranceTrace.LUONG_DONG_BHXH_AP_DUNG);
                    AddDec(cmd, "p40", chunk, r => r.Result.InsuranceTrace.TIEN_BHYT_NLD);
                    AddDec(cmd, "p41", chunk, r => r.Result.InsuranceTrace.TIEN_BHTN_NLD);
                    AddDec(cmd, "p42", chunk, r => r.Result.InsuranceTrace.TIEN_BHXH_NSDLD);
                    AddDec(cmd, "p43", chunk, r => r.Result.InsuranceTrace.TIEN_BHYT_NSDLD);
                    AddDec(cmd, "p44", chunk, r => r.Result.InsuranceTrace.TIEN_BHTN_NSDLD);
                    AddDec(cmd, "p45", chunk, r => r.Result.InsuranceTrace.TIEN_TNLD_BNN_NSDLD);
                    AddDec(cmd, "p46", chunk, r => r.Result.UnionEmployee);
                    AddDec(cmd, "p47", chunk, r => r.Result.UnionEmployer);
                    AddDec(cmd, "p48", chunk, r => r.DependentCount);
                    AddDec(cmd, "p49", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.PersonalDeduction : policies.TaxPolicy.GIAM_TRU_BAN_THAN_THANG);
                    AddDec(cmd, "p50", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.DependentDeduction : r.DependentCount * policies.TaxPolicy.GIAM_TRU_PHU_THUOC_THANG);
                    AddDec(cmd, "p51", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.InsuranceDeduction : r.Result.InsuranceEmployee);
                    AddDec(cmd, "p52", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.GrossTaxableIncome : r.Result.GrossEarnings);
                    AddDec(cmd, "p53", chunk, r => r.Result.TaxTrace != null ? r.Result.TaxTrace.TaxableAssessableIncome : 0m);
                    AddDec(cmd, "p54", chunk, r => r.Result.TotalEmployerCost);
                    AddDec(cmd, "p55", chunk, r => runId);
                    AddDec(cmd, "p56", chunk, r => inputRev);
                    AddDec(cmd, "p57", chunk, r => publishRev);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertDetailItemsAndSourcesBatch(MyEntities db, OracleConnection conn, OracleTransaction tx, IList<CalculatedEmployeeRecord> calculated)
        {
            var allItems = new List<PayrollDetailItemDto>();
            foreach (var rec in calculated)
            {
                foreach (var it in rec.Result.DetailItems)
                {
                    it.IDBL = rec.Result.IDBL;
                    allItems.Add(it);
                }
            }
            if (allItems.Count == 0) return;

            var ctIds = AllocateSequenceBatch(db, "SEQ_BANGLUONG_CT", allItems.Count);
            for (int i = 0; i < allItems.Count; i++)
            {
                allItems[i].IDBLCT = ctIds[i];
                foreach (var s in allItems[i].Sources) s.IDBLCT = ctIds[i];
            }

            const string ctSql = @"
                INSERT INTO TB_BANGLUONG_CT (
                    IDBLCT, IDBL, MANV, MAKYCONG, NHOM_KHOAN_MUC, MA_KHOAN_MUC, TEN_KHOAN_MUC,
                    SO_LUONG, DON_GIA, HE_SO, THANH_TIEN, TINH_VAO_DONG_BHXH, TINH_THUE_TNCN,
                    SO_TIEN_MIEN_THUE, SO_TIEN_CHIU_THUE, CONG_THUC_DIEN_GIAI, IS_LEGACY, CREATED_AT
                ) VALUES (
                    :p0, :p1, :p2, :p3, :p4, :p5, :p6, :p7, :p8, :p9, :p10, :p11, :p12, :p13, :p14, :p15, 0, SYSTIMESTAMP
                )";

            foreach (var chunk in Chunk(allItems, ArrayBindChunkSize))
            {
                using (var cmd = CreateArrayCommand(conn, tx, ctSql, chunk.Count))
                {
                    AddDec(cmd, "p0", chunk, x => x.IDBLCT);
                    AddDec(cmd, "p1", chunk, x => x.IDBL);
                    AddDec(cmd, "p2", chunk, x => x.MANV);
                    AddDec(cmd, "p3", chunk, x => x.MAKYCONG);
                    AddStr(cmd, "p4", chunk, x => x.NHOM_KHOAN_MUC);
                    AddStr(cmd, "p5", chunk, x => x.MA_KHOAN_MUC);
                    AddStr(cmd, "p6", chunk, x => x.TEN_KHOAN_MUC);
                    AddDec(cmd, "p7", chunk, x => x.SO_LUONG);
                    AddDec(cmd, "p8", chunk, x => x.DON_GIA);
                    AddDec(cmd, "p9", chunk, x => x.HE_SO);
                    AddDec(cmd, "p10", chunk, x => x.THANH_TIEN);
                    AddDec(cmd, "p11", chunk, x => x.TINH_VAO_DONG_BHXH);
                    AddDec(cmd, "p12", chunk, x => x.TINH_THUE_TNCN);
                    AddNullableDec(cmd, "p13", chunk, x => x.SO_TIEN_MIEN_THUE);
                    AddNullableDec(cmd, "p14", chunk, x => x.SO_TIEN_CHIU_THUE);
                    AddStr(cmd, "p15", chunk, x => x.CONG_THUC_DIEN_GIAI);
                    cmd.ExecuteNonQuery();
                }
            }

            var allSources = allItems.SelectMany(x => x.Sources).ToList();
            if (allSources.Count == 0) return;

            var srcIds = AllocateSequenceBatch(db, "SEQ_BANGLUONG_CT_SOURCE", allSources.Count);
            for (int i = 0; i < allSources.Count; i++) allSources[i].ID = srcIds[i];

            const string srcSql = @"
                INSERT INTO TB_BANGLUONG_CT_SOURCE (
                    ID, IDBLCT, MANV, SOURCE_TYPE, SOURCE_BCCT_ID, SOURCE_TC_ID,
                    SOURCE_NVPC_ID, SOURCE_KTKL_SOQD, SOURCE_UL_ID, WEIGHT_QUANTITY,
                    AMOUNT_CONTRIBUTED, CREATED_AT
                ) VALUES (
                    :p0, :p1, :p2, :p3, :p4, :p5, :p6, :p7, :p8, :p9, :p10, SYSTIMESTAMP
                )";

            foreach (var chunk in Chunk(allSources, ArrayBindChunkSize))
            {
                using (var cmd = CreateArrayCommand(conn, tx, srcSql, chunk.Count))
                {
                    AddDec(cmd, "p0", chunk, x => x.ID);
                    AddDec(cmd, "p1", chunk, x => x.IDBLCT);
                    AddDec(cmd, "p2", chunk, x => x.MANV);
                    AddStr(cmd, "p3", chunk, x => x.SOURCE_TYPE);
                    AddNullableDec(cmd, "p4", chunk, x => x.SOURCE_BCCT_ID);
                    AddNullableDec(cmd, "p5", chunk, x => x.SOURCE_TC_ID);
                    AddNullableDec(cmd, "p6", chunk, x => x.SOURCE_NVPC_ID);
                    AddStr(cmd, "p7", chunk, x => x.SOURCE_KTKL_SOQD);
                    AddNullableDec(cmd, "p8", chunk, x => x.SOURCE_UL_ID);
                    AddDec(cmd, "p9", chunk, x => x.WEIGHT_QUANTITY);
                    AddDec(cmd, "p10", chunk, x => x.AMOUNT_CONTRIBUTED);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertOtComplianceBatch(MyEntities db, OracleConnection conn, OracleTransaction tx, IList<CalculatedEmployeeRecord> calculated)
        {
            var rows = calculated.Where(r => r.Result.OtCompliance != null).Select(r =>
            {
                r.Result.OtCompliance.IDBL = r.Result.IDBL;
                return r.Result.OtCompliance;
            }).ToList();
            if (rows.Count == 0) return;

            var ids = AllocateSequenceBatch(db, "SEQ_BANGLUONG_OT_COMPLIANCE", rows.Count);
            for (int i = 0; i < rows.Count; i++) rows[i].ID = ids[i];

            const string sql = @"
                INSERT INTO TB_BANGLUONG_OT_COMPLIANCE (
                    ID, IDBL, MANV, MAKYCONG, MONTHLY_STANDARD_LIMIT, ANNUAL_STANDARD_LIMIT,
                    ANNUAL_EXTENDED_LIMIT, ACTUAL_HOURS_MONTH, ACTUAL_HOURS_YTD, LEGAL_HOURS_MONTH,
                    EXCESS_HOURS_MONTH, EXTENDED_ELIGIBLE, EMPLOYEE_CONSENT, NOTIFICATION_FILED,
                    COMPLIANCE_STATUS, TOTAL_OT_PAYMENT, LEGAL_ALLOWED_PAYMENT, EXEMPT_OT_PAYMENT,
                    TAXABLE_EXCESS_PAYMENT, CREATED_AT
                ) VALUES (
                    :p0, :p1, :p2, :p3, :p4, :p5, :p6, :p7, :p8, :p9, :p10, :p11, :p12, :p13, :p14, :p15, :p16, :p17, :p18, SYSTIMESTAMP
                )";

            foreach (var chunk in Chunk(rows, ArrayBindChunkSize))
            {
                using (var cmd = CreateArrayCommand(conn, tx, sql, chunk.Count))
                {
                    AddDec(cmd, "p0", chunk, x => x.ID);
                    AddDec(cmd, "p1", chunk, x => x.IDBL);
                    AddDec(cmd, "p2", chunk, x => x.MANV);
                    AddDec(cmd, "p3", chunk, x => x.MAKYCONG);
                    AddDec(cmd, "p4", chunk, x => x.MONTHLY_STANDARD_LIMIT);
                    AddDec(cmd, "p5", chunk, x => x.ANNUAL_STANDARD_LIMIT);
                    AddDec(cmd, "p6", chunk, x => x.ANNUAL_EXTENDED_LIMIT);
                    AddDec(cmd, "p7", chunk, x => x.ACTUAL_HOURS_MONTH);
                    AddDec(cmd, "p8", chunk, x => x.ACTUAL_HOURS_YTD);
                    AddDec(cmd, "p9", chunk, x => x.LEGAL_HOURS_MONTH);
                    AddDec(cmd, "p10", chunk, x => x.EXCESS_HOURS_MONTH);
                    AddNullableInt(cmd, "p11", chunk, x => x.EXTENDED_ELIGIBLE);
                    AddNullableInt(cmd, "p12", chunk, x => x.EMPLOYEE_CONSENT);
                    AddNullableInt(cmd, "p13", chunk, x => x.NOTIFICATION_FILED);
                    AddStr(cmd, "p14", chunk, x => x.COMPLIANCE_STATUS);
                    AddNullableDec(cmd, "p15", chunk, x => x.TOTAL_OT_PAYMENT);
                    AddNullableDec(cmd, "p16", chunk, x => x.LEGAL_ALLOWED_PAYMENT);
                    AddNullableDec(cmd, "p17", chunk, x => x.EXEMPT_OT_PAYMENT);
                    AddNullableDec(cmd, "p18", chunk, x => x.TAXABLE_EXCESS_PAYMENT);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertInsuranceTraceBatch(MyEntities db, OracleConnection conn, OracleTransaction tx, IList<CalculatedEmployeeRecord> calculated)
        {
            var rows = calculated.Where(r => r.Result.InsuranceTrace != null).Select(r =>
            {
                r.Result.InsuranceTrace.IDBL = r.Result.IDBL;
                return r.Result.InsuranceTrace;
            }).ToList();
            if (rows.Count == 0) return;

            var ids = AllocateSequenceBatch(db, "SEQ_BANGLUONG_BAOHIEM", rows.Count);
            for (int i = 0; i < rows.Count; i++) rows[i].ID = ids[i];

            const string sql = @"
                INSERT INTO TB_BANGLUONG_BAOHIEM (
                    ID, IDBL, MANV, MAKYCONG, POLICY_BHXH_ID, PROFILE_BH_ID, MUC_THAM_CHIEU,
                    VUNG_LUONG, LUONG_TOI_THIEU_VUNG, LUONG_DONG_BHXH_GOC, LUONG_DONG_BHXH_AP_DUNG,
                    LUONG_DONG_BHTN_AP_DUNG, TY_LE_BHXH_NLD, TIEN_BHXH_NLD, TY_LE_BHYT_NLD,
                    TIEN_BHYT_NLD, TY_LE_BHTN_NLD, TIEN_BHTN_NLD, TONG_BH_NLD, TY_LE_BHXH_NSDLD,
                    TIEN_BHXH_NSDLD, TY_LE_BHYT_NSDLD, TIEN_BHYT_NSDLD, TY_LE_BHTN_NSDLD,
                    TIEN_BHTN_NSDLD, TY_LE_TNLD_BNN_NSDLD, TIEN_TNLD_BNN_NSDLD, TONG_BH_NSDLD, CREATED_AT
                ) VALUES (
                    :p0, :p1, :p2, :p3, :p4, :p5, :p6, :p7, :p8, :p9, :p10, :p11, :p12, :p13, :p14,
                    :p15, :p16, :p17, :p18, :p19, :p20, :p21, :p22, :p23, :p24, :p25, :p26, :p27, SYSTIMESTAMP
                )";

            foreach (var chunk in Chunk(rows, ArrayBindChunkSize))
            {
                using (var cmd = CreateArrayCommand(conn, tx, sql, chunk.Count))
                {
                    AddDec(cmd, "p0", chunk, x => x.ID);
                    AddDec(cmd, "p1", chunk, x => x.IDBL);
                    AddDec(cmd, "p2", chunk, x => x.MANV);
                    AddDec(cmd, "p3", chunk, x => x.MAKYCONG);
                    AddDec(cmd, "p4", chunk, x => x.POLICY_BHXH_ID);
                    AddDec(cmd, "p5", chunk, x => x.PROFILE_BH_ID);
                    AddDec(cmd, "p6", chunk, x => x.MUC_THAM_CHIEU);
                    AddDec(cmd, "p7", chunk, x => x.VUNG_LUONG);
                    AddDec(cmd, "p8", chunk, x => x.LUONG_TOI_THIEU_VUNG);
                    AddDec(cmd, "p9", chunk, x => x.LUONG_DONG_BHXH_GOC);
                    AddDec(cmd, "p10", chunk, x => x.LUONG_DONG_BHXH_AP_DUNG);
                    AddDec(cmd, "p11", chunk, x => x.LUONG_DONG_BHTN_AP_DUNG);
                    AddDec(cmd, "p12", chunk, x => x.TY_LE_BHXH_NLD);
                    AddDec(cmd, "p13", chunk, x => x.TIEN_BHXH_NLD);
                    AddDec(cmd, "p14", chunk, x => x.TY_LE_BHYT_NLD);
                    AddDec(cmd, "p15", chunk, x => x.TIEN_BHYT_NLD);
                    AddDec(cmd, "p16", chunk, x => x.TY_LE_BHTN_NLD);
                    AddDec(cmd, "p17", chunk, x => x.TIEN_BHTN_NLD);
                    AddDec(cmd, "p18", chunk, x => x.TONG_BH_NLD);
                    AddDec(cmd, "p19", chunk, x => x.TY_LE_BHXH_NSDLD);
                    AddDec(cmd, "p20", chunk, x => x.TIEN_BHXH_NSDLD);
                    AddDec(cmd, "p21", chunk, x => x.TY_LE_BHYT_NSDLD);
                    AddDec(cmd, "p22", chunk, x => x.TIEN_BHYT_NSDLD);
                    AddDec(cmd, "p23", chunk, x => x.TY_LE_BHTN_NSDLD);
                    AddDec(cmd, "p24", chunk, x => x.TIEN_BHTN_NSDLD);
                    AddDec(cmd, "p25", chunk, x => x.TY_LE_TNLD_BNN_NSDLD);
                    AddDec(cmd, "p26", chunk, x => x.TIEN_TNLD_BNN_NSDLD);
                    AddDec(cmd, "p27", chunk, x => x.TONG_BH_NSDLD);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertUnionTraceBatch(MyEntities db, OracleConnection conn, OracleTransaction tx, IList<CalculatedEmployeeRecord> calculated)
        {
            var rows = calculated.Where(r => r.Result.UnionTrace != null).Select(r =>
            {
                r.Result.UnionTrace.IDBL = r.Result.IDBL;
                return r.Result.UnionTrace;
            }).ToList();
            if (rows.Count == 0) return;

            var ids = AllocateSequenceBatch(db, "SEQ_BANGLUONG_CONG_DOAN", rows.Count);
            for (int i = 0; i < rows.Count; i++) rows[i].ID = ids[i];

            const string sql = @"
                INSERT INTO TB_BANGLUONG_CONG_DOAN (
                    ID, IDBL, MANV, MAKYCONG, POLICY_CD_ID, PROFILE_CD_ID, LA_DOAN_VIEN,
                    LUONG_CAN_CU_DONG, TY_LE_DOAN_PHI_NLD, MUC_TRAN_DOAN_PHI, TIEN_DOAN_PHI_NLD,
                    TY_LE_KPCD_NSDLD, TIEN_KPCD_NSDLD, CREATED_AT
                ) VALUES (
                    :p0, :p1, :p2, :p3, :p4, :p5, :p6, :p7, :p8, :p9, :p10, :p11, :p12, SYSTIMESTAMP
                )";

            foreach (var chunk in Chunk(rows, ArrayBindChunkSize))
            {
                using (var cmd = CreateArrayCommand(conn, tx, sql, chunk.Count))
                {
                    AddDec(cmd, "p0", chunk, x => x.ID);
                    AddDec(cmd, "p1", chunk, x => x.IDBL);
                    AddDec(cmd, "p2", chunk, x => x.MANV);
                    AddDec(cmd, "p3", chunk, x => x.MAKYCONG);
                    AddDec(cmd, "p4", chunk, x => x.POLICY_CD_ID);
                    AddDec(cmd, "p5", chunk, x => x.PROFILE_CD_ID);
                    AddDec(cmd, "p6", chunk, x => x.LA_DOAN_VIEN);
                    AddDec(cmd, "p7", chunk, x => x.LUONG_CAN_CU_DONG);
                    AddDec(cmd, "p8", chunk, x => x.TY_LE_DOAN_PHI_NLD);
                    AddDec(cmd, "p9", chunk, x => x.MUC_TRAN_DOAN_PHI);
                    AddDec(cmd, "p10", chunk, x => x.TIEN_DOAN_PHI_NLD);
                    AddDec(cmd, "p11", chunk, x => x.TY_LE_KPCD_NSDLD);
                    AddDec(cmd, "p12", chunk, x => x.TIEN_KPCD_NSDLD);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static void InsertTaxTracesBatch(MyEntities db, OracleConnection conn, OracleTransaction tx, IList<CalculatedEmployeeRecord> calculated)
        {
            var rows = new List<PayrollTaxTraceDto>();
            foreach (var rec in calculated)
            {
                if (rec.Result.TaxTraces == null) continue;
                foreach (var t in rec.Result.TaxTraces)
                {
                    t.IDBL = rec.Result.IDBL;
                    rows.Add(t);
                }
            }
            if (rows.Count == 0) return;

            var ids = AllocateSequenceBatch(db, "SEQ_BANGLUONG_THUE_CT", rows.Count);
            for (int i = 0; i < rows.Count; i++) rows[i].ID = ids[i];

            const string sql = @"
                INSERT INTO TB_BANGLUONG_THUE_CT (
                    ID, IDBL, MANV, MAKYCONG, POLICY_THUE_ID, BAC_THUE, CAN_DUOI, CAN_TREN,
                    THU_NHAP_CHIU_THUE_BAC, THUE_SUAT, TIEN_THUE_BAC, CREATED_AT
                ) VALUES (
                    :p0, :p1, :p2, :p3, :p4, :p5, :p6, :p7, :p8, :p9, :p10, SYSTIMESTAMP
                )";

            foreach (var chunk in Chunk(rows, ArrayBindChunkSize))
            {
                using (var cmd = CreateArrayCommand(conn, tx, sql, chunk.Count))
                {
                    AddDec(cmd, "p0", chunk, x => x.ID);
                    AddDec(cmd, "p1", chunk, x => x.IDBL);
                    AddDec(cmd, "p2", chunk, x => x.MANV);
                    AddDec(cmd, "p3", chunk, x => x.MAKYCONG);
                    AddDec(cmd, "p4", chunk, x => x.POLICY_THUE_ID);
                    AddDec(cmd, "p5", chunk, x => x.BAC_THUE);
                    AddDec(cmd, "p6", chunk, x => x.CAN_DUOI);
                    AddNullableDec(cmd, "p7", chunk, x => x.CAN_TREN);
                    AddDec(cmd, "p8", chunk, x => x.THU_NHAP_CHIU_THUE_BAC);
                    AddDec(cmd, "p9", chunk, x => x.THUE_SUAT);
                    AddDec(cmd, "p10", chunk, x => x.TIEN_THUE_BAC);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        private static OracleCommand CreateArrayCommand(OracleConnection conn, OracleTransaction tx, string sql, int count)
        {
            var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.BindByName = true;
            cmd.ArrayBindCount = count;
            if (tx != null) cmd.Transaction = tx;
            return cmd;
        }

        private static void AddDec<T>(OracleCommand cmd, string name, IList<T> items, Func<T, decimal> selector)
        {
            var arr = new decimal[items.Count];
            for (int i = 0; i < items.Count; i++) arr[i] = selector(items[i]);
            cmd.Parameters.Add(new OracleParameter(name, OracleDbType.Decimal) { Value = arr });
        }

        private static void AddNullableDec<T>(OracleCommand cmd, string name, IList<T> items, Func<T, decimal?> selector)
        {
            var arr = new object[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                var v = selector(items[i]);
                arr[i] = v.HasValue ? (object)v.Value : DBNull.Value;
            }
            cmd.Parameters.Add(new OracleParameter(name, OracleDbType.Decimal) { Value = arr });
        }

        private static void AddNullableInt<T>(OracleCommand cmd, string name, IList<T> items, Func<T, int?> selector)
        {
            var arr = new object[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                var v = selector(items[i]);
                arr[i] = v.HasValue ? (object)v.Value : DBNull.Value;
            }
            cmd.Parameters.Add(new OracleParameter(name, OracleDbType.Int32) { Value = arr });
        }

        private static void AddStr<T>(OracleCommand cmd, string name, IList<T> items, Func<T, string> selector)
        {
            var arr = new object[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                var v = selector(items[i]);
                arr[i] = v != null ? (object)v : DBNull.Value;
            }
            cmd.Parameters.Add(new OracleParameter(name, OracleDbType.NVarchar2) { Value = arr });
        }

        private static string BuildInClause(IList<decimal> ids, out object[] parameters)
        {
            var sb = new StringBuilder();
            parameters = new object[ids.Count];
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(":p").Append(i);
                parameters[i] = new OracleParameter("p" + i, ids[i]);
            }
            return sb.ToString();
        }

        private static object[] CloneParams(object[] original)
        {
            var clone = new object[original.Length];
            for (int i = 0; i < original.Length; i++)
            {
                var p = (OracleParameter)original[i];
                clone[i] = new OracleParameter(p.ParameterName, p.Value);
            }
            return clone;
        }

        private static IEnumerable<List<T>> Chunk<T>(IList<T> items, int size)
        {
            for (int i = 0; i < items.Count; i += size)
            {
                int count = Math.Min(size, items.Count - i);
                var list = new List<T>(count);
                for (int j = 0; j < count; j++) list.Add(items[i + j]);
                yield return list;
            }
        }
    }
}

