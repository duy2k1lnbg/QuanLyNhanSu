-- ============================================================================
-- B9: Script SQL CHỈ ĐỌC để rà dữ liệu trước khi tái cấu trúc tính lương (13/12/2026)
-- An toàn: KHÔNG có lệnh INSERT / UPDATE / DELETE / DDL.
-- Khuyến nghị: Chạy bằng user HR_TEST (hoặc HR khi chỉ đọc kiểm tra) trong SQL*Plus / SQLcl / SQL Developer.
-- ============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED;
SET PAGESIZE 100;
SET LINESIZE 220;

-- ============================================================================
-- KHỐI 1: Rà soát hồ sơ giả do bản cũ tự sinh ngầm (GetOrProvision*)
-- Tiêu chí theo kế hoạch 13/12/2026:
--   - Thuế     : MA_SO_THUE LIKE 'MST%' AND NGAY_HIEU_LUC = DATE '2026-01-01'
--   - Bảo hiểm : NGAY_BAT_DAU = DATE '2026-01-01'
--   - Công đoàn: LA_DOAN_VIEN = 1 AND NGAY_GIA_NHAP = DATE '2026-01-01'
--   - Kết hợp DATA_ORIGIN = 'UNSPECIFIED' (cột thêm ở V1_38; nếu DB chưa chạy V1_38
--     thì dùng nhánh ELSE của khối kiểm tra động bên dưới).
-- Kèm số hồ sơ đã được TB_BANGLUONG tham chiếu và số phiếu thuộc kỳ đã công bố.
-- ============================================================================

-- 1A. Thống kê tổng hợp hồ sơ nghi tự sinh (tự thích ứng có / chưa có cột DATA_ORIGIN)
DECLARE
    v_has_origin NUMBER;
    v_sql        VARCHAR2(4000);
    v_total      NUMBER;
    v_ref_slips  NUMBER;
    v_pub_slips  NUMBER;
    v_ref_profs  NUMBER;
    v_pub_profs  NUMBER;

    PROCEDURE report_profile(p_label VARCHAR2, p_table VARCHAR2, p_cond VARCHAR2, p_bl_col VARCHAR2) IS
        v_origin_filter VARCHAR2(100) := CASE WHEN v_has_origin = 1 THEN ' AND NVL(p.DATA_ORIGIN, ''UNSPECIFIED'') = ''UNSPECIFIED''' ELSE '' END;
    BEGIN
        v_sql :=
            'SELECT COUNT(DISTINCT p.ID), ' ||
            '       COUNT(DISTINCT CASE WHEN b.IDBL IS NOT NULL THEN p.ID END), ' ||
            '       COUNT(DISTINCT b.IDBL), ' ||
            '       COUNT(DISTINCT CASE WHEN NVL(k.LUONG_CONGBO_LOCKED, 0) = 1 OR b.TRANG_THAI IN (''PUBLISHED'',''APPROVED'',''CONG_BO'',''DA_DUYET'',''PAID'',''DA_CHI_TRA'') THEN p.ID END), ' ||
            '       COUNT(DISTINCT CASE WHEN NVL(k.LUONG_CONGBO_LOCKED, 0) = 1 OR b.TRANG_THAI IN (''PUBLISHED'',''APPROVED'',''CONG_BO'',''DA_DUYET'',''PAID'',''DA_CHI_TRA'') THEN b.IDBL END) ' ||
            'FROM ' || p_table || ' p ' ||
            'LEFT JOIN TB_BANGLUONG b ON b.' || p_bl_col || ' = p.ID ' ||
            'LEFT JOIN TB_KYCONG k ON k.MAKYCONG = b.MAKYCONG ' ||
            'WHERE ' || p_cond || v_origin_filter;
        EXECUTE IMMEDIATE v_sql INTO v_total, v_ref_profs, v_ref_slips, v_pub_profs, v_pub_slips;
        DBMS_OUTPUT.PUT_LINE(
            RPAD(p_label, 14) ||
            ' | Tong ho so nghi gia: ' || LPAD(v_total, 6) ||
            ' | Da tham chieu (ho so/phieu): ' || LPAD(v_ref_profs, 5) || '/' || LPAD(v_ref_slips, 6) ||
            ' | Thuoc ky da cong bo (ho so/phieu): ' || LPAD(v_pub_profs, 5) || '/' || LPAD(v_pub_slips, 6)
        );
    END;
