-- ============================================================================
-- B10: Nhân bộ dữ liệu mẫu lên ~3.000 nhân viên cho 1 kỳ trên schema HR_TEST
-- Mục đích: Đo hiệu năng tính lương & kiểm tra quy mô lớn (Phần 4 kế hoạch 13/12/2026).
-- AN TOÀN BẮT BUỘC:
--   1. Script TỰ DỪNG NGAY nếu USER <> 'HR_TEST'.
--   2. Toàn bộ dữ liệu sinh mới nằm trong dải ID riêng biệt:
--        MANV        : 300001 .. 303000
--        EMPLOYEE_CODE: SYN3K_0001 .. SYN3K_3000
--        SOHD        : SYN3K-HD-0001 .. SYN3K-HD-3000
--        IDBANGCONGCT: 30000001+
--        IDLICH      : 30000001+
--        MABC        : 30000001+
--        IDLANTINH   : 30000001
--      Không ghi đè nhân viên hiện có (< 300000), dễ xóa sạch bằng cleanup_3000_hr_test.sql.
-- ============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED;
SET DEFINE OFF;
WHENEVER SQLERROR EXIT SQL.SQLCODE ROLLBACK;

DECLARE
    c_target_count  CONSTANT NUMBER := 3000;
    c_period        CONSTANT NUMBER := 202610;  -- Kỳ thử hiệu năng (10/2026)
    c_nam           CONSTANT NUMBER := 2026;
    c_thang         CONSTANT NUMBER := 10;
    c_start_date    CONSTANT DATE   := DATE '2026-10-01';
    c_end_date      CONSTANT DATE   := DATE '2026-10-31';
    c_base_manv     CONSTANT NUMBER := 300000;
    c_base_id       CONSTANT NUMBER := 30000000;
    c_run_id        CONSTANT NUMBER := 30000001;

    v_existing      NUMBER;
    v_period_exists NUMBER;
    v_period_frozen NUMBER;
    v_has_origin    NUMBER;
    v_actor_id      NUMBER;
    v_shift_id      NUMBER;
    v_rule_id       NUMBER;
    v_idcty         NUMBER;
    v_idgt_nam      NUMBER;
    v_idgt_nu       NUMBER;
    v_loaihd_chinh  NUMBER;
    v_loaihd_tv     NUMBER;
    v_idpc_1        NUMBER;
    v_idpc_2        NUMBER;
    v_input_rev     NUMBER := 1;

    TYPE t_num_tab IS TABLE OF NUMBER INDEX BY PLS_INTEGER;
    v_pb_ids t_num_tab;
    v_bp_ids t_num_tab;
    v_cv_ids t_num_tab;
    v_pb_cnt PLS_INTEGER := 0;
    v_bp_cnt PLS_INTEGER := 0;
    v_cv_cnt PLS_INTEGER := 0;

    v_manv          NUMBER;
    v_salary        NUMBER;
    v_idpb          NUMBER;
    v_idbp          NUMBER;
    v_idcv          NUMBER;
    v_loaihd        NUMBER;
    v_sohd          VARCHAR2(50);
    v_hoten         NVARCHAR2(100);
    v_cccd          VARCHAR2(20);
    v_day           DATE;
    v_is_sun        NUMBER(1);
    v_day_id        NUMBER := c_base_id;
    v_lich_id       NUMBER := c_base_id;
    v_punch_id      NUMBER := c_base_id;
    v_bh_id         NUMBER := c_base_id;
    v_cd_id         NUMBER := c_base_id;
    v_tax_id        NUMBER := c_base_id;
    v_npt_id        NUMBER := c_base_id;
    v_ul_id         NUMBER := c_base_id;
    v_work_days     NUMBER;
    v_leave_days    NUMBER;
    v_ot_secs       NUMBER;
    v_ngay_cong     NUMBER;
