-- ============================================================================
-- Rollback V1_51: Xóa SEQ_BANGLUONG (không xóa cột TRANG_THAI nếu đang có dữ liệu phát sinh)
-- ============================================================================
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    v_cnt NUMBER;
BEGIN
    SELECT COUNT(*) INTO v_cnt FROM USER_SEQUENCES WHERE SEQUENCE_NAME = 'SEQ_BANGLUONG';
    IF v_cnt > 0 THEN
        EXECUTE IMMEDIATE 'DROP SEQUENCE SEQ_BANGLUONG';
    END IF;

    DELETE FROM SCHEMA_VERSION WHERE VERSION = '1.51';
    COMMIT;
END;
/