BEGIN
    SELECT CASE WHEN COUNT(*) = 3 THEN 1 ELSE 0 END
      INTO v_has_origin
      FROM USER_TAB_COLUMNS
     WHERE COLUMN_NAME = 'DATA_ORIGIN'
       AND TABLE_NAME IN ('TB_NHANVIEN_THUE', 'TB_NHANVIEN_BAOHIEM_THAM_GIA', 'TB_NHANVIEN_CONG_DOAN_THAM_GIA');

    DBMS_OUTPUT.PUT_LINE('=== [KHOI 1] HO SO GIA TU SINH (DATA_ORIGIN col=' || v_has_origin || ') ===');
    report_profile('THUE',      'TB_NHANVIEN_THUE',              'p.MA_SO_THUE LIKE ''MST%'' AND p.NGAY_HIEU_LUC = DATE ''2026-01-01''', 'PROFILE_THUE_ID');
    report_profile('BAO_HIEM',  'TB_NHANVIEN_BAOHIEM_THAM_GIA',  'p.NGAY_BAT_DAU = DATE ''2026-01-01''',                                  'PROFILE_BH_ID');
    report_profile('CONG_DOAN', 'TB_NHANVIEN_CONG_DOAN_THAM_GIA','p.LA_DOAN_VIEN = 1 AND p.NGAY_GIA_NHAP = DATE ''2026-01-01''',          'PROFILE_CD_ID');
END;
/

-- 1B. Truy vấn SELECT trực tiếp (yêu cầu DB đã chạy V1_38 có cột DATA_ORIGIN)
SELECT 'THUE' AS LOAI_HO_SO,
       COUNT(DISTINCT p.ID) AS SO_HO_SO_NGHI_GIA,
       COUNT(DISTINCT CASE WHEN b.IDBL IS NOT NULL THEN p.ID END) AS SO_HO_SO_DUOC_THAM_CHIEU,
       COUNT(DISTINCT b.IDBL) AS SO_PHIEU_LUONG_THAM_CHIEU,
       COUNT(DISTINCT CASE WHEN NVL(k.LUONG_CONGBO_LOCKED, 0) = 1 OR b.TRANG_THAI IN ('PUBLISHED','APPROVED','CONG_BO','DA_DUYET','PAID','DA_CHI_TRA') THEN b.IDBL END) AS SO_PHIEU_DA_CONG_BO
FROM TB_NHANVIEN_THUE p
LEFT JOIN TB_BANGLUONG b ON b.PROFILE_THUE_ID = p.ID
LEFT JOIN TB_KYCONG k ON k.MAKYCONG = b.MAKYCONG
WHERE p.MA_SO_THUE LIKE 'MST%'
  AND p.NGAY_HIEU_LUC = DATE '2026-01-01'
  AND NVL(p.DATA_ORIGIN, 'UNSPECIFIED') = 'UNSPECIFIED'
UNION ALL
SELECT 'BAO_HIEM' AS LOAI_HO_SO,
       COUNT(DISTINCT p.ID),
       COUNT(DISTINCT CASE WHEN b.IDBL IS NOT NULL THEN p.ID END),
       COUNT(DISTINCT b.IDBL),
       COUNT(DISTINCT CASE WHEN NVL(k.LUONG_CONGBO_LOCKED, 0) = 1 OR b.TRANG_THAI IN ('PUBLISHED','APPROVED','CONG_BO','DA_DUYET','PAID','DA_CHI_TRA') THEN b.IDBL END)
FROM TB_NHANVIEN_BAOHIEM_THAM_GIA p
LEFT JOIN TB_BANGLUONG b ON b.PROFILE_BH_ID = p.ID
LEFT JOIN TB_KYCONG k ON k.MAKYCONG = b.MAKYCONG
WHERE p.NGAY_BAT_DAU = DATE '2026-01-01'
  AND NVL(p.DATA_ORIGIN, 'UNSPECIFIED') = 'UNSPECIFIED'
