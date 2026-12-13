-- ============================================================================
-- Verify V1_52: Kiểm tra đủ 4 cột trên TB_PHUCAP, cột LOAI_KHOAN trên TB_KHENTHUONG_KYLUAT và đã backfill
-- ============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    v_cnt    NUMBER;
    v_passed NUMBER := 0;
BEGIN
    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS
    WHERE TABLE_NAME = 'TB_PHUCAP' AND COLUMN_NAME IN ('NHOM','TINH_BHXH','TINH_THUE','MUC_MIEN_THUE_THANG');
    IF v_cnt <> 4 THEN RAISE_APPLICATION_ERROR(-20955, 'V1_52_verify FAIL: TB_PHUCAP thieu cot phan loai.'); END IF;
    v_passed := v_passed + 1;

    SELECT COUNT(*) INTO v_cnt FROM TB_PHUCAP WHERE NHOM IS NULL OR TINH_BHXH IS NULL OR TINH_THUE IS NULL;
    IF v_cnt > 0 THEN RAISE_APPLICATION_ERROR(-20956, 'V1_52_verify FAIL: TB_PHUCAP con dong chua backfill.'); END IF;
    v_passed := v_passed + 1;

    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS
    WHERE TABLE_NAME = 'TB_KHENTHUONG_KYLUAT' AND COLUMN_NAME = 'LOAI_KHOAN';
    IF v_cnt <> 1 THEN RAISE_APPLICATION_ERROR(-20957, 'V1_52_verify FAIL: TB_KHENTHUONG_KYLUAT.LOAI_KHOAN chua ton tai.'); END IF;
    v_passed := v_passed + 1;

    SELECT COUNT(*) INTO v_cnt FROM SCHEMA_VERSION WHERE VERSION = '1.52' AND SUCCESS = 1;
    IF v_cnt <> 1 THEN RAISE_APPLICATION_ERROR(-20958, 'V1_52_verify FAIL: SCHEMA_VERSION 1.52 chua ghi nhan.'); END IF;
    v_passed := v_passed + 1;

    DBMS_OUTPUT.PUT_LINE('V1_52_verify PASSED (' || v_passed || '/4).');
END;
/

