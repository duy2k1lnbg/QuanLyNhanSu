# Khôi phục schema lương sau sự cố 03/12/2026

## Sự cố
Claude Code chạy toàn bộ bộ test, trong đó có `DiagnosticIdbl1934Tests.Test_02` (bản build cũ trong `HRMS.Tests\bin\Debug`). Test này DROP … PURGE trên DB thật `localhost:1521/orcl` (HR) rồi thất bại trước khi tạo lại. Kết quả chẩn đoán (chỉ đọc) ngày 03/12/2026:

| Hạng mục | Trạng thái |
|---|---|
| 19 bảng V1_16 (`TB_PAYROLL_CALCULATION_RUN`, 4 bảng chính sách + `_BHXH_VUNG`, `_THUE_TNCN_BAC`, 3 bảng hồ sơ NV, `TB_NGUOI_PHU_THUOC`, 6 bảng chi tiết bảng lương, 2 bảng quyết toán thuế) | **Mất hết**, không có trong thùng rác (PURGE) |
| 19 sequence `SEQ_*` tương ứng | **Mất** |
| `TRG_LOCK_*` (6), `TRG45_FREEZE_01..05/10/23` (nằm trên các bảng bị xóa) | **Mất** |
| 32 cột lương của `TB_BANGLUONG` (`TRANG_THAI`, `POLICY_*`, `PROFILE_*`, `RUN_ID`, các khoản BH/thuế…) | **Mất** (còn 31 cột gốc) |
| Constraint `FK_BL_*`, `UQ_BANGLUONG_*`, `CK_BL_LEGACY`, `UQ_BCCT/TC/NVPC/KTKL/UL_ID_MANV` | **Mất** |
| Đối tượng INVALID | `TRG45_PAYROLL_FROZEN` (tham chiếu cột đã mất, nên **mọi INSERT/UPDATE vào TB_BANGLUONG đang lỗi**), `CC_REV_ADJUST/FRAME/SHIFT`, `ADD_JOB_HISTORY`, `TRG_AUTO_BAOHIEM` |
| `TB_BANGLUONG` | 1.752 dòng: kỳ 202601–202608 có 194 dòng/kỳ (khớp bản sao lưu), **kỳ 202609 có 200 dòng tạo sau ngày sao lưu** |

**Bản sao lưu:** `D:\QL_NS\deploy_vps\HR_BACKUP.DMP` (expdp schema HR, 13/10/2026 05:21, directory `HRMS_EXPORT_DIR`). Migration cuối cùng đã chạy là V1_46 (12/10), nên **cấu trúc trong bản sao lưu trùng với cấu trúc ngay trước sự cố**.

**Phần không khôi phục được:** dữ liệu nhập vào 19 bảng sau 13/10 (hồ sơ BH/CĐ/thuế, người phụ thuộc, chính sách sửa sau 13/10), chi tiết tính lương và lần tính của kỳ 202609. 200 phiếu kỳ 202609 sẽ được đánh dấu `CAN_TINH_LAI` và **phải tính lại** (kỳ đang mở, chưa công bố).

## Các bước (user HR có quyền DBA và DATAPUMP_IMP_FULL_DATABASE)

