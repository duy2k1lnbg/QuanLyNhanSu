using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using DA;
using Oracle.ManagedDataAccess.Client;
using System;
using System.Collections.Generic;
using System.Data.Entity.Validation;
using System.Linq;

namespace Bu
{
    public class CONGTY
    {
        MyEntities db = new MyEntities();

        private sealed class CompanyWageRegionRow
        {
            public decimal IDCTY { get; set; }
            public int? VUNG_LUONG { get; set; }
        }

        public static void ValidateCompany(TB_CONGTY ct)
        {
            if (ct == null)
                throw new BusinessException("VALIDATION_FAILED", "Thông tin công ty không được để trống.");

            PayrollValidationIssues.ValidateCompanyWageRegion(ct.TENCTY, ct.VUNG_LUONG);
        }

        private static bool HasWageRegionColumn(MyEntities context)
        {
            try
            {
                return context.Database.SqlQuery<decimal>(
                    "SELECT COUNT(*) FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_CONGTY' AND COLUMN_NAME = 'VUNG_LUONG'")
                    .FirstOrDefault() == 1m;
            }
            catch
            {
                return false;
            }
        }

        private static void PopulateWageRegions(MyEntities context, IList<TB_CONGTY> companies)
        {
            if (companies == null || companies.Count == 0 || !HasWageRegionColumn(context))
                return;

            var rows = context.Database.SqlQuery<CompanyWageRegionRow>(
                "SELECT IDCTY, VUNG_LUONG FROM TB_CONGTY").ToList();
            var map = rows.ToDictionary(r => r.IDCTY, r => r.VUNG_LUONG);
            foreach (var c in companies)
            {
                if (map.TryGetValue(c.IDCTY, out int? vung))
                    c.VUNG_LUONG = vung;
            }
        }

        private static void PersistWageRegion(MyEntities context, decimal idCty, int? vungLuong)
        {
            if (!HasWageRegionColumn(context))
            {
                throw new BusinessException(
                    "SCHEMA_MIGRATION_REQUIRED",
                    "Cơ sở dữ liệu chưa có cột TB_CONGTY.VUNG_LUONG. Quản trị viên/DBA cần chạy migration 'database/migrations/V1_49__company_wage_region.sql' trước khi lưu vùng lương công ty.");
            }

            context.Database.ExecuteSqlCommand(
                "UPDATE TB_CONGTY SET VUNG_LUONG = :p0 WHERE IDCTY = :p1",
                new OracleParameter("p0", vungLuong.HasValue ? (object)vungLuong.Value : DBNull.Value),
                new OracleParameter("p1", idCty));
        }

        public TB_CONGTY getItem(int id)
        {
            var item = db.TB_CONGTY.FirstOrDefault(x => x.IDCTY == id);
            if (item != null && HasWageRegionColumn(db))
            {
                item.VUNG_LUONG = db.Database.SqlQuery<int?>(
                    "SELECT VUNG_LUONG FROM TB_CONGTY WHERE IDCTY = :p0",
                    new OracleParameter("p0", id)).FirstOrDefault();
            }
            return item;
        }

        public List<TB_CONGTY> getList()
        {
            var list = db.TB_CONGTY.ToList();
            PopulateWageRegions(db, list);
            return list;
        }

        public TB_CONGTY Add(TB_CONGTY ct)
        {
            ValidateCompany(ct);
            using (var tx = db.Database.BeginTransaction())
            {
                try
                {
                    db.TB_CONGTY.Add(ct);
                    db.SaveChanges();
                    PersistWageRegion(db, ct.IDCTY, ct.VUNG_LUONG);
                    tx.Commit();
                    return ct;
                }
                catch (BusinessException)
                {
                    tx.Rollback();
                    throw;
                }
                catch (DbEntityValidationException ex)
                {
                    tx.Rollback();
                    var errorMessages = ex.EntityValidationErrors
                        .SelectMany(x => x.ValidationErrors)
                        .Select(x => x.ErrorMessage);
                    var fullErrorMessage = string.Join("; ", errorMessages);
                    var exceptionMessage = string.Concat(ex.Message, " The validation errors are: ", fullErrorMessage);
                    throw new Exception("Lỗi: " + exceptionMessage);
                }
                catch (Exception ex)
                {
                    tx.Rollback();
                    var innerExceptionMessage = ex.InnerException?.Message ?? string.Empty;
                    throw new Exception("Lỗi: " + ex.Message + " Inner Exception: " + innerExceptionMessage);
                }
            }
        }

        public TB_CONGTY Update(TB_CONGTY ct)
        {
            ValidateCompany(ct);
            using (var tx = db.Database.BeginTransaction())
            {
                try
                {
                    var _ct = db.TB_CONGTY.FirstOrDefault(x => x.IDCTY == ct.IDCTY);
                    if (_ct == null)
                        throw new BusinessException("COMPANY_NOT_FOUND", $"Không tìm thấy công ty với ID {ct.IDCTY}.");

                    _ct.TENCTY = ct.TENCTY;
                    _ct.DIENTHOAICTY = ct.DIENTHOAICTY;
                    _ct.EMAILCTY = ct.EMAILCTY;
                    _ct.DIACHICTY = ct.DIACHICTY;
                    _ct.DAIDIEN = ct.DAIDIEN;
                    _ct.MASOTHUECTY = ct.MASOTHUECTY;
                    _ct.VUNG_LUONG = ct.VUNG_LUONG;
                    db.SaveChanges();
                    PersistWageRegion(db, _ct.IDCTY, ct.VUNG_LUONG);
                    tx.Commit();
                    return _ct;
                }
                catch (BusinessException)
                {
                    tx.Rollback();
                    throw;
                }
                catch (Exception ex)
                {
                    tx.Rollback();
                    throw new Exception("Lỗi: " + ex.Message);
                }
            }
        }

        public void Delete(int id)
        {
            try
            {
                var _ct = db.TB_CONGTY.FirstOrDefault(x => x.IDCTY == id);
                db.TB_CONGTY.Remove(_ct);
                db.SaveChanges();
            }
            catch (Exception ex)
            {

                throw new Exception("Lỗi" + ex.Message);
            }
        }
    }
}
