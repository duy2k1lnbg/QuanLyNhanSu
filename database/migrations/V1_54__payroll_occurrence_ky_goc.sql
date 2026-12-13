-- ============================================================================
-- Migration V1_54: Cột KY_GOC, TINH_BHXH, TINH_THUE trên TB_KHENTHUONG_KYLUAT
-- Phần 7: Điều chỉnh lương chuyển thành khoản phát sinh (truy lĩnh/truy thu kỳ sau tham chiếu kỳ gốc).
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
    add_col_if_missing('TB_KHENTHUONG_KYLUAT', 'KY_GOC',    'NUMBER(6)');
    add_col_if_missing('TB_KHENTHUONG_KYLUAT', 'TINH_BHXH', 'NUMBER(1) DEFAULT 0');
    add_col_if_missing('TB_KHENTHUONG_KYLUAT', 'TINH_THUE', 'NUMBER(1) DEFAULT 1');

    -- Bảo đảm index tra cứu truy lĩnh/truy thu theo kỳ gốc
    SELECT COUNT(*) INTO v_cnt FROM USER_INDEXES WHERE INDEX_NAME = 'IX_KTKL_KY_GOC';
    IF v_cnt = 0 THEN
        EXECUTE IMMEDIATE 'CREATE INDEX IX_KTKL_KY_GOC ON TB_KHENTHUONG_KYLUAT (KY_GOC, MANV)';
    END IF;

    SELECT COUNT(*) INTO v_cnt FROM SCHEMA_VERSION WHERE VERSION = '1.54';
    IF v_cnt = 0 THEN
        INSERT INTO SCHEMA_VERSION (VERSION, DESCRIPTION, TYPE, SCRIPT, INSTALLED_BY, INSTALLED_ON, SUCCESS)
        VALUES ('1.54', 'Add KY_GOC, TINH_BHXH, TINH_THUE to TB_KHENTHUONG_KYLUAT for Part 7', 'SQL', 'V1_54__payroll_occurrence_ky_goc.sql', USER, SYSTIMESTAMP, 1);
    END IF;
    COMMIT;
END;
/

