-- ============================================================================
-- Verify V1_51: Kiểm tra SEQ_BANGLUONG >= MAX(IDBL)+1 và TB_KHENTHUONG_KYLUAT.TRANG_THAI
-- ============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    v_cnt     NUMBER;
    v_max_id  NUMBER;
    v_last_no NUMBER;
    v_passed  NUMBER := 0;
BEGIN
    SELECT COUNT(*) INTO v_cnt FROM USER_SEQUENCES WHERE SEQUENCE_NAME = 'SEQ_BANGLUONG';
    IF v_cnt <> 1 THEN
        RAISE_APPLICATION_ERROR(-20951, 'V1_51_verify FAIL: SEQ_BANGLUONG chua ton tai.');
    END IF;
    v_passed := v_passed + 1;

    SELECT NVL(MAX(IDBL), 0) INTO v_max_id FROM TB_BANGLUONG;
    SELECT LAST_NUMBER INTO v_last_no FROM USER_SEQUENCES WHERE SEQUENCE_NAME = 'SEQ_BANGLUONG';
    IF v_last_no <= v_max_id THEN
        RAISE_APPLICATION_ERROR(-20952, 'V1_51_verify FAIL: SEQ_BANGLUONG.LAST_NUMBER (' || v_last_no || ') <= MAX(IDBL) (' || v_max_id || ').');
    END IF;
    v_passed := v_passed + 1;

    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_KHENTHUONG_KYLUAT' AND COLUMN_NAME = 'TRANG_THAI';
    IF v_cnt <> 1 THEN
        RAISE_APPLICATION_ERROR(-20953, 'V1_51_verify FAIL: TB_KHENTHUONG_KYLUAT.TRANG_THAI chua ton tai.');
    END IF;
    v_passed := v_passed + 1;

    SELECT COUNT(*) INTO v_cnt FROM SCHEMA_VERSION WHERE VERSION = '1.51' AND SUCCESS = 1;
    IF v_cnt <> 1 THEN
        RAISE_APPLICATION_ERROR(-20954, 'V1_51_verify FAIL: SCHEMA_VERSION 1.51 chua duoc ghi nhan.');
    END IF;
    v_passed := v_passed + 1;

    DBMS_OUTPUT.PUT_LINE('V1_51_verify PASSED (' || v_passed || '/4).');
END;
/