0. `impdp … SQLFILE=restore_ddl_20261203.sql`: chỉ trích DDL từ bản sao lưu ra file để đối chiếu, không import gì.
1. `impdp TABLES=HR.<19 bảng> TABLE_EXISTS_ACTION=SKIP`: tạo lại 19 bảng kèm dữ liệu, index, constraint, trigger gắn trên bảng (gồm `TRG_LOCK_*`, `TRG45_FREEZE_*`).
2. `impdp SCHEMAS=HR INCLUDE=SEQUENCE:"IN (… 19 sequence …)"`.
3. `impdp TABLES=HR.TB_BANGLUONG REMAP_TABLE=TB_BANGLUONG:TB_BANGLUONG_BK20261013 EXCLUDE=CONSTRAINT,REF_CONSTRAINT,TRIGGER,INDEX,GRANT`: bảng phụ chỉ để lấy lại số liệu, không động vào bảng thật.
4. `ALTER TABLE TB_BANGLUONG ADD (…32 cột…)` đúng kiểu dữ liệu và DEFAULT như trong DDL ở bước 0, rồi `UPDATE TB_BANGLUONG b SET (…32 cột…) = (SELECT … FROM TB_BANGLUONG_BK20261013 k WHERE k.IDBL=b.IDBL)` cho 1.552 dòng cũ.
5. 200 dòng kỳ 202609: `TRANG_THAI='CAN_TINH_LAI'`, `IS_LEGACY=0`, các cột tham chiếu để NULL.
6. Tạo lại các constraint đã mất (lấy nguyên văn từ DDL bước 0). Nếu có constraint nào không tạo được thì **dừng lại và báo**, không ép tạo.
7. Đồng bộ 19 sequence ≥ MAX(ID)+1 (cũng chính là nguyên nhân gốc của lỗi ORA-00001 trong ảnh chụp).
8. Biên dịch lại các đối tượng INVALID, rồi chạy lại `check_payroll_schema_after_teardown_20261203.sql`.
9. Giữ lại bảng `TB_BANGLUONG_BK20261013` để đối chiếu; chỉ xóa khi người dùng đồng ý.

Mỗi bước dừng ngay khi gặp lỗi. Log Data Pump được ghi vào `D:\QL_NS\deploy_vps\restore_*_20261203.log`.

## Kết quả đã chạy (03/12/2026, 12:44–12:50)

| Bước | Kết quả |
|---|---|
| 0. SQLFILE | `deploy_vps\restore_ddl_20261203.sql` |
| 1. 19 bảng | Đã import, 0 lỗi (ví dụ `TB_NHANVIEN_THUE` 202, `TB_BANGLUONG_CT` 5.637, `TB_BANGLUONG_CT_SOURCE` 50.655, `TB_PAYROLL_CALCULATION_RUN` 8 dòng). Kèm theo `TRG45_FREEZE_01..05/10/23` |
| 2. 19 sequence | Đã import |
| 3. Bảng phụ | `TB_BANGLUONG_BK20261013` (1.552 dòng), **giữ lại** |
| 4. 32 cột TB_BANGLUONG | Đã thêm lại theo DDL gốc; chép lại 1.552 dòng (`DIFF_VS_BACKUP=0`). 200 dòng kỳ 202609 được đánh dấu `CAN_TINH_LAI`. Tạm tắt `TRG45_PAYROLL_FROZEN` chỉ trong lúc UPDATE, đã bật lại và VALID. Script: `restore_step4_bangluong_columns_20261203.sql` |
| 5. Constraint, sequence, biên dịch | `UQ_BANGLUONG_MANV_KYCONG`, `UQ_BANGLUONG_ID_MANV`, `CK_BL_LEGACY` đã tạo lại. 19 sequence đều > MAX(ID). Biên dịch lại thành công; chỉ còn `ADD_JOB_HISTORY` INVALID (thủ tục mẫu của schema HR, đã INVALID từ trước). Script: `restore_step5_constraints_sequences_20261203.sql` |
| 6. Kiểm tra | 19/19 bảng, 19/19 sequence, `TB_BANGLUONG` 63 cột; trạng thái phiếu và khóa kỳ giống hệt trước sự cố |

**Phát hiện thêm:** `FK_BL_*`, `UQ_*_ID_MANV` và **các trigger `TRG_LOCK_*` không có trong bản sao lưu**, tức là DB này chưa từng cài chúng. Test 07 lỗi là do vậy. V1_48 đã được sửa để **tạo mới** các trigger này thay vì yêu cầu chúng có sẵn. Lưu ý: file rollback của V1_48 sẽ tạo lại bản V1_37 (chặn tuyệt đối), chứ không xóa trigger.

**Việc còn lại cho người dùng:** tính lại lương kỳ 202609 (200 phiếu `CAN_TINH_LAI`), và nhập lại các thay đổi hồ sơ BH/CĐ/thuế, người phụ thuộc, chính sách đã làm sau ngày 13/10 (nếu có).
