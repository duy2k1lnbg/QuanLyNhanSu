# Schema kiểm thử HR_TEST

Thư mục này có 2 script dùng để chạy migration và test **có ghi dữ liệu** mà không đụng vào schema thật `HR`.

| Script | Ai chạy | Việc |
|---|---|---|
| `New-HrTestSchema.ps1` | DBA / người quản trị máy Oracle (SYSDBA) | Tạo lại `HR_TEST` bằng bản sao của `HR` qua Data Pump |
| `Run-PayrollRefactorOnTestSchema.ps1` | Lập trình viên | Chạy V1_48 → V1_49 → V1_50 và test tích hợp tái cấu trúc tính lương trên `HR_TEST` |

## 1. Tạo lại HR_TEST

```powershell
# Xem trước câu lệnh SQL sẽ chạy (không kết nối DB, mật khẩu bị che):
powershell -ExecutionPolicy Bypass -File database\test-schema\New-HrTestSchema.ps1 -PrintSqlOnly
# Tạo lần đầu:
powershell -ExecutionPolicy Bypass -File database\test-schema\New-HrTestSchema.ps1
# HR_TEST đã có (ví dụ quên mật khẩu): xóa rồi tạo lại, phải gõ lại tên schema để xác nhận:
powershell -ExecutionPolicy Bypass -File database\test-schema\New-HrTestSchema.ps1 -DropExisting
```

**Script làm gì:**
- Kết nối `'/ as sysdba'` (xác thực hệ điều hành trên máy chạy Oracle).
- Export `HR` ở **cùng một SCN** vào `DATA_PUMP_DIR`.
- Import với `REMAP_SCHEMA HR → HR_TEST`, giữ bảng, dữ liệu, sequence, procedure, trigger, view; bỏ user, quyền, thống kê, db link.
- Biên dịch lại, rồi **tắt mọi trigger còn tham chiếu `HR`** để test không bao giờ ghi vào dữ liệu thật.
- Xóa file dump khi xong (`-KeepDump` để giữ lại).

**Mật khẩu:**
- Sinh ngẫu nhiên và lưu mã hóa DPAPI tại `artifacts\test-schema\HR_TEST-password.dpapi`. Chỉ tài khoản Windows đã chạy script giải mã được.
- Không in mật khẩu ra màn hình hay log.

**An toàn:**
- Script từ chối schema đích không bắt đầu bằng `HR_TEST` và schema đích trùng nguồn.
- Dừng nếu `HR_TEST` đã tồn tại mà không có `-DropExisting`, nếu còn phiên đang đăng nhập `HR_TEST`, hoặc nếu đang có job Data Pump `HRTEST_*` chạy.

**Lưu ý dữ liệu và dung lượng:**
- Bản sao chứa **toàn bộ dữ liệu của `HR`** (hồ sơ nhân viên, lương, tài khoản ứng dụng) trong cùng database.
- Cần chỗ trống cỡ dung lượng `HR` (dump gần nhất khoảng 1 GB) ở tablespace `USERS` và ở `DATA_PUMP_DIR`.
- `-MetadataOnly` chỉ sao cấu trúc, nhưng khi đó test tích hợp không có dữ liệu để chạy.

**Kết quả** nằm trong `artifacts\test-schema\<thời điểm>\`:
- `create_hr_test.sql`: câu lệnh đã chạy, mật khẩu bị che;
- `create_hr_test.log`: kết quả, gồm số đối tượng theo loại, đối tượng INVALID, trigger bị tắt, số nhân viên, danh sách kỳ công;
- log export/import của Data Pump.

**Sau khi tạo, đọc kỹ 2 mục trong `create_hr_test.log`:**
- **Đối tượng INVALID:** thường là view hoặc synonym trỏ sang `AI_OWNER`/`AI_READONLY`. Phần tính lương không dùng các đối tượng này.
- **Trigger bị tắt:** trigger tính lương bị tắt vì còn ghi cứng `HR.` thì test trên `HR_TEST` không phản ánh đúng `HR`. Cần sửa mã trigger đó (bỏ tiền tố schema) trong migration.

## 2. Chạy migration và test trên HR_TEST

```powershell
powershell -ExecutionPolicy Bypass -File database\test-schema\Run-PayrollRefactorOnTestSchema.ps1
```

**Thứ tự lấy mật khẩu:** biến môi trường `HRMS_TEST_DB_PASSWORD` → file DPAPI ở trên → hỏi khi chạy.

**Các bước:**
1. Kiểm tra `USER` đúng là `HR_TEST`.
2. Chạy V1_48, V1_49, V1_50 rồi `V1_50_verify`. Gặp lỗi thì dừng và chỉ ra file rollback.
3. Build API, Desktop và test ra thư mục tạm.
4. Chạy `PayrollRefactorIntegrationTests` trên kỳ `-Period` (mặc định 202610; kỳ phải **đã khóa công, chưa công bố lương**).

File cấu hình test có mật khẩu chỉ nằm trong thư mục tạm và bị xóa khi xong. Log và kết quả test (`.trx`) nằm trong `artifacts\payroll-refactor-test-<thời điểm>\`.

**Tham số khác:**
- `-SkipMigrations`: chỉ chạy test.
- `-SkipTests`: chỉ chạy migration.
- `-DataSource`: mặc định `localhost:1521/orcl`.
