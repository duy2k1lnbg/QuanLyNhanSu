# Bộ dữ liệu thử tải 3.000 nhân viên (`HR_TEST`)

Thư mục này phục vụ đo hiệu năng tính lương (Phần 4 của [kế hoạch tái cấu trúc](../../docs/ke-hoach-chi-tiet-tai-cau-truc-tinh-luong-20261213.md)) bằng cách sinh thêm **3.000 nhân viên** cho một kỳ mẫu (`202610`) trên schema kiểm thử độc lập **`HR_TEST`**.

> [!CAUTION]
> **Không bao giờ chạy trên schema `HR` thật.** Cả 2 script đều có chốt bảo vệ `IF USER <> 'HR_TEST' THEN RAISE_APPLICATION_ERROR(-20099, ...)` ở dòng đầu tiên và sẽ tự dừng nếu chạy sai user.

## 1. Điều kiện tiên quyết
1. Schema `HR_TEST` đã được tạo và có đầy đủ cấu trúc bảng + danh mục cơ bản (công ty, phòng ban, bộ phận, chức vụ, loại hợp đồng, ca `PUBLISHED`, quy định chấm công `PUBLISHED`, chính sách lương/BHXH/công đoàn/thuế hiệu lực kỳ `202610` từ bộ `realistic200`).
2. Các migration `V1_48`, `V1_49` (và `V1_50` nếu muốn thử cả bảng `TB_PAYROLL_RUN_ISSUE` / `TB_PAYROLL_EXCLUSION`) đã được áp dụng trên `HR_TEST`.
3. Kỳ `202610` trên `HR_TEST` chưa bị khóa bất biến (`LUONG_CONGBO_LOCKED = 0`).

## 2. Thứ tự chạy
1. **Sinh dữ liệu 3.000 nhân viên:**
   ```sql
   -- Đăng nhập bằng HR_TEST (KHÔNG dùng HR)
   @database/synthetic3000/seed_3000_hr_test.sql
   ```
   - Sinh 3.000 nhân viên trong dải riêng `MANV = 300001..303000` (`EMPLOYEE_CODE = 'SYN3K_0001'..'SYN3K_3000'`), không đụng chạm 200 nhân viên gốc.
   - Tạo đủ hợp đồng, bảng công chi tiết 31 ngày đã công bố (`IDLANTINH = 30000001`, `DU_DIEUKIEN_CHOT = 1`), lịch làm việc, phụ cấp, tạm ứng (~10%), người phụ thuộc (~33%).
   - **Cố ý để 30 nhân viên cuối (`MANV 302971..303000`) chưa có hồ sơ BHXH/CĐ/Thuế** để kiểm thử thực tế luồng:
     - Tính lương bỏ qua 30 người (`PARTIAL_SUCCESS`),
     - Mở `FrmPayrollProfileGeneration` sinh hồ sơ cho 30 người,
     - Chạy `TinhBoSung` cho 30 người.
   - Cuối script tự đặt `TB_KYCONG.KHOA = 1` cho kỳ `202610`.
2. **Đo hiệu năng:**
   - Trỏ kết nối ứng dụng/test về `HR_TEST`, chạy tính lương kỳ `202610` và ghi nhận thời gian (trước và sau Phần 4 batch loader/writer).
   - **Không công bố lương kỳ `202610`** nếu còn muốn xóa dữ liệu bằng script cleanup (vì công bố sẽ bật khóa bất biến `V1_45`).

## 3. Cách xóa sạch sau khi thử nghiệm
```sql
-- Đăng nhập bằng HR_TEST (KHÔNG dùng HR)
@database/synthetic3000/cleanup_3000_hr_test.sql
```
Script chỉ xóa các bản ghi thuộc dải `MANV BETWEEN 300001 AND 303000` và `IDLANTINH = 30000001`, giữ nguyên hoàn toàn dữ liệu gốc của `HR_TEST`.

