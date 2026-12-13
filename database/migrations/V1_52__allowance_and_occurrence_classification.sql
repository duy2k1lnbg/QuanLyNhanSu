-- ============================================================================
-- Migration V1_52: Phân loại danh mục phụ cấp (TB_PHUCAP) và khen thưởng/kỷ luật (TB_KHENTHUONG_KYLUAT)
-- Phần 6 (D8): Thay việc đoán theo tên bằng cột cấu hình rõ ràng; điền sẵn theo quy tắc hiện hành để số không đổi.
-- ============================================================================
SET DEFINE OFF
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    v_cnt NUMBER;
BEGIN
    -- 1. TB_PHUCAP: NHOM, TINH_BHXH, TINH_THUE, MUC_MIEN_THUE_THANG
    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_PHUCAP' AND COLUMN_NAME = 'NHOM';
    IF v_cnt = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TB_PHUCAP ADD (NHOM NVARCHAR2(30))';
    END IF;

    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_PHUCAP' AND COLUMN_NAME = 'TINH_BHXH';
    IF v_cnt = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TB_PHUCAP ADD (TINH_BHXH NUMBER(1))';
    END IF;

    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_PHUCAP' AND COLUMN_NAME = 'TINH_THUE';
    IF v_cnt = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TB_PHUCAP ADD (TINH_THUE NUMBER(1) DEFAULT 1)';
    END IF;

    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_PHUCAP' AND COLUMN_NAME = 'MUC_MIEN_THUE_THANG';
    IF v_cnt = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TB_PHUCAP ADD (MUC_MIEN_THUE_THANG NUMBER(18,2))';
    END IF;

    -- Điền sẵn theo quy tắc hiện hành để số liệu kỳ hiện tại không thay đổi
    EXECUTE IMMEDIATE q'[
        UPDATE TB_PHUCAP
        SET NHOM = CASE
                WHEN LOWER(NVL(TENPC, '')) LIKE '%chuyên cần%' OR LOWER(NVL(TENPC, '')) LIKE '%chuyen can%' THEN 'CHUYEN_CAN'
                WHEN LOWER(NVL(TENPC, '')) LIKE '%ăn ca%' OR LOWER(NVL(TENPC, '')) LIKE '%an ca%' OR LOWER(NVL(TENPC, '')) LIKE '%cơm%' OR LOWER(NVL(TENPC, '')) LIKE '%tiền ăn%' THEN 'AN_CA'
                WHEN LOWER(NVL(TENPC, '')) LIKE '%trách nhiệm%' OR LOWER(NVL(TENPC, '')) LIKE '%chức vụ%' OR LOWER(NVL(TENPC, '')) LIKE '%thâm niên%' THEN 'TRACH_NHIEM'
                ELSE 'KHAC'
            END
        WHERE NHOM IS NULL
    ]';

    EXECUTE IMMEDIATE q'[
        UPDATE TB_PHUCAP
        SET TINH_BHXH = CASE WHEN NHOM = 'TRACH_NHIEM' THEN 1 ELSE 0 END
        WHERE TINH_BHXH IS NULL
    ]';

    EXECUTE IMMEDIATE q'[
        UPDATE TB_PHUCAP
        SET TINH_THUE = 1
        WHERE TINH_THUE IS NULL
    ]';

    EXECUTE IMMEDIATE q'[
        UPDATE TB_PHUCAP
        SET MUC_MIEN_THUE_THANG = CASE WHEN NHOM = 'AN_CA' THEN 730000 ELSE 0 END
        WHERE MUC_MIEN_THUE_THANG IS NULL
    ]';

    -- 2. TB_KHENTHUONG_KYLUAT: LOAI_KHOAN (chỉ backfill các kỳ chưa công bố để tôn trọng trigger bất biến V1_45)
    SELECT COUNT(*) INTO v_cnt FROM USER_TAB_COLUMNS WHERE TABLE_NAME = 'TB_KHENTHUONG_KYLUAT' AND COLUMN_NAME = 'LOAI_KHOAN';
    IF v_cnt = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TB_KHENTHUONG_KYLUAT ADD (LOAI_KHOAN NVARCHAR2(30))';
    END IF;

    EXECUTE IMMEDIATE q'[
        UPDATE TB_KHENTHUONG_KYLUAT k
        SET k.LOAI_KHOAN = CASE
                WHEN k.LOAI = 1 THEN 'KHEN_THUONG'
                WHEN k.LOAI = 2 AND (
                    LOWER(NVL(k.LYDO, '') || ' ' || NVL(k.SOQUYETDINH, '')) LIKE '%kỷ luật%'
                    OR LOWER(NVL(k.LYDO, '') || ' ' || NVL(k.SOQUYETDINH, '')) LIKE '%vi phạm nội quy%'
                    OR LOWER(NVL(k.LYDO, '') || ' ' || NVL(k.SOQUYETDINH, '')) LIKE '%phạt vi phạm%'
                ) THEN 'KY_LUAT_KHONG_TRU'
                ELSE 'KHAU_TRU'
            END
        WHERE k.LOAI_KHOAN IS NULL
          AND NOT EXISTS (
              SELECT 1 FROM TB_KYCONG kc
              WHERE kc.MAKYCONG = CASE
                      WHEN k.NAM_APDUNG IS NOT NULL AND k.THANG_APDUNG IS NOT NULL THEN k.NAM_APDUNG * 100 + k.THANG_APDUNG
                      WHEN k.NGAY IS NOT NULL THEN TO_NUMBER(TO_CHAR(k.NGAY, 'YYYYMM'))
                      ELSE -1
                    END
                AND NVL(kc.LUONG_CONGBO_LOCKED, 0) = 1
          )
    ]';

    SELECT COUNT(*) INTO v_cnt FROM SCHEMA_VERSION WHERE VERSION = '1.52';
    IF v_cnt = 0 THEN
        INSERT INTO SCHEMA_VERSION (VERSION, DESCRIPTION, TYPE, SCRIPT, INSTALLED_BY, INSTALLED_ON, SUCCESS)
        VALUES ('1.52', 'Allowance and occurrence classification columns (D8)', 'SQL', 'V1_52__allowance_and_occurrence_classification.sql', USER, SYSTIMESTAMP, 1);
    END IF;
    COMMIT;
END;
/
