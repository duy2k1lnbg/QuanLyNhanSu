-- ============================================================================
-- Script CHỈ ĐỌC (Phần 7 §9.3): Đếm số điều chỉnh tay ở các kỳ CHƯA công bố
-- Không sửa dữ liệu. Dùng để rà soát trước khi chuyển đổi điều chỉnh tay sang khoản phát sinh.
-- ============================================================================
SET LINESIZE 220
SET PAGESIZE 100

PROMPT === 1. Số dòng chi tiết điều chỉnh tay trên TB_BANGLUONG_CT ở các kỳ chưa công bố ===
SELECT b.MAKYCONG,
       COUNT(DISTINCT b.IDBL) AS SO_PHIEU_CO_DIEU_CHINH,
       COUNT(*) AS SO_DONG_DIEU_CHINH,
       NVL(SUM(ct.THANH_TIEN), 0) AS TONG_TIEN_DIEU_CHINH
FROM TB_BANGLUONG_CT ct
JOIN TB_BANGLUONG b ON b.IDBL = ct.IDBL
JOIN TB_KYCONG k ON k.MAKYCONG = b.MAKYCONG
WHERE NVL(k.LUONG_CONGBO_LOCKED, 0) = 0
  AND NVL(b.TRANG_THAI, 'DRAFT') NOT IN ('PUBLISHED','APPROVED','CONG_BO','DA_DUYET','PAID','DA_CHI_TRA')
  AND (ct.MA_KHOAN_MUC LIKE 'DIEU_CHINH%' OR ct.CONG_THUC_DIEN_GIAI LIKE '%Điều chỉnh%')
GROUP BY b.MAKYCONG
ORDER BY b.MAKYCONG DESC;

PROMPT === 2. Số bản ghi log DIEU_CHINH_LUONG ở các kỳ chưa công bố ===
SELECT b.MAKYCONG, COUNT(*) AS SO_LAN_DIEU_CHINH
FROM TB_SYS_LOG l
JOIN TB_BANGLUONG b ON TO_CHAR(b.IDBL) = l.ID_BAN_GHI
JOIN TB_KYCONG k ON k.MAKYCONG = b.MAKYCONG
WHERE l.TEN_BANG = 'TB_BANGLUONG'
  AND l.HANHDONG = 'DIEU_CHINH_LUONG'
  AND NVL(k.LUONG_CONGBO_LOCKED, 0) = 0
GROUP BY b.MAKYCONG
ORDER BY b.MAKYCONG DESC;

