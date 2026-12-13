-- ============================================================================
-- Verify V1_54: Kiểm tra KY_GOC, TINH_BHXH, TINH_THUE và IX_KTKL_KY_GOC
-- ============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    v_cnt    NUMBER;
    v_passed NUMBER := 0;
BEGIN
    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS
    WHERE TABLE_NAME = 'TB_KHENTHUONG_KYLUAT' AND COLUMN_NAME IN ('KY_GOC','TINH_BHXH','TINH_THUE');
    IF v_cnt <> 3 THEN RAISE_APPLICATION_ERROR(-20964, 'V1_54_verify FAIL: TB_KHENTHUONG_KYLUAT thieu cot (' || v_cnt || '/3).'); END IF;
    v_passed := v_passed + 1;

    SELECT COUNT(*) INTO v_cnt FROM USER_INDEXES WHERE INDEX_NAME = 'IX_KTKL_KY_GOC';
    IF v_cnt <> 1 THEN RAISE_APPLICATION_ERROR(-20965, 'V1_54_verify FAIL: IX_KTKL_KY_GOC chua ton tai.'); END IF;
    v_passed := v_passed + 1;

    SELECT COUNT(*) INTO v_cnt FROM SCHEMA_VERSION WHERE VERSION = '1.54' AND SUCCESS = 1;
    IF v_cnt <> 1 THEN RAISE_APPLICATION_ERROR(-20966, 'V1_54_verify FAIL: SCHEMA_VERSION 1.54 chua ghi nhan.'); END IF;
    v_passed := v_passed + 1;

    DBMS_OUTPUT.PUT_LINE('V1_54_verify PASSED (' || v_passed || '/3).');
END;
/

