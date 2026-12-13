-- ============================================================================
-- Rollback V1_54: Xóa index IX_KTKL_KY_GOC và các cột KY_GOC, TINH_BHXH, TINH_THUE
-- ============================================================================
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    v_cnt NUMBER;
    PROCEDURE drop_col_if_exists(p_table VARCHAR2, p_col VARCHAR2) IS
        v_c NUMBER;
    BEGIN
        SELECT COUNT(*) INTO v_c FROM USER_TAB_COLUMNS WHERE TABLE_NAME = p_table AND COLUMN_NAME = p_col;
        IF v_c > 0 THEN
            EXECUTE IMMEDIATE 'ALTER TABLE ' || p_table || ' DROP COLUMN ' || p_col;
        END IF;
    END;
BEGIN
    SELECT COUNT(*) INTO v_cnt FROM USER_INDEXES WHERE INDEX_NAME = 'IX_KTKL_KY_GOC';
    IF v_cnt > 0 THEN
        EXECUTE IMMEDIATE 'DROP INDEX IX_KTKL_KY_GOC';
    END IF;

    drop_col_if_exists('TB_KHENTHUONG_KYLUAT', 'KY_GOC');
    drop_col_if_exists('TB_KHENTHUONG_KYLUAT', 'TINH_BHXH');
    drop_col_if_exists('TB_KHENTHUONG_KYLUAT', 'TINH_THUE');

    DELETE FROM SCHEMA_VERSION WHERE VERSION = '1.54';
    COMMIT;
END;
/

