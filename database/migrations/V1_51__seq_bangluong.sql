-- ============================================================================
-- Migration V1_51: SEQ_BANGLUONG + bảo đảm cột TRANG_THAI cho TB_KHENTHUONG_KYLUAT
-- Phần 4 tái cấu trúc tính lương (ghi theo lô & bỏ suy trạng thái từ TB_SYS_LOG)
-- ============================================================================
SET DEFINE OFF
WHENEVER SQLERROR EXIT SQL.SQLCODE

DECLARE
    v_cnt      NUMBER;
    v_start_id NUMBER;
BEGIN
    -- 1. Tạo SEQ_BANGLUONG bắt đầu từ NVL(MAX(IDBL), 0) + 1 (idempotent)
    SELECT COUNT(*) INTO v_cnt FROM USER_SEQUENCES WHERE SEQUENCE_NAME = 'SEQ_BANGLUONG';
    IF v_cnt = 0 THEN
        SELECT NVL(MAX(IDBL), 0) + 1 INTO v_start_id FROM TB_BANGLUONG;
        EXECUTE IMMEDIATE 'CREATE SEQUENCE SEQ_BANGLUONG START WITH ' || v_start_id || ' INCREMENT BY 1 NOCACHE NOCYCLE';
    END IF;

    -- 2. Bảo đảm TB_KHENTHUONG_KYLUAT có cột TRANG_THAI (chỉ backfill các kỳ chưa công bố để tôn trọng trigger bất biến V1_45)
    SELECT COUNT(*) INTO v_cnt
    FROM USER_TAB_COLUMNS
    WHERE TABLE_NAME = 'TB_KHENTHUONG_KYLUAT' AND COLUMN_NAME = 'TRANG_THAI';

    IF v_cnt = 0 THEN
        EXECUTE IMMEDIATE 'ALTER TABLE TB_KHENTHUONG_KYLUAT ADD (TRANG_THAI NVARCHAR2(20) DEFAULT ''DRAFT'')';
    END IF;

    EXECUTE IMMEDIATE q'[
        UPDATE TB_KHENTHUONG_KYLUAT k
        SET k.TRANG_THAI = NVL((
            SELECT CASE sl.HANHDONG
                     WHEN 'DUYET_PHATSINH' THEN 'APPROVED'
                     WHEN 'THU_HOI_PHATSINH' THEN 'REVOKED'
                     ELSE 'DRAFT'
                   END
            FROM (
                SELECT ID_BAN_GHI, HANHDONG,
                       ROW_NUMBER() OVER (PARTITION BY ID_BAN_GHI ORDER BY THOIGIAN DESC, ID_LOG DESC) AS rn
                FROM TB_SYS_LOG
                WHERE TEN_BANG = 'TB_KHENTHUONG_KYLUAT'
                  AND HANHDONG IN ('DUYET_PHATSINH', 'THU_HOI_PHATSINH', 'THEM_PHATSINH_NHAP', 'SUA_PHATSINH_NHAP')
            ) sl
            WHERE sl.rn = 1 AND sl.ID_BAN_GHI = k.SOQUYETDINH
        ), 'DRAFT')
        WHERE NOT EXISTS (
            SELECT 1 FROM TB_KYCONG kc
            WHERE kc.MAKYCONG = CASE
                    WHEN k.NAM_APDUNG IS NOT NULL AND k.THANG_APDUNG IS NOT NULL THEN k.NAM_APDUNG * 100 + k.THANG_APDUNG
                    WHEN k.NGAY IS NOT NULL THEN TO_NUMBER(TO_CHAR(k.NGAY, 'YYYYMM'))
                    ELSE -1
                  END
              AND NVL(kc.LUONG_CONGBO_LOCKED, 0) = 1
        )
    ]';

    -- Ghi nhận SCHEMA_VERSION (idempotent)
    SELECT COUNT(*) INTO v_cnt FROM SCHEMA_VERSION WHERE VERSION = '1.51';
    IF v_cnt = 0 THEN
        INSERT INTO SCHEMA_VERSION (VERSION, DESCRIPTION, TYPE, SCRIPT, INSTALLED_BY, INSTALLED_ON, SUCCESS)
        VALUES ('1.51', 'SEQ_BANGLUONG and TB_KHENTHUONG_KYLUAT.TRANG_THAI', 'SQL', 'V1_51__seq_bangluong.sql', USER, SYSTIMESTAMP, 1);
    END IF;
    COMMIT;
END;
/
