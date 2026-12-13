-- ============================================================================
-- Rollback V1_53: Xóa các cột tùy chọn công thức Phần 6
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
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'CACH_TINH_CONG_CHUAN');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'CAN_CU_DON_GIA_OT');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'CHIA_DOAN_LUONG_GIUA_THANG');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'DUNG_CHINH_SACH_OT_CUOI_KY');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'DUNG_NGAY_CONG_CHUAN_DEM');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'LAM_TRON_DEN_DONG');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'CHUYEN_AM_SANG_KY_SAU');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'OT_GIOI_HAN_THANG');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'OT_GIOI_HAN_NAM');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'OT_GIOI_HAN_NAM_MO_RONG');
    drop_col_if_exists('TB_CHINH_SACH_LUONG', 'BO_TRANG_THAI_TUAN_THU_OT');
    drop_col_if_exists('TB_CHINH_SACH_BHXH', 'AP_DUNG_QUY_TAC_14_NGAY');
    drop_col_if_exists('TB_THUE_TNCN_CHINH_SACH', 'CACH_MIEN_THUE_OT');
    drop_col_if_exists('TB_THUE_TNCN_CHINH_SACH', 'THUE_SUAT_KHONG_CU_TRU');
    drop_col_if_exists('TB_THUE_TNCN_CHINH_SACH', 'NGUONG_KHAU_TRU_10');
    drop_col_if_exists('TB_THUE_TNCN_CHINH_SACH', 'THUE_SUAT_KHAU_TRU_10');
    drop_col_if_exists('TB_NHANVIEN_THUE', 'PHUONG_PHAP_KHAU_TRU');
    drop_col_if_exists('TB_NHANVIEN_THUE', 'CAM_KET_08_NAM');

    DELETE FROM SCHEMA_VERSION WHERE VERSION = '1.53';
    COMMIT;
END;
/