UNION ALL
SELECT 'CONG_DOAN' AS LOAI_HO_SO,
       COUNT(DISTINCT p.ID),
       COUNT(DISTINCT CASE WHEN b.IDBL IS NOT NULL THEN p.ID END),
       COUNT(DISTINCT b.IDBL),
       COUNT(DISTINCT CASE WHEN NVL(k.LUONG_CONGBO_LOCKED, 0) = 1 OR b.TRANG_THAI IN ('PUBLISHED','APPROVED','CONG_BO','DA_DUYET','PAID','DA_CHI_TRA') THEN b.IDBL END)
FROM TB_NHANVIEN_CONG_DOAN_THAM_GIA p
LEFT JOIN TB_BANGLUONG b ON b.PROFILE_CD_ID = p.ID
LEFT JOIN TB_KYCONG k ON k.MAKYCONG = b.MAKYCONG
WHERE p.LA_DOAN_VIEN = 1
  AND p.NGAY_GIA_NHAP = DATE '2026-01-01'
  AND NVL(p.DATA_ORIGIN, 'UNSPECIFIED') = 'UNSPECIFIED';


-- ============================================================================
-- KHỐI 2: Công ty chưa khai báo VUNG_LUONG (chỉ chạy khi cột V1_49 đã tồn tại)
-- Kiểm tra USER_TAB_COLUMNS trước rồi dùng EXECUTE IMMEDIATE + DBMS_OUTPUT.
-- ============================================================================
DECLARE
    v_col_exists NUMBER;
    v_cnt        NUMBER := 0;
    v_cur        SYS_REFCURSOR;
    v_idcty      NUMBER;
    v_tencty     NVARCHAR2(300);
BEGIN
    SELECT COUNT(*)
      INTO v_col_exists
      FROM USER_TAB_COLUMNS
     WHERE TABLE_NAME = 'TB_CONGTY'
       AND COLUMN_NAME = 'VUNG_LUONG';

    DBMS_OUTPUT.PUT_LINE('=== [KHOI 2] CONG TY CHUA CO VUNG_LUONG ===');
    IF v_col_exists = 0 THEN
        DBMS_OUTPUT.PUT_LINE('Bang TB_CONGTY chua co cot VUNG_LUONG (chua chay migration V1_49__company_wage_region.sql).');
        RETURN;
    END IF;

    OPEN v_cur FOR 'SELECT IDCTY, TENCTY FROM TB_CONGTY WHERE VUNG_LUONG IS NULL ORDER BY IDCTY';
    LOOP
        FETCH v_cur INTO v_idcty, v_tencty;
        EXIT WHEN v_cur%NOTFOUND;
        v_cnt := v_cnt + 1;
        DBMS_OUTPUT.PUT_LINE('  - IDCTY=' || v_idcty || ' | TENCTY=' || NVL(v_tencty, '(trong)'));
    END LOOP;
    CLOSE v_cur;

    DBMS_OUTPUT.PUT_LINE('Tong cong ty thieu VUNG_LUONG: ' || v_cnt);
END;
/


-- ============================================================================
-- KHỐI 3: Trạng thái các trigger liên quan tính lương & lỗi biên dịch (mục 7 kế hoạch 03/12)
-- ============================================================================
SELECT TRIGGER_NAME, TABLE_NAME, STATUS, TRIGGERING_EVENT
FROM USER_TRIGGERS
WHERE TRIGGER_NAME LIKE 'CC_REV%'
   OR TRIGGER_NAME LIKE 'TRG45%'
   OR TRIGGER_NAME LIKE 'TRG_LOCK%'
   OR TRIGGER_NAME IN ('TRG_AUTO_BAOHIEM', 'TRG_AUTO_PHUCAP')
ORDER BY TRIGGER_NAME;

SELECT NAME, TYPE, LINE, TEXT
FROM USER_ERRORS
WHERE TYPE IN ('TRIGGER', 'PROCEDURE')
ORDER BY NAME, LINE;


