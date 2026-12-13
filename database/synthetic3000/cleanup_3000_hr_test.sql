-- ============================================================================
-- B10: Xóa sạch toàn bộ dữ liệu thử tải 3.000 nhân viên trên schema HR_TEST
-- AN TOÀN BẮT BUỘC: Tự dừng ngay nếu USER <> 'HR_TEST'.
-- Chỉ xóa các bản ghi trong dải ID synthetic3000 (MANV 300001..303000).
-- ============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED;
SET DEFINE OFF;
WHENEVER SQLERROR EXIT SQL.SQLCODE ROLLBACK;

DECLARE
    c_period       CONSTANT NUMBER := 202610;
    c_min_manv     CONSTANT NUMBER := 300001;
    c_max_manv     CONSTANT NUMBER := 303000;
    c_run_id       CONSTANT NUMBER := 30000001;
    v_has_v150     NUMBER;
    v_period_froz  NUMBER;
BEGIN
    IF USER <> 'HR_TEST' THEN
        RAISE_APPLICATION_ERROR(-20099, 'TU CHOI THUC THI: Script nay chi duoc chay tren schema HR_TEST. User hien tai = ' || USER);
    END IF;

    SELECT NVL(MAX(NVL(LUONG_CONGBO_LOCKED, 0)), 0) INTO v_period_froz FROM TB_KYCONG WHERE MAKYCONG = c_period;
    IF v_period_froz = 1 THEN
        RAISE_APPLICATION_ERROR(-20097, 'Ky ' || c_period || ' dang bi khoa bat bien (LUONG_CONGBO_LOCKED=1). Khong xoa bang script nay.');
    END IF;

    -- Mở khóa tạm kỳ công nếu đang KHOA=1 để trigger CC_REV không cản
    UPDATE TB_KYCONG SET KHOA = 0 WHERE MAKYCONG = c_period;

    -- Xóa dữ liệu lương phát sinh của dải synthetic3000 (nếu đã chạy thử tính lương)
    DELETE FROM TB_BANGLUONG_THUE_CT       WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_BANGLUONG_CONG_DOAN     WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_BANGLUONG_BAOHIEM       WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_BANGLUONG_OT_COMPLIANCE WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_BANGLUONG_CT_SOURCE     WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_BANGLUONG_CT            WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_BANGLUONG               WHERE MANV BETWEEN c_min_manv AND c_max_manv;

    SELECT COUNT(*) INTO v_has_v150 FROM USER_TABLES WHERE TABLE_NAME IN ('TB_PAYROLL_RUN_ISSUE', 'TB_PAYROLL_EXCLUSION');
    IF v_has_v150 = 2 THEN
        EXECUTE IMMEDIATE 'DELETE FROM TB_PAYROLL_RUN_ISSUE WHERE MANV BETWEEN :1 AND :2' USING c_min_manv, c_max_manv;
        EXECUTE IMMEDIATE 'DELETE FROM TB_PAYROLL_EXCLUSION WHERE MANV BETWEEN :1 AND :2' USING c_min_manv, c_max_manv;
    END IF;

    -- Xóa công, lịch, phụ cấp, tạm ứng, hồ sơ, hợp đồng, nhân viên
    DELETE FROM TB_CONG_PHANDOAN             WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_BANGCONG_CHITIET          WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_CHAMCONG_KQ_NGAY          WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_KYCONGCHITIET             WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_LICH_LAMVIEC              WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_UNGLUONG                  WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_NHANVIEN_PHUCAP           WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_DANG_KY_GIAM_TRU_NPT      WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_NGUOI_PHU_THUOC           WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_NHANVIEN_THUE             WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_NHANVIEN_CONG_DOAN_THAM_GIA WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_NHANVIEN_BAOHIEM_THAM_GIA WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_HOPDONG                   WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_NHANVIEN                  WHERE MANV BETWEEN c_min_manv AND c_max_manv;
    DELETE FROM TB_CHAMCONG_LANTINH          WHERE IDLANTINH = c_run_id;

    COMMIT;
    DBMS_OUTPUT.PUT_LINE('HOAN TAT: Da xoa sach du lieu synthetic3000 (MANV ' || c_min_manv || '..' || c_max_manv || ') tren HR_TEST.');
END;
/

