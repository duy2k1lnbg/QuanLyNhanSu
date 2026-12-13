-- ============================================================================
-- Rollback V1_52: Xóa các cột phân loại trên TB_PHUCAP và TB_KHENTHUONG_KYLUAT
-- ============================================================================
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    PROCEDURE drop_col_if_exists(p_table VARCHAR2, p_col VARCHAR2) IS
        v_cnt NUMBER;
    BEGIN
        SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS WHERE TABLE_NAME = p_table AND COLUMN_NAME = p_col;
        IF v_cnt > 0 THEN
            EXECUTE IMMEDIATE 'ALTER TABLE ' || p_table || ' DROP COLUMN ' || p_col;
        END IF;
    END;
BEGIN
    drop_col_if_exists('TB_PHUCAP', 'NHOM');
    drop_col_if_exists('TB_PHUCAP', 'TINH_BHXH');
    drop_col_if_exists('TB_PHUCAP', 'TINH_THUE');
    drop_col_if_exists('TB_PHUCAP', 'MUC_MIEN_THUE_THANG');
    drop_col_if_exists('TB_KHENTHUONG_KYLUAT', 'LOAI_KHOAN');

    DELETE FROM SCHEMA_VERSION WHERE VERSION = '1.52';
    COMMIT;
END;
/

