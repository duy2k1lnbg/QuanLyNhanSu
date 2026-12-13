using Bu.CLASS_PAYROLL;
using Bu.CLASS_SYSTEM;
using Bu.DTO;
using DA;
using System;
using System.Collections.Generic;
using System.Data.Entity.Validation;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace Bu
{
    public class HOPDONGLAODONG
    {
        MyEntities db = new MyEntities();

        public TB_HOPDONG getItem(string sohd)
        {
            return db.TB_HOPDONG.FirstOrDefault(x => x.SOHD == sohd);
        }
        public List<HOPDONG_DTO> getItem_FULL(string sohd)
        {
            return (from hd in db.TB_HOPDONG
                    where hd.SOHD == sohd
                    join nv in db.TB_NHANVIEN on hd.MANV equals nv.MANV into nvGroup
                    from nv in nvGroup.DefaultIfEmpty()
                    join td in db.TB_TRINHDO on (nv != null ? nv.IDTD : null) equals td.IDTD into tdGroup
                    from td in tdGroup.DefaultIfEmpty()
                    join qt in db.TB_QUOCTICH on (nv != null ? nv.IDQT : null) equals qt.IDQT into qtGroup
                    from qt in qtGroup.DefaultIfEmpty()
                    join bp in db.TB_BOPHAN on (nv != null ? nv.IDBP : null) equals bp.IDBP into bpGroup
                    from bp in bpGroup.DefaultIfEmpty()
                    join cv in db.TB_CHUCVU on (nv != null ? nv.IDCV : null) equals cv.IDCV into cvGroup
                    from cv in cvGroup.DefaultIfEmpty()
                    join cty in db.TB_CONGTY on (nv != null ? nv.IDCTY : null) equals cty.IDCTY into ctyGroup
                    from cty in ctyGroup.DefaultIfEmpty()
                    join lhd in db.TB_LOAIHOPDONG on hd.LOAIHD equals lhd.LOAIHD into lhdGroup
                    from lhd in lhdGroup.DefaultIfEmpty()
                    select new
                    {
                        hd,
                        nv,
                        lhd,
                        TENTD = td != null ? td.TENTD : null,
                        TENQT = qt != null ? qt.TENQT : null,
                        TENBP = bp != null ? bp.TENBP : null,
                        TENCV = cv != null ? cv.TENCV : null,
                        TENCTY = cty != null ? cty.TENCTY : null,
                        DAIDIEN = cty != null ? cty.DAIDIEN : null,
                        DIENTHOAICTY = cty != null ? cty.DIENTHOAICTY : null,
                        MASOTHUECTY = cty != null ? cty.MASOTHUECTY : null,
                        DIACHICTY = cty != null ? cty.DIACHICTY : null
                    })
                    .ToList()
                    .Select(x => new HOPDONG_DTO
                    {
                        SOHD = x.hd.SOHD,
                        NGAYBATDAU = x.hd.NGAYBATDAU.HasValue ? "Từ ngày " + x.hd.NGAYBATDAU.Value.ToString("dd/MM/yyyy").Substring(0, 2) + " tháng " + x.hd.NGAYBATDAU.Value.ToString("dd/MM/yyyy").Substring(3, 2) + " năm " + x.hd.NGAYBATDAU.Value.ToString("dd/MM/yyyy").Substring(6) : "",
                        NGAYKETTHUC = x.hd.NGAYKETTHUC.HasValue ? " ngày " + x.hd.NGAYKETTHUC.Value.ToString("dd/MM/yyyy").Substring(0, 2) + " tháng " + x.hd.NGAYKETTHUC.Value.ToString("dd/MM/yyyy").Substring(3, 2) + " năm " + x.hd.NGAYKETTHUC.Value.ToString("dd/MM/yyyy").Substring(6) : "Chưa xác định / Vô thời hạn",
                        NGAYKY = x.hd.NGAYKY.HasValue ? " ngày " + x.hd.NGAYKY.Value.ToString("dd/MM/yyyy").Substring(0, 2) + " tháng " + x.hd.NGAYKY.Value.ToString("dd/MM/yyyy").Substring(3, 2) + " năm " + x.hd.NGAYKY.Value.ToString("dd/MM/yyyy").Substring(6) : "",
                        LANKY = x.hd.LANKY,
                        HESOLUONG = x.hd.HESOLUONG,
                        LUONG_THOA_THUAN = x.hd.LUONG_THOA_THUAN,
                        THOIHAN = x.hd.THOIHAN,
                        LOAIHD = x.hd.LOAIHD,
                        TENLOAIHD = x.lhd != null ? x.lhd.TENLOAIHD : null,
                        NOIDUNG = x.hd.NOIDUNG,
                        MANV = x.hd.MANV,
                        HOTEN = x.nv != null ? x.nv.HOTEN : null,
                        CCCD = x.nv != null ? x.nv.CCCD : null,
                        DIACHI = x.nv != null ? x.nv.DIACHI : null,
                        NGAYSINH = x.nv != null && x.nv.NGAYSINH.HasValue ? x.nv.NGAYSINH.Value.ToString("dd/MM/yyyy") : "",
                        IDTD = x.nv != null ? x.nv.IDTD : null,
                        TENTD = x.TENTD,
                        IDQT = x.nv != null ? x.nv.IDQT : null,
                        TENQT = x.TENQT,
                        IDBP = x.nv != null ? x.nv.IDBP : null,
                        TENBP = x.TENBP,
                        IDCV = x.nv != null ? x.nv.IDCV : null,
                        TENCV = x.TENCV,
                        IDCTY = x.nv != null ? x.nv.IDCTY : null,
                        TENCTY = x.TENCTY,
                        DAIDIEN = x.DAIDIEN,
                        DIENTHOAICTY = x.DIENTHOAICTY,
                        MASOTHUECTY = x.MASOTHUECTY,
                        DIACHICTY = x.DIACHICTY,
                        CREATED_BY = x.hd.CREATED_BY,
                        CREATED_DATE = x.hd.CREATED_DATE,
                        UPDATE_BY = x.hd.UPDATE_BY,
                        UPDATE_DATE = x.hd.UPDATE_DATE,
                        DEL_BY = x.hd.DEL_BY,
                        DEL_DATE = x.hd.DEL_DATE
                    }).ToList();
        }
        public List<TB_HOPDONG> getList()
        {
            return db.TB_HOPDONG.ToList();
        }


        public List<HOPDONG_DTO> getlistFull_DTO() 
        { 
            return (from hd in db.TB_HOPDONG
                    join nv in db.TB_NHANVIEN on hd.MANV equals nv.MANV into nvGroup
                    from nv in nvGroup.DefaultIfEmpty()
                    join td in db.TB_TRINHDO on (nv != null ? nv.IDTD : null) equals td.IDTD into tdGroup
                    from td in tdGroup.DefaultIfEmpty()
                    join qt in db.TB_QUOCTICH on (nv != null ? nv.IDQT : null) equals qt.IDQT into qtGroup
                    from qt in qtGroup.DefaultIfEmpty()
                    join lhd in db.TB_LOAIHOPDONG on hd.LOAIHD equals lhd.LOAIHD into lhdGroup
                    from lhd in lhdGroup.DefaultIfEmpty()
                    select new
                    {
                        hd,
                        nv,
                        lhd,
                        TENTD = td != null ? td.TENTD : null,
                        TENQT = qt != null ? qt.TENQT : null
                    })
                    .ToList()
                    .Select(x => new HOPDONG_DTO
                    {
                        SOHD = x.hd.SOHD,
                        NGAYBATDAU = x.hd.NGAYBATDAU.HasValue ? x.hd.NGAYBATDAU.Value.ToString("dd/MM/yyyy") : "",
                        NGAYKETTHUC = x.hd.NGAYKETTHUC.HasValue ? x.hd.NGAYKETTHUC.Value.ToString("dd/MM/yyyy") : (x.hd.THOIHAN == "Vô thời hạn" ? "Vô thời hạn" : ""),
                        NGAYKY = x.hd.NGAYKY.HasValue ? x.hd.NGAYKY.Value.ToString("dd/MM/yyyy") : "",
                        LANKY = x.hd.LANKY,
                        HESOLUONG = x.hd.HESOLUONG,
                        LUONG_THOA_THUAN = x.hd.LUONG_THOA_THUAN,
                        THOIHAN = x.hd.THOIHAN,
                        LOAIHD = x.hd.LOAIHD,
                        TENLOAIHD = x.lhd != null ? x.lhd.TENLOAIHD : null,
                        NOIDUNG = x.hd.NOIDUNG,
                        MANV = x.hd.MANV,
                        HOTEN = x.nv != null ? x.nv.HOTEN : null,
                        CCCD = x.nv != null ? x.nv.CCCD : null,
                        DIACHI = x.nv != null ? x.nv.DIACHI : null,
                        NGAYSINH = x.nv != null && x.nv.NGAYSINH.HasValue ? x.nv.NGAYSINH.Value.ToString("dd/MM/yyyy") : "",
                        IDTD = x.nv != null ? x.nv.IDTD : null,
                        TENTD = x.TENTD,
                        IDQT = x.nv != null ? x.nv.IDQT : null,
                        TENQT = x.TENQT,
                        CREATED_BY = x.hd.CREATED_BY,
                        CREATED_DATE = x.hd.CREATED_DATE,
                        UPDATE_BY = x.hd.UPDATE_BY,
                        UPDATE_DATE = x.hd.UPDATE_DATE,
                        DEL_BY = x.hd.DEL_BY,
                        DEL_DATE = x.hd.DEL_DATE,
                        IDCTY = x.hd.IDCTY
                    }).ToList();
        }
        public static void ValidateContractForSave(TB_HOPDONG candidate, IEnumerable<TB_HOPDONG> existingContracts, string employeeName = null)
        {
            if (candidate == null)
                throw new BusinessException("VALIDATION_FAILED", "Thông tin hợp đồng lao động không được để trống.");

            var candidateRecord = new ContractValidationRecord
            {
                SoHd = candidate.SOHD,
                Manv = candidate.MANV ?? 0m,
                HoTen = employeeName,
                NgayBatDau = candidate.NGAYBATDAU,
                NgayKetThuc = candidate.NGAYKETTHUC,
                LoaiHd = candidate.LOAIHD,
                LuongThoaThuan = candidate.LUONG_THOA_THUAN,
                IsDeleted = candidate.DEL_DATE != null || candidate.DEL_BY != null
            };

            var existingRecords = (existingContracts ?? Enumerable.Empty<TB_HOPDONG>())
                .Where(x => x != null)
                .Select(x => new ContractValidationRecord
                {
                    SoHd = x.SOHD,
                    Manv = x.MANV ?? 0m,
                    HoTen = employeeName,
                    NgayBatDau = x.NGAYBATDAU,
                    NgayKetThuc = x.NGAYKETTHUC,
                    LoaiHd = x.LOAIHD,
                    LuongThoaThuan = x.LUONG_THOA_THUAN,
                    IsDeleted = x.DEL_DATE != null || x.DEL_BY != null
                });

            PayrollValidationIssues.ValidateContractForSave(candidateRecord, existingRecords);
        }

        private void ValidateAgainstDatabase(TB_HOPDONG hd)
        {
            if (hd == null)
                throw new BusinessException("VALIDATION_FAILED", "Thông tin hợp đồng lao động không được để trống.");

            decimal manv = hd.MANV ?? 0m;
            string employeeName = null;
            List<TB_HOPDONG> existing = new List<TB_HOPDONG>();
            if (manv > 0)
            {
                employeeName = db.TB_NHANVIEN.AsNoTracking()
                    .Where(n => n.MANV == manv)
                    .Select(n => n.HOTEN)
                    .FirstOrDefault();

                existing = db.TB_HOPDONG.AsNoTracking()
                    .Where(x => x.MANV == manv && x.DEL_DATE == null && x.DEL_BY == null)
                    .ToList();
            }

            ValidateContractForSave(hd, existing, employeeName);
        }

        public TB_HOPDONG Add(TB_HOPDONG hd)
        {
            try
            {
                ValidateAgainstDatabase(hd);
                db.TB_HOPDONG.Add(hd);
                db.SaveChanges();
                if (hd.MANV.HasValue && hd.LUONG_THOA_THUAN.HasValue && hd.LUONG_THOA_THUAN.Value > 0)
                {
                    try
                    {
                        var luongHieuLuc = new LUONG_HIEULUC(db);
                        luongHieuLuc.UpsertLuongHieuLucHopDong(
                            hd.MANV.Value,
                            hd.SOHD,
                            hd.NGAYBATDAU ?? hd.NGAYKY ?? DateTime.Today,
                            hd.NGAYKETTHUC,
                            hd.LUONG_THOA_THUAN.Value,
                            "Hợp đồng lao động " + hd.SOHD
                        );
                    }
                    catch { }
                }
                return hd;
            }
            catch (BusinessException)
            {
                throw;
            }
            catch (DbEntityValidationException ex)
            {
                var errorMessages = ex.EntityValidationErrors
                    .SelectMany(x => x.ValidationErrors)
                    .Select(x => x.ErrorMessage);
                var fullErrorMessage = string.Join("; ", errorMessages);
                var exceptionMessage = string.Concat(ex.Message, " The validation errors are: ", fullErrorMessage);
                throw new Exception("Lỗi: " + exceptionMessage);
            }
            catch (Exception ex)
            {
                var innerExceptionMessage = ex.InnerException?.Message ?? string.Empty;
                throw new Exception("Lỗi: " + ex.Message + " Inner Exception: " + innerExceptionMessage);
            }
        }

        public TB_HOPDONG Update(TB_HOPDONG hd)
        {
            try
            {
                ValidateAgainstDatabase(hd);
                var _hd = db.TB_HOPDONG.FirstOrDefault(x => x.SOHD == hd.SOHD);
                if (_hd == null)
                    throw new BusinessException("CONTRACT_NOT_FOUND", $"Không tìm thấy hợp đồng '{hd.SOHD}' để cập nhật.");
                _hd.NGAYBATDAU = hd.NGAYBATDAU;
                _hd.NGAYKETTHUC = hd.NGAYKETTHUC;
                _hd.MANV = hd.MANV;
                _hd.NGAYKY = hd.NGAYKY;
                _hd.LANKY = hd.LANKY;
                _hd.HESOLUONG = hd.HESOLUONG;
                _hd.LUONG_THOA_THUAN = hd.LUONG_THOA_THUAN;
                _hd.NOIDUNG = hd.NOIDUNG;
                _hd.THOIHAN = hd.THOIHAN;
                _hd.LOAIHD = hd.LOAIHD;
                _hd.SOHD = hd.SOHD;
                _hd.IDCTY = hd.IDCTY;
                _hd.UPDATE_BY = hd.UPDATE_BY;
                _hd.UPDATE_DATE = hd.UPDATE_DATE;
                db.SaveChanges();

                if (_hd.MANV.HasValue && _hd.LUONG_THOA_THUAN.HasValue && _hd.LUONG_THOA_THUAN.Value > 0)
                {
                    try
                    {
                        var luongHieuLuc = new LUONG_HIEULUC(db);
                        luongHieuLuc.UpsertLuongHieuLucHopDong(
                            _hd.MANV.Value,
                            _hd.SOHD,
                            _hd.NGAYBATDAU ?? _hd.NGAYKY ?? DateTime.Today,
                            _hd.NGAYKETTHUC,
                            _hd.LUONG_THOA_THUAN.Value,
                            "Hợp đồng lao động " + _hd.SOHD
                        );
                    }
                    catch { }
                }

                return hd;
            }
            catch (BusinessException)
            {
                throw;
            }
            catch (Exception ex)
            {

                throw new Exception("Lỗi" + ex.Message);
            }
        }

        public void Delete(string sohd, int manv)
        {
            try
            {
                var _hd = db.TB_HOPDONG.FirstOrDefault(x => x.SOHD == sohd);
                _hd.DEL_BY = manv;
                _hd.DEL_DATE = DateTime.Now;
                db.SaveChanges();
            }
            catch (Exception ex)
            {

                throw new Exception("Lỗi" + ex.Message);
            }
        }

        public string MaxSoHopDong()
        {
            var _hd = db.TB_HOPDONG.OrderByDescending(x => x.CREATED_DATE).FirstOrDefault();
            if (_hd != null)
            {
                return _hd.SOHD;
            }
            else
            {
                return "00000";
            }
        }

        public List<HOPDONG_DTO> getLenLuong()
        {
            var now = DateTime.Now;
            return (from hd in db.TB_HOPDONG
                    join nv in db.TB_NHANVIEN on hd.MANV equals nv.MANV into nvGroup
                    from nv in nvGroup.DefaultIfEmpty()
                    join td in db.TB_TRINHDO on (nv != null ? nv.IDTD : null) equals td.IDTD into tdGroup
                    from td in tdGroup.DefaultIfEmpty()
                    join qt in db.TB_QUOCTICH on (nv != null ? nv.IDQT : null) equals qt.IDQT into qtGroup
                    from qt in qtGroup.DefaultIfEmpty()
                    select new
                    {
                        hd,
                        nv,
                        TENTD = td != null ? td.TENTD : null,
                        TENQT = qt != null ? qt.TENQT : null
                    })
                    .ToList()
                    .Where(x => x.hd.NGAYBATDAU.HasValue 
                             && x.hd.NGAYBATDAU.Value.Month == now.Month 
                             && (now.Year - x.hd.NGAYBATDAU.Value.Year) == 2)
                    .Select(x => new HOPDONG_DTO
                    {
                        SOHD = x.hd.SOHD,
                        NGAYBATDAU = x.hd.NGAYBATDAU.HasValue ? x.hd.NGAYBATDAU.Value.ToString("dd/MM/yyyy") : "",
                        NGAYKETTHUC = x.hd.NGAYKETTHUC.HasValue ? x.hd.NGAYKETTHUC.Value.ToString("dd/MM/yyyy") : "",
                        NGAYKY = x.hd.NGAYKY.HasValue ? x.hd.NGAYKY.Value.ToString("dd/MM/yyyy") : "",
                        LANKY = x.hd.LANKY,
                        HESOLUONG = x.hd.HESOLUONG,
                        LUONG_THOA_THUAN = x.hd.LUONG_THOA_THUAN,
                        THOIHAN = x.hd.THOIHAN,
                        NOIDUNG = x.hd.NOIDUNG,
                        MANV = x.hd.MANV,
                        HOTEN = x.nv != null ? x.nv.HOTEN : null,
                        CCCD = x.nv != null ? x.nv.CCCD : null,
                        DIACHI = x.nv != null ? x.nv.DIACHI : null,
                        NGAYSINH = x.nv != null && x.nv.NGAYSINH.HasValue ? x.nv.NGAYSINH.Value.ToString("dd/MM/yyyy") : "",
                        IDTD = x.nv != null ? x.nv.IDTD : null,
                        TENTD = x.TENTD,
                        IDQT = x.nv != null ? x.nv.IDQT : null,
                        TENQT = x.TENQT,
                        CREATED_BY = x.hd.CREATED_BY,
                        CREATED_DATE = x.hd.CREATED_DATE,
                        UPDATE_BY = x.hd.UPDATE_BY,
                        UPDATE_DATE = x.hd.UPDATE_DATE,
                        DEL_BY = x.hd.DEL_BY,
                        DEL_DATE = x.hd.DEL_DATE,
                        IDCTY = x.hd.IDCTY
                    }).ToList();
        }
    }
}
