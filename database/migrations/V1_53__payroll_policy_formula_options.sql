-- ============================================================================
-- Migration V1_53: Cột chính sách lương/BHXH/thuế và hồ sơ thuế cho Phần 6 (D1, D2, D3b, D4, D5, D6, D7, D9, D10)
-- Nguyên tắc: MỌI cột đều có DEFAULT giữ nguyên hành vi cũ nên các kỳ trước không thay đổi số liệu.
-- ============================================================================
SET DEFINE OFF
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    v_cnt NUMBER;
    PROCEDURE add_col_if_missing(p_table VARCHAR2, p_col VARCHAR2, p_def VARCHAR2) IS
        v_c NUMBER;
    BEGIN
        SELECT COUNT(*) INTO v_c FROM USER_TAB_COLUMNS WHERE TABLE_NAME = p_table AND COLUMN_NAME = p_col;
        IF v_c = 0 THEN
            EXECUTE IMMEDIATE 'ALTER TABLE ' || p_table || ' ADD (' || p_col || ' ' || p_def || ')';
        END IF;
    END;
BEGIN
    -- 1. TB_CHINH_SACH_LUONG (D1, D2, D5, D6, D7, D9, D10)
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'CACH_TINH_CONG_CHUAN',       'NVARCHAR2(20) DEFAULT ''CO_DINH''');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'CAN_CU_DON_GIA_OT',          'NVARCHAR2(20) DEFAULT ''LUONG_HD''');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'CHIA_DOAN_LUONG_GIUA_THANG', 'NUMBER(1) DEFAULT 0');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'DUNG_CHINH_SACH_OT_CUOI_KY', 'NUMBER(1) DEFAULT 0');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'DUNG_NGAY_CONG_CHUAN_DEM',   'NUMBER(1) DEFAULT 0');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'LAM_TRON_DEN_DONG',          'NUMBER(1) DEFAULT 0');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'CHUYEN_AM_SANG_KY_SAU',      'NUMBER(1) DEFAULT 0');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'OT_GIOI_HAN_THANG',          'NUMBER(6,2) DEFAULT 40');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'OT_GIOI_HAN_NAM',            'NUMBER(6,2) DEFAULT 200');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'OT_GIOI_HAN_NAM_MO_RONG',    'NUMBER(6,2) DEFAULT 300');
    add_col_if_missing('TB_CHINH_SACH_LUONG', 'BO_TRANG_THAI_TUAN_THU_OT',  'NUMBER(1) DEFAULT 0');

    -- 2. TB_CHINH_SACH_BHXH (D3b quy tắc 14 ngày)
    add_col_if_missing('TB_CHINH_SACH_BHXH',  'AP_DUNG_QUY_TAC_14_NGAY',    'NUMBER(1) DEFAULT 0');

    -- 3. TB_THUE_TNCN_CHINH_SACH (D4a, D4b, D4c)
    add_col_if_missing('TB_THUE_TNCN_CHINH_SACH', 'CACH_MIEN_THUE_OT',      'NVARCHAR2(30) DEFAULT ''TOAN_BO_TRONG_GIOI_HAN''');
    add_col_if_missing('TB_THUE_TNCN_CHINH_SACH', 'THUE_SUAT_KHONG_CU_TRU', 'NUMBER(5,4) DEFAULT 0.20');
    add_col_if_missing('TB_THUE_TNCN_CHINH_SACH', 'NGUONG_KHAU_TRU_10',     'NUMBER(18,2) DEFAULT 2000000');
    add_col_if_missing('TB_THUE_TNCN_CHINH_SACH', 'THUE_SUAT_KHAU_TRU_10',  'NUMBER(5,4) DEFAULT 0.10');

    -- 4. TB_NHANVIEN_THUE (D4b: phương pháp khấu trừ & cam kết 08)
    add_col_if_missing('TB_NHANVIEN_THUE', 'PHUONG_PHAP_KHAU_TRU', 'NVARCHAR2(20) DEFAULT ''LUY_TIEN''');
    add_col_if_missing('TB_NHANVIEN_THUE', 'CAM_KET_08_NAM',       'NUMBER(4)');

    SELECT COUNT(*) INTO v_cnt FROM SCHEMA_VERSION WHERE VERSION = '1.53';
    IF v_cnt = 0 THEN
        INSERT INTO SCHEMA_VERSION (VERSION, DESCRIPTION, TYPE, SCRIPT, INSTALLED_BY, INSTALLED_ON, SUCCESS)
        VALUES ('1.53', 'Policy and tax profile option columns for Part 6 (D1-D10)', 'SQL', 'V1_53__payroll_policy_formula_options.sql', USER, SYSTIMESTAMP, 1);
    END IF;
    COMMIT;
END;
/