BEGIN
    -- 0. CHỐT AN TOÀN TUYỆT ĐỐI: Chỉ cho phép chạy trên schema HR_TEST
    IF USER <> 'HR_TEST' THEN
        RAISE_APPLICATION_ERROR(-20099, 'TU CHOI THUC THI: Script nay chi duoc chay tren schema HR_TEST. User hien tai = ' || USER);
    END IF;

    -- Kiểm tra đã từng seed chưa (tránh chạy chồng gây trùng khóa)
    SELECT COUNT(*) INTO v_existing FROM TB_NHANVIEN WHERE MANV > c_base_manv AND MANV <= c_base_manv + c_target_count;
    IF v_existing > 0 THEN
        RAISE_APPLICATION_ERROR(-20098, 'Da ton tai ' || v_existing || ' nhan vien synthetic3000 trong HR_TEST. Hay chay cleanup_3000_hr_test.sql truoc.');
    END IF;

    -- Kiểm tra kỳ công mục tiêu chưa bị công bố bất biến
    SELECT COUNT(*), NVL(MAX(NVL(LUONG_CONGBO_LOCKED, 0)), 0)
      INTO v_period_exists, v_period_frozen
      FROM TB_KYCONG WHERE MAKYCONG = c_period;
    IF v_period_frozen = 1 THEN
        RAISE_APPLICATION_ERROR(-20097, 'Ky ' || c_period || ' dang khoa bat bien (LUONG_CONGBO_LOCKED=1). Chon ky khac hoac khoi phuc HR_TEST.');
    END IF;

    -- Đọc danh mục sẵn có trên HR_TEST (từ realistic200)
    SELECT NVL(MIN(IDCTY), 1) INTO v_idcty FROM TB_CONGTY;
    SELECT NVL(MIN(IDUSER), 1) INTO v_actor_id FROM TB_SYS_USER;
    SELECT NVL(MIN(IDGT), 1), NVL(MAX(IDGT), 1) INTO v_idgt_nam, v_idgt_nu FROM TB_GIOITINH;
    SELECT NVL(MIN(LOAIHD), 1), NVL(MAX(LOAIHD), 2) INTO v_loaihd_tv, v_loaihd_chinh FROM TB_LOAIHOPDONG;
    SELECT MIN(IDCAPHIENBAN) INTO v_shift_id FROM TB_CA_PHIENBAN WHERE TRANG_THAI = 'PUBLISHED';
    SELECT MIN(IDQUYDINH)    INTO v_rule_id  FROM TB_QUYDINH_CHAMCONG WHERE TRANG_THAI = 'PUBLISHED';
    SELECT MIN(IDPC), MAX(IDPC) INTO v_idpc_1, v_idpc_2 FROM TB_PHUCAP;

    IF v_shift_id IS NULL OR v_rule_id IS NULL THEN
        RAISE_APPLICATION_ERROR(-20096, 'Thieu phien ban ca (TB_CA_PHIENBAN) hoac quy dinh cham cong (TB_QUYDINH_CHAMCONG) trang thai PUBLISHED tren HR_TEST.');
    END IF;

    FOR r IN (SELECT IDPB FROM TB_PHONGBAN ORDER BY IDPB) LOOP v_pb_cnt := v_pb_cnt + 1; v_pb_ids(v_pb_cnt) := r.IDPB; END LOOP;
    FOR r IN (SELECT IDBP FROM TB_BOPHAN   ORDER BY IDBP) LOOP v_bp_cnt := v_bp_cnt + 1; v_bp_ids(v_bp_cnt) := r.IDBP; END LOOP;
    FOR r IN (SELECT IDCV FROM TB_CHUCVU   ORDER BY IDCV) LOOP v_cv_cnt := v_cv_cnt + 1; v_cv_ids(v_cv_cnt) := r.IDCV; END LOOP;

    IF v_pb_cnt = 0 OR v_bp_cnt = 0 OR v_cv_cnt = 0 THEN
        RAISE_APPLICATION_ERROR(-20095, 'Thieu danh muc phong ban / bo phan / chuc vu tren HR_TEST.');
    END IF;

    SELECT CASE WHEN COUNT(*) = 3 THEN 1 ELSE 0 END INTO v_has_origin
      FROM USER_TAB_COLUMNS
     WHERE COLUMN_NAME = 'DATA_ORIGIN'
       AND TABLE_NAME IN ('TB_NHANVIEN_BAOHIEM_THAM_GIA', 'TB_NHANVIEN_CONG_DOAN_THAM_GIA', 'TB_NHANVIEN_THUE');

    -- Tạo / mở kỳ công c_period nếu chưa có
    IF v_period_exists = 0 THEN
        INSERT INTO TB_KYCONG (MAKYCONG, THANG, NAM, KHOA, TRANGTHAI, IDCTY, NGAYCONGTRONGTHANG, CONG_INPUT_REV, CONG_PUBLISH_REV)
        VALUES (c_period, c_thang, c_nam, 0, 1, v_idcty, 26, 1, 1);
        v_input_rev := 1;
    ELSE
        UPDATE TB_KYCONG SET KHOA = 0 WHERE MAKYCONG = c_period;
        SELECT NVL(CONG_INPUT_REV, 1) INTO v_input_rev FROM TB_KYCONG WHERE MAKYCONG = c_period;
    END IF;

    -- Tạo lượt công bố công giả lập khớp INPUT_REV để engine đọc được trực tiếp
    DELETE FROM TB_CHAMCONG_LANTINH WHERE IDLANTINH = c_run_id;
    INSERT INTO TB_CHAMCONG_LANTINH (
        IDLANTINH, MA_YEU_CAU, REQUEST_HASH, MAKYCONG, TU_NGAY, DEN_NGAY,
        INPUT_REV, EXPECTED_PUBLISH_REV, INPUT_DATA_HASH, PHIENBAN_ENGINE, MUI_GIO,
        TRANG_THAI, BATDAU_TINH, KETTHUC_TINH, CONGBO_LUC, NGUOI_THUC_HIEN, GHI_CHU
    ) VALUES (
        c_run_id, 'SYN3K-REQ-' || c_period, 'SYN3K-HASH-' || c_period, c_period, c_start_date, c_end_date,
        v_input_rev, 1, 'SYN3K-DATAHASH-' || c_period, 'SYN3K', 'Asia/Ho_Chi_Minh',
        'DA_CONG_BO', SYSTIMESTAMP, SYSTIMESTAMP, SYSTIMESTAMP, v_actor_id, 'SYNTHETIC3000 benchmark publish run'
    );

    -- Sinh 3.000 nhân viên + hợp đồng + hồ sơ + bảng công + phát sinh
    FOR i IN 1 .. c_target_count LOOP
        v_manv   := c_base_manv + i;
        v_idpb   := v_pb_ids(MOD(i - 1, v_pb_cnt) + 1);
        v_idbp   := v_bp_ids(MOD(i - 1, v_bp_cnt) + 1);
        v_idcv   := v_cv_ids(MOD(i - 1, v_cv_cnt) + 1);
        v_loaihd := CASE WHEN MOD(i, 50) = 0 THEN v_loaihd_tv ELSE v_loaihd_chinh END;
        v_salary := 8500000 + MOD(i, 20) * 1250000;
        v_sohd   := 'SYN3K-HD-' || LPAD(i, 4, '0');
        v_hoten  := N'Nhân viên thử tải ' || LPAD(i, 4, '0');
        v_cccd   := '03620' || LPAD(i, 7, '0');

        INSERT INTO TB_NHANVIEN (
            MANV, HOTEN, EMPLOYEE_CODE, IDGT, NGAYSINH, CCCD, DIACHI,
            IDPB, IDBP, IDCV, IDCTY, DATHOIVIEC, CREATED_BY, CREATED_DATE
        ) VALUES (
            v_manv, v_hoten, 'SYN3K_' || LPAD(i, 4, '0'),
            CASE WHEN MOD(i, 2) = 0 THEN v_idgt_nam ELSE v_idgt_nu END,
            ADD_MONTHS(DATE '1988-01-01', MOD(i * 7, 180)),
            v_cccd, N'Dữ liệu thử tải 3000 NV - HR_TEST',
            v_idpb, v_idbp, v_idcv, v_idcty, 0, v_actor_id, DATE '2026-01-01'
        );

        INSERT INTO TB_HOPDONG (
            SOHD, MANV, IDCTY, LOAIHD, NGAYBATDAU, NGAYKETTHUC, NGAYKY, HESOLUONG, LUONG_THOA_THUAN
        ) VALUES (
            v_sohd, v_manv, v_idcty, v_loaihd, DATE '2026-01-01', DATE '2027-12-31', DATE '2026-01-01', 1, v_salary
        );

        -- Hồ sơ BHXH / Công đoàn / Thuế (chừa 30 NV cuối thiếu hồ sơ để có thể test luồng bỏ qua & sinh hồ sơ)
        IF i <= c_target_count - 30 THEN
            v_bh_id  := v_bh_id + 1;
            v_cd_id  := v_cd_id + 1;
            v_tax_id := v_tax_id + 1;

            IF v_has_origin = 1 THEN
                EXECUTE IMMEDIATE
                    'INSERT INTO TB_NHANVIEN_BAOHIEM_THAM_GIA (ID, MANV, VUNG_LUONG, THAM_GIA_BHXH, THAM_GIA_BHYT, THAM_GIA_BHTN, THAM_GIA_TNLD_BNN, HUONG_TY_LE_TNLD_UU_DAI, NGAY_BAT_DAU, TRANG_THAI, DATA_ORIGIN, SOURCE_NOTE) ' ||
                    'VALUES (:1, :2, 1, 1, 1, 1, 1, 0, DATE ''2026-01-01'', ''ACTIVE'', ''NHAN_SU_XAC_NHAN'', ''SYNTHETIC3000'')'
                    USING v_bh_id, v_manv;

                EXECUTE IMMEDIATE
                    'INSERT INTO TB_NHANVIEN_CONG_DOAN_THAM_GIA (ID, MANV, LA_DOAN_VIEN, NGAY_GIA_NHAP, TRANG_THAI, DATA_ORIGIN, SOURCE_NOTE) ' ||
                    'VALUES (:1, :2, :3, DATE ''2026-01-01'', ''ACTIVE'', ''NHAN_SU_XAC_NHAN'', ''SYNTHETIC3000'')'
                    USING v_cd_id, v_manv, CASE WHEN MOD(i, 3) = 0 THEN 1 ELSE 0 END;

                EXECUTE IMMEDIATE
                    'INSERT INTO TB_NHANVIEN_THUE (ID, MANV, MA_SO_THUE, IS_CU_TRU, CO_UY_QUYEN_QUYET_TOAN, NGAY_HIEU_LUC, TRANG_THAI, DATA_ORIGIN, SOURCE_NOTE) ' ||
                    'VALUES (:1, :2, :3, 1, 0, DATE ''2026-01-01'', ''ACTIVE'', ''NHAN_SU_XAC_NHAN'', ''SYNTHETIC3000'')'
                    USING v_tax_id, v_manv, v_cccd;
            ELSE
                INSERT INTO TB_NHANVIEN_BAOHIEM_THAM_GIA (ID, MANV, VUNG_LUONG, THAM_GIA_BHXH, THAM_GIA_BHYT, THAM_GIA_BHTN, THAM_GIA_TNLD_BNN, HUONG_TY_LE_TNLD_UU_DAI, NGAY_BAT_DAU, TRANG_THAI)
                VALUES (v_bh_id, v_manv, 1, 1, 1, 1, 1, 0, DATE '2026-01-01', 'ACTIVE');

                INSERT INTO TB_NHANVIEN_CONG_DOAN_THAM_GIA (ID, MANV, LA_DOAN_VIEN, NGAY_GIA_NHAP, TRANG_THAI)
                VALUES (v_cd_id, v_manv, CASE WHEN MOD(i, 3) = 0 THEN 1 ELSE 0 END, DATE '2026-01-01', 'ACTIVE');

                INSERT INTO TB_NHANVIEN_THUE (ID, MANV, MA_SO_THUE, IS_CU_TRU, CO_UY_QUYEN_QUYET_TOAN, NGAY_HIEU_LUC, TRANG_THAI)
                VALUES (v_tax_id, v_manv, v_cccd, 1, 0, DATE '2026-01-01', 'ACTIVE');
            END IF;
        END IF;

        -- Người phụ thuộc (~33% nhân viên)
        IF MOD(i, 3) = 0 THEN
            v_npt_id := v_npt_id + 1;
            INSERT INTO TB_NGUOI_PHU_THUOC (ID, MANV, HO_TEN, MOI_QUAN_HE, NGAY_SINH, THANG_BAT_DAU_GIAM_TRU, TRANG_THAI)
            VALUES (v_npt_id, v_manv, N'Người phụ thuộc ' || i, N'Con', DATE '2018-05-01', 202601, 'ACTIVE');
        END IF;

        -- Phụ cấp hợp đồng
        IF v_idpc_1 IS NOT NULL THEN
            INSERT INTO TB_NHANVIEN_PHUCAP (MANV, IDPC, SOTIEN, TU_NGAY, DEN_NGAY, CACH_TINH)
            VALUES (v_manv, v_idpc_1, 500000 + MOD(i, 5) * 100000, DATE '2026-01-01', DATE '2027-12-31', 'CO_DINH_THANG');
        END IF;
        IF v_idpc_2 IS NOT NULL AND v_idpc_2 <> v_idpc_1 THEN
            INSERT INTO TB_NHANVIEN_PHUCAP (MANV, IDPC, SOTIEN, TU_NGAY, DEN_NGAY, CACH_TINH)
            VALUES (v_manv, v_idpc_2, 730000, DATE '2026-01-01', DATE '2027-12-31', 'THEO_NGAY_CONG');
        END IF;

        -- Tạm ứng (~10% nhân viên)
        IF MOD(i, 10) = 0 THEN
            v_ul_id := v_ul_id + 1;
            INSERT INTO TB_UNGLUONG (IDUL, MANV, NAM, THANG, NGAY, SOTIENUNG, GHICHU)
            VALUES (v_ul_id, v_manv, c_nam, c_thang, 15, 2000000, 'SYNTHETIC3000 advance');
        END IF;

        -- Bảng công chi tiết 31 ngày kỳ 202610 (đã công bố khớp IDLANTINH = c_run_id)
        v_work_days  := 0;
        v_leave_days := 0;
        v_day        := c_start_date;
        WHILE v_day <= c_end_date LOOP
            v_is_sun := CASE WHEN TO_CHAR(v_day, 'DY', 'NLS_DATE_LANGUAGE=ENGLISH') = 'SUN' THEN 1 ELSE 0 END;
            v_day_id := v_day_id + 1;
            v_lich_id := v_lich_id + 1;
            v_ot_secs := 0;

            IF v_is_sun = 1 THEN
                v_ngay_cong := 0;
            ELSE
                v_ngay_cong := 1;
                v_work_days := v_work_days + 1;
            END IF;

            INSERT INTO TB_LICH_LAMVIEC (
                IDLICH, MANV, NGAY, MA_PHANCONG, SO_PHIENBAN, IDCAPHIENBAN, IDQUYDINH,
                BATDAU_KEHOACH, KETTHUC_KEHOACH, TRANG_THAI_PHAN_CONG, LOAI_NGAY, TRANG_THAI, NGUON_PHAN_CONG, TAO_BOI
            ) VALUES (
                v_lich_id, v_manv, v_day, 'SYN3K-' || v_manv || '-' || TO_CHAR(v_day, 'YYYYMMDD'), 1,
                CASE WHEN v_is_sun = 1 THEN NULL ELSE v_shift_id END, v_rule_id,
                CASE WHEN v_is_sun = 1 THEN NULL ELSE v_day + 8/24 END,
                CASE WHEN v_is_sun = 1 THEN NULL ELSE v_day + 17/24 END,
                CASE WHEN v_is_sun = 1 THEN 'NGHI' ELSE 'LAM_VIEC' END,
                CASE WHEN v_is_sun = 1 THEN 'NGHI_TUAN' ELSE 'THUONG' END,
                'PUBLISHED', 'SYNTHETIC3000', v_actor_id
            );

            INSERT INTO TB_CHAMCONG_KQ_NGAY (
                IDLANTINH, IDBANGCONGCT, MANV, MAKYCONG, NGAY,
                INPUT_HASH, INPUT_SNAPSHOT, TRANG_THAI, DU_DIEUKIEN_CHOT,
                GIAY_THUC_TE, GIAY_HUONG_CONG_THUONG, GIAY_OT_XAC_NHAN, GIAY_DEM_TRONG_GIO_THUONG,
                GIAY_DEM_OT, GIAY_DI_MUON_THUC_TE, GIAY_VE_SOM_THUC_TE, GIAY_DI_MUON_VIPHAM, GIAY_VE_SOM_VIPHAM,
                CONG_THUONG_QUYDOI, TAO_LUC
            ) VALUES (
                c_run_id, v_day_id, v_manv, c_period, v_day,
                'SYN3K-' || v_manv || '-' || TO_CHAR(v_day, 'YYYYMMDD'),
                '{"source":"SYNTHETIC3000"}', 'DA_XAC_NHAN', 1,
                CASE WHEN v_is_sun = 1 THEN 0 ELSE 28800 END,
                CASE WHEN v_is_sun = 1 THEN 0 ELSE 28800 END,
                v_ot_secs, 0,
                0, 0, 0, 0, 0,
                v_ngay_cong, SYSTIMESTAMP
            );

            INSERT INTO TB_BANGCONG_CHITIET (
                IDBANGCONGCT, MAKYCONG, MANV, HOTEN, NGAY, THU, KYHIEU, NGAYCONG, NGAYPHEP,
                LANTINH_ID_HIENHANH, TRANGTHAI_CONG, DU_DIEUKIEN_CHOT,
                GIAY_THUC_TE, GIAY_HUONG_CONG_THUONG, GIAY_OT_XAC_NHAN, GIAY_DEM_TRONG_GIO_THUONG,
                GIAY_DEM_OT, GIAY_DI_MUON_THUC_TE, GIAY_VE_SOM_THUC_TE, GIAY_DI_MUON_VIPHAM, GIAY_VE_SOM_VIPHAM,
                CREATED_BY
            ) VALUES (
                v_day_id, c_period, v_manv, v_hoten, v_day,
                TO_CHAR(v_day, 'DY', 'NLS_DATE_LANGUAGE=ENGLISH'),
                CASE WHEN v_is_sun = 1 THEN 'CN' ELSE 'X' END,
                v_ngay_cong, 0,
                c_run_id, 'DA_XAC_NHAN', 1,
                CASE WHEN v_is_sun = 1 THEN 0 ELSE 28800 END,
                CASE WHEN v_is_sun = 1 THEN 0 ELSE 28800 END,
                v_ot_secs, 0,
                0, 0, 0, 0, 0,
                v_actor_id
            );

            v_day := v_day + 1;
        END LOOP;

        INSERT INTO TB_KYCONGCHITIET (MAKYCONG, MANV, HOTEN, IDCTY, TONGNGAYCONG, NGAYPHEP)
        VALUES (c_period, v_manv, v_hoten, v_idcty, v_work_days, v_leave_days);

        IF MOD(i, 500) = 0 THEN
            DBMS_OUTPUT.PUT_LINE('Da tao ' || i || '/' || c_target_count || ' nhan vien synthetic3000...');
        END IF;
    END LOOP;

    -- Khóa sổ kỳ công c_period và đồng bộ INPUT_REV = PUBLISH_REV (tránh trigger CC_REV_LICH làm lệch rev)
    SELECT NVL(CONG_INPUT_REV, 1) INTO v_input_rev FROM TB_KYCONG WHERE MAKYCONG = c_period;
    UPDATE TB_CHAMCONG_LANTINH SET INPUT_REV = v_input_rev WHERE IDLANTINH = c_run_id;
    UPDATE TB_KYCONG
       SET KHOA = 1,
           CONG_PUBLISH_REV = v_input_rev
     WHERE MAKYCONG = c_period;

    COMMIT;
    DBMS_OUTPUT.PUT_LINE('HOAN TAT: Da sinh ' || c_target_count || ' nhan vien (MANV ' || (c_base_manv + 1) || '..' || (c_base_manv + c_target_count) || ') cho ky ' || c_period || ' tren HR_TEST.');
    DBMS_OUTPUT.PUT_LINE('Luu y: 30 nhan vien cuoi (MANV 302971..303000) co y de thieu ho so BH/CD/Thue de test luong bo qua & sinh ho so.');
END;
/