-- ============================================================================
-- KHỐI 4: Số nhân viên có hợp đồng nhưng chưa có phiếu lương, theo từng kỳ chưa công bố
-- Sử dụng ĐÚNG điều kiện của Bu.CLASS_PAYROLL.PayrollSql.EligibleEmployees:
--   - (nv.DELETED_DATE IS NULL OR nv.DELETED_DATE >= p_start)
--   - hd.DEL_DATE IS NULL
--   - hd.NGAYBATDAU <= p_end AND (hd.NGAYKETTHUC IS NULL OR hd.NGAYKETTHUC >= p_start)
-- ============================================================================
WITH open_periods AS (
    SELECT k.MAKYCONG,
           TO_DATE(TO_CHAR(k.MAKYCONG) || '01', 'YYYYMMDD') AS P_START,
           LAST_DAY(TO_DATE(TO_CHAR(k.MAKYCONG) || '01', 'YYYYMMDD')) AS P_END,
           NVL(k.KHOA, 0) AS KHOA
    FROM TB_KYCONG k
    WHERE NVL(k.LUONG_CONGBO_LOCKED, 0) = 0
      AND k.MAKYCONG BETWEEN 200001 AND 210012
      AND MOD(k.MAKYCONG, 100) BETWEEN 1 AND 12
),
eligible_per_period AS (
    SELECT DISTINCT p.MAKYCONG, p.KHOA, nv.MANV
    FROM open_periods p
    JOIN TB_HOPDONG hd
      ON hd.DEL_DATE IS NULL
     AND hd.NGAYBATDAU <= p.P_END
     AND (hd.NGAYKETTHUC IS NULL OR hd.NGAYKETTHUC >= p.P_START)
    JOIN TB_NHANVIEN nv
      ON nv.MANV = hd.MANV
     AND (nv.DELETED_DATE IS NULL OR nv.DELETED_DATE >= p.P_START)
)
SELECT e.MAKYCONG,
       e.KHOA AS DA_KHOA_CONG,
       COUNT(*) AS TONG_NV_CO_HOP_DONG,
       COUNT(b.IDBL) AS SO_NV_DA_CO_PHIEU,
       COUNT(*) - COUNT(b.IDBL) AS SO_NV_CHUA_CO_PHIEU
FROM eligible_per_period e
LEFT JOIN TB_BANGLUONG b
  ON b.MAKYCONG = e.MAKYCONG
 AND b.MANV = e.MANV
GROUP BY e.MAKYCONG, e.KHOA
ORDER BY e.MAKYCONG DESC;


-- ============================================================================
-- KHỐI 5: Số điều chỉnh lương tay ở các kỳ chưa công bố
-- Căn cứ trong mã nguồn: HRMS.Business/CLASS_PAYROLL/SalaryAdjustmentService.cs (dòng 641-652)
--   ApplyAdjustment ghi dấu vào TB_SYS_LOG với:
--     TEN_BANG   = 'TB_BANGLUONG'
--     HANHDONG   = 'DIEU_CHINH_LUONG'
--     ID_BAN_GHI = TO_CHAR(TB_BANGLUONG.IDBL)
-- ============================================================================
SELECT b.MAKYCONG,
       COUNT(*) AS SO_LUOT_DIEU_CHINH_TAY,
       COUNT(DISTINCT b.IDBL) AS SO_PHIEU_BI_DIEU_CHINH,
       COUNT(DISTINCT b.MANV) AS SO_NV_BI_DIEU_CHINH,
       MIN(l.THOIGIAN) AS DIEU_CHINH_DAU_TIEN,
       MAX(l.THOIGIAN) AS DIEU_CHINH_GAN_NHAT
FROM TB_SYS_LOG l
JOIN TB_BANGLUONG b
  ON TO_CHAR(b.IDBL) = l.ID_BAN_GHI
JOIN TB_KYCONG k
  ON k.MAKYCONG = b.MAKYCONG
WHERE l.TEN_BANG = 'TB_BANGLUONG'
  AND l.HANHDONG = 'DIEU_CHINH_LUONG'
  AND NVL(k.LUONG_CONGBO_LOCKED, 0) = 0
  AND NVL(b.TRANG_THAI, 'DRAFT') NOT IN ('PUBLISHED', 'APPROVED', 'CONG_BO', 'DA_DUYET', 'PAID', 'DA_CHI_TRA')
GROUP BY b.MAKYCONG
ORDER BY b.MAKYCONG DESC;

