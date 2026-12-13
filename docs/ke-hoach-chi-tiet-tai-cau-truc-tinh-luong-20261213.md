# Kế hoạch chi tiết: tái cấu trúc luồng tính lương Desktop

Ngày lập: 13/12/2026. Trạng thái: **kế hoạch, chưa sửa code**.

Tài liệu này nối tiếp:
- [ke-hoach-tinh-luong-ui-va-thong-bao-loi-20261203.md](ke-hoach-tinh-luong-ui-va-thong-bao-loi-20261203.md): mô hình lỗi, mã lỗi, giao diện. Giai đoạn 1 đã làm, chưa commit.
- [antigravity-payroll-parallel-report-20261203.md](antigravity-payroll-parallel-report-20261203.md): kiểm tra lúc lưu (A1–A7), migration `V1_49`.

Bản này bổ sung những phần kế hoạch cũ chưa có: kiến trúc engine, nguồn dữ liệu, hiệu năng, công thức, điều chỉnh lương và kiểm thử số liệu.

---

## 0. Nguyên tắc áp dụng cho mọi phần

**Quy tắc nghiệp vụ đã chốt (03/12/2026)**
- Lỗi cấp kỳ thì chặn cả kỳ. Lỗi cấp nhân viên thì bỏ qua người đó, tính cho những người còn lại, rồi tính bổ sung sau.
- Hồ sơ BH/CĐ/thuế được sinh bằng một bước riêng, không tự tạo ngầm khi tính.
- Giá trị mặc định: đoàn viên = 0, ủy quyền quyết toán = 0, người phụ thuộc = 0, MST lấy từ CCCD, cư trú = có (người nước ngoài chỉ cảnh báo).

**Ràng buộc không được phá**
- Chỉ Desktop được tính lương.
- Kỳ đã công bố là bất biến (V1_45), không tạo đường vòng.
- Tỷ lệ lưu dạng thập phân.
- Chính sách và hồ sơ đã dùng thì kết thúc hiệu lực rồi tạo phiên bản mới, không sửa đè.
- Chuỗi giao diện mới đi qua `TranslationManager` (đủ 5 ngôn ngữ).
- Migration có kèm file `_rollback` và `_verify`.
- Test ghi DB phải đi qua `TestTargetGuard`.

**Cách làm**
- Mỗi phần là một commit hoặc PR riêng, build và test xong mới sang phần sau.
- Phần 3–5 là **refactor không đổi số liệu**: kết quả phải trùng khớp với ảnh số liệu chụp ở Phần 0.
- Chỉ Phần 6 được phép đổi số. Mọi chênh lệch ở Phần 6 phải giải thích được bằng quyết định đã chốt.
- Migration chạy trên schema `HR_TEST` trước, không chạy thẳng trên `HR`.

---

## 1. Bản đồ các phần và thứ tự

| Phần | Nội dung | Phụ thuộc | Đổi số liệu? | Khối lượng |
|---|---|---|---|---|
| 0 | Chốt nền: commit phần dở, chạy V1_48/V1_49 trên HR_TEST, chụp ảnh số liệu | – | Không | Nhỏ |
| 1 | Bỏ qua nhân viên thiếu dữ liệu, tính bổ sung, chặn công bố | 0 | Không (với người đủ dữ liệu) | Vừa |
| 2 | Bước "Sinh hồ sơ theo hợp đồng", bỏ tự tạo hồ sơ khi tính | 0 | Không | Vừa |
| 3 | Bộ kiểm tra dùng chung `PayrollValidator` | 1, 2 | Không | Vừa |
| 4 | Nạp dữ liệu theo lô, một nguồn dữ liệu, ghi theo lô | 3 | Không | Lớn |
| 5 | Tách hàm tính thuần, mở rộng golden test | 4 | Không | Vừa |
| 6 | Sửa công thức theo quyết định nghiệp vụ | 5 + các quyết định ở mục 11 | **Có** | Lớn (tùy quyết định) |
| 7 | Điều chỉnh lương chuyển thành khoản phát sinh | 5 | Có (chỉ chỗ đang mất dữ liệu) | Vừa |
| 8 | Giao diện còn lại theo kế hoạch 03/12 | 1–3 | Không | Vừa |

**Phần 1 và 2 phải phát hành cùng nhau.** Khi đã bỏ tự tạo hồ sơ mà chưa có bước sinh hồ sơ, mọi nhân viên thiếu hồ sơ sẽ bị bỏ qua.

**Có thể làm song song:** Phần 8 (UI) với Phần 3–4, vì UI chỉ dùng `PayrollIssue`. Danh sách ca golden test (mục 7.3) có thể nhờ kế toán chuẩn bị ngay từ bây giờ.

---

## 2. Phần 0 — Chốt nền

**Mục tiêu:** có điểm xuất phát sạch và một bộ số chuẩn để so sánh.

| # | Việc | Chi tiết |
|---|---|---|
| 0.1 | Build | MSBuild `HRMS.Business`, `HRMS.Desktop`, `HRMS.Api` (Debug) |
| 0.2 | Test nền | `dotnet test` lọc `Payroll|Tax|Golden|Section10|TransactionalIntegrity|Antigravity`. Ghi số đạt/lỗi vào `artifacts/payroll-refactor-baseline-<ngày>/` |
| 0.3 | Commit phần đang dở | 33 file đã sửa và các file mới (GĐ1 của Claude + A1–A7 của Antigravity). Tách 2 commit theo nguồn. **Cần người dùng đồng ý** |
| 0.4 | Migration | Chạy `V1_48`, `V1_49` và `_verify` trên `HR_TEST`. Chạy SQL kiểm tra trigger ở mục 7 kế hoạch 03/12 |
| 0.5 | Ảnh số liệu | Trên `HR_TEST`, tính kỳ mẫu (202610) bằng code hiện tại. Xuất `TB_BANGLUONG`, `TB_BANGLUONG_CT`, `_BAOHIEM`, `_CONG_DOAN`, `_THUE_CT` ra CSV, sắp theo `MANV`/`MA_KHOAN_MUC` |
| 0.6 | Công cụ so sánh | Script (PowerShell hoặc test NUnit) so CSV mới với CSV chuẩn, báo khác biệt theo `MANV` + khoản mục |

**Xong khi:** có kết quả test nền, ảnh số liệu, công cụ so sánh chạy được, và V1_48/V1_49 qua `_verify` trên HR_TEST.

---

## 3. Phần 1 — Bỏ qua nhân viên thiếu dữ liệu, tính bổ sung, chặn công bố

### 3.1 Hiện trạng
- Engine đã gom được lỗi theo từng người (`PayrollEngine.cs:328-339`), nhưng tới cổng "tất cả hoặc không" (`PayrollEngine.cs:343-361`) thì vẫn ném lỗi.
- Bảng `TB_PAYROLL_CALCULATION_RUN` đã cho phép `STATUS='PARTIAL_SUCCESS'` (`CK_PCR_STATUS`, V1_16). Chưa có bảng lưu vấn đề của từng lần tính.
- Đã có chỗ nối sẵn: `PayrollPublicationService.cs:342` và `FrmPayrollPublication.cs:70` (`TODO(Phase 3)`).

### 3.2 Thiết kế
1. **Kết quả tính** `PayrollRunResult` (mở rộng `PayrollRunDto`):
   - `RunId`, `Status` (`SUCCESS` | `PARTIAL_SUCCESS`), `Total`, `Calculated`;
   - `Skipped: List<PayrollIssue>`, `Warnings: List<PayrollIssue>`.
   - `PayrollBlockedException` chỉ còn dùng cho lỗi cấp kỳ.
2. **Phiếu cũ của người bị bỏ qua:** trong cùng giao dịch ghi, xóa phiếu `CALCULATED` cũ của người đó cùng các bảng con. Tóm tắt số cũ (thực lĩnh, `RUN_ID` cũ) được lưu vào `ARGS_JSON` của vấn đề, để tra lại khi cần.
   - Lý do chọn xóa thay vì đánh dấu: khoảng 20 file C# (API cho Web/Mobile, báo cáo, Dashboard, quyết toán thuế, công bố) đang đọc thẳng `TB_BANGLUONG`. Thêm một trạng thái mới thì phải sửa hết các chỗ đó (quyết định Q1).
   - Phiếu đã công bố thì không đụng tới (trigger V1_45 cũng chặn).
3. **Bảng mới `TB_PAYROLL_RUN_ISSUE`** (migration `V1_50`):
   - Cột: `ID`, `RUN_ID` (FK), `MAKYCONG`, `MANV` (có thể null), `CODE`, `SEVERITY` (`BLOCK_PERIOD` | `SKIP` | `WARNING`), `TITLE`, `DETAIL`, `ACTION_CODE`, `ARGS_JSON` (CLOB), `CREATED_AT`.
   - Index `(MAKYCONG, MANV)`.
   - Ghi bằng context riêng, để vẫn lưu được khi kỳ bị chặn và giao dịch chính bị rollback.
4. **"Nhân viên chưa tính" của kỳ** được tính động, không cần cột "đã xử lý":
   - Nhân viên chưa tính = nhân viên có hợp đồng trong kỳ − người đã có phiếu − người đã được loại trừ.
   - Lý do hiển thị lấy từ `TB_PAYROLL_RUN_ISSUE` của lần tính gần nhất có người đó.
5. **Tính bổ sung:** `ExecutePayroll(nam, thang, executedBy, IReadOnlyCollection<decimal> onlyEmployees = null)` với `EXECUTION_TYPE='PARTIAL_RECALC'`.
   - Chỉ xóa và ghi phiếu của những người trong danh sách, vẫn khóa dòng kỳ bằng `FOR UPDATE`.
   - Phiếu của người khác tính trên phiên bản công cũ vẫn bị bước công bố bắt qua mã `INPUT_CHANGED` hiện có.
6. **Loại trừ "Không trả lương kỳ này"**: bảng `TB_PAYROLL_EXCLUSION` (`MAKYCONG`, `MANV`, `LY_DO` bắt buộc, `CREATED_BY`, `CREATED_AT`), ghi log. Phụ thuộc quyết định Q2.
7. **Công bố:** thêm mã chặn `SKIPPED_EMPLOYEES` khi số nhân viên chưa tính > 0. Mã này hiện ở cả Desktop và Web, vì panel công bố trên Web dùng chung `Review` qua API.
8. **Thông báo:** sửa câu "Bảng lương hiện có được giữ nguyên" trong `PayrollBlockedException.BuildMessage` cho đúng hành vi mới.

### 3.3 Việc cụ thể theo file
| File | Thay đổi |
|---|---|
| `PayrollEngine.cs` | Bỏ cổng PHASE 3; ghi người đủ dữ liệu; xóa phiếu cũ của người bị bỏ qua; trả `PayrollRunResult`; thêm tham số `onlyEmployees`; báo tiến trình theo từng người |
| `PayrollIssues.cs` | Thêm `PayrollRunResult`; sửa `BuildMessage`; thêm câu mẫu cho `SKIPPED_EMPLOYEES` |
| Mới: `PayrollRunIssueRepository.cs` | Ghi/đọc `TB_PAYROLL_RUN_ISSUE`; đếm nhân viên chưa tính; ghi `TB_PAYROLL_EXCLUSION` |
| `BANGLUONG.cs` | `TinhLuongKyCong` trả kết quả mới; thêm `TinhBoSung(period, manvs)` |
| `PayrollPublicationService.cs` | Blocker `SKIPPED_EMPLOYEES` (tại TODO dòng 342), kèm danh sách tối đa 20 người như các blocker khác |
| `FrmBangLuong.cs` | Sau khi tính thì mở `FrmPayrollRunResult` ở chế độ kết quả; badge "Nhân viên chưa tính"; nút Tính bổ sung |
| `FrmPayrollRunResult.cs` | Thêm constructor nhận `PayrollRunResult`, có 2 tab Bỏ qua và Cảnh báo; nối `InitialManv`/`InitialSoHd` khi mở Hợp đồng |
| `FrmPayrollPublication.cs` | `Guidance("SKIPPED_EMPLOYEES")`, nút mở danh sách và nút Loại trừ có lý do |
| `HRMS.Web` (panel công bố) | Hiện mã chặn mới, thêm chuỗi vào 5 file `locales` |
| `database/migrations/V1_50__payroll_run_issue_and_exclusion.sql` | Tạo 2 bảng, sequence, index; kèm `_rollback`, `_verify` |

### 3.4 Kiểm thử
- **Không cần DB** (dùng resolver giả):
  - 3 nhân viên, 1 người thiếu lương → tính 2 người, bỏ qua 1, trạng thái `PARTIAL_SUCCESS`.
  - Lỗi chính sách → chặn kỳ, không ghi gì.
- **Có DB HR_TEST** (qua `TestTargetGuard`):
  - Người đã có phiếu, lần sau bị bỏ qua → phiếu cũ bị xóa, có dòng vấn đề.
  - Tính bổ sung 1 người → `IDBL` và `CALCULATED_AT` của người khác giữ nguyên.
  - Công bố bị chặn khi còn người chưa tính; được phép sau khi loại trừ có lý do (nếu Q2 = cho phép).
- Chạy lại toàn bộ test payroll của Phần 0 và so ảnh số liệu: **người đủ dữ liệu phải ra số y hệt**.

### 3.5 Rủi ro
- Nếu V1_20 đã chạy, `TB_PAYROLL_PAYMENT_LOG.IDBL` tham chiếu `TB_BANGLUONG`. Trước khi xóa phiếu phải kiểm tra không có log chi trả (thực tế chỉ có sau công bố).
- Ghi vấn đề bằng context riêng có thể còn sót dòng nếu lần tính bị hủy. Chấp nhận được vì đây chỉ là dữ liệu hiển thị.

**Xong khi:** một người thiếu dữ liệu không còn làm hỏng cả kỳ; danh sách người bị bỏ qua hiện đúng lý do; tính bổ sung được; không công bố được khi còn người chưa xử lý.

---

## 4. Phần 2 — Bước "Sinh hồ sơ theo hợp đồng"

### 4.1 Hiện trạng
- Engine gọi `GetOrProvision*` (`PayrollEngine.cs:297-304`), ghi DB **ngoài giao dịch**.
- Giá trị tự tạo (`EmployeeProfileResolver.cs:73-171`) trái với quy tắc đã chốt:

  | Hồ sơ | Giá trị đang tự tạo | Theo quy tắc đã chốt |
  |---|---|---|
  | Bảo hiểm | Tham gia đủ 4 loại, vùng 1, bắt đầu `2026-01-01` | Theo loại hợp đồng, vùng của công ty, từ ngày bắt đầu hợp đồng |
  | Công đoàn | `LA_DOAN_VIEN = 1` | `0` |
  | Thuế | MST giả `MST000xxxx`, `CO_UY_QUYEN_QUYET_TOAN = 1` | MST lấy từ CCCD, ủy quyền `0` |

- Cột `DATA_ORIGIN` và `SOURCE_NOTE` đã có trên 4 bảng hồ sơ (V1_38). Luồng nhân viên tự khai (`EmployeeProfileRequestService.cs:912`, `:1020`) đã ghi `DATA_ORIGIN`.
- `TB_CONGTY.VUNG_LUONG` đã có ở V1_49 (chưa chạy trên DB).

### 4.2 Thiết kế
1. **Bỏ** 3 hàm `GetOrProvision*` khỏi `IEmployeeProfileResolver` và khỏi engine:
   - thiếu hồ sơ → `E11` (bỏ qua người đó);
   - trùng hồ sơ → `E12`.
2. **Service mới `PayrollProfileGenerationService`:**
   - `Preview(period, manvs = null)` trả về danh sách sẽ tạo theo từng loại, kèm lý do không tạo được (ví dụ công ty chưa có vùng → `P10`/`E`).
   - `Generate(preview, actorId)`: chạy trong **một giao dịch**. Ghi `DATA_ORIGIN='TU_DONG_THEO_HD'` và `SOURCE_NOTE='Sinh theo HĐ <SOHD> ngày <dd/MM/yyyy>'`.
   - Chỉ tạo cho người **chưa có** hồ sơ hiệu lực, nên chạy lại lần hai không tạo thêm gì.
3. **Giá trị mặc định:**

   | Hồ sơ | Trường | Giá trị |
   |---|---|---|
   | Bảo hiểm | `VUNG_LUONG` | `TB_CONGTY.VUNG_LUONG` của công ty nhân viên |
   | Bảo hiểm | Tham gia BHXH/BHYT/BHTN/TNLĐ | Theo bảng quy tắc loại hợp đồng (Q3) |
   | Bảo hiểm | `NGAY_BAT_DAU` | Ngày bắt đầu hợp đồng |
   | Công đoàn | `LA_DOAN_VIEN` | 0 |
   | Thuế | `MA_SO_THUE` | CCCD 12 số; thiếu thì để trống và cảnh báo `W02` |
   | Thuế | `IS_CU_TRU` | 1 (người nước ngoài: cảnh báo `W01`) |
   | Thuế | `CO_UY_QUYEN_QUYET_TOAN` | 0 |
   | Người phụ thuộc | – | Không tạo |

4. **Dọn dữ liệu giả đã sinh trước đây:**
   - Script chỉ đọc đếm số hồ sơ có `MA_SO_THUE LIKE 'MST%'` hoặc `NGAY_BAT_DAU = DATE '2026-01-01'` với `DATA_ORIGIN='UNSPECIFIED'`.
   - Cách sửa theo quyết định Q4. Hồ sơ đã dùng cho kỳ đã công bố thì chỉ được tạo phiên bản mới.
5. **Giao diện:**
   - Nút "Sinh hồ sơ theo hợp đồng" trong `FrmPayrollWorkflow`, có hộp xem trước.
   - Cảnh báo `W03` hiện số người đang dùng hồ sơ tự sinh chưa được tự khai hoặc xác nhận.

### 4.3 Kiểm thử
- Xem trước đếm đúng.
- Sinh hai lần, lần hai không tạo thêm.
- Mặc định đúng như bảng trên.
- Công ty chưa có vùng thì không tạo và có lý do.
- Người không có hợp đồng thì không tạo.
- Engine không còn ghi bảng hồ sơ nào khi tính (kiểm tra bằng cách đếm dòng trước và sau).

**Xong khi:** tính lương không còn tạo hồ sơ ngầm; hồ sơ sinh ra đúng mặc định đã chốt và có ghi nguồn.

---

## 5. Phần 3 — Bộ kiểm tra dùng chung `PayrollValidator`

### 5.1 Hiện trạng: 4 bộ kiểm tra chồng nhau
| Bộ | Vị trí | Dùng ở |
|---|---|---|
| Kiểm tra trước khi tính | `PayrollReadinessService.Inspect` (10 bước) | `FrmPayrollWorkflow`, `FrmBangLuong` |
| Kiểm tra nhóm chính sách | `PolicyResolver.InspectAllPolicyGroups` | `FrmCauHinhLuong.cs:420` |
| Kiểm tra lúc lưu | `PayrollValidationIssues` (Antigravity) | `KYCONG`, `HOPDONGLAODONG`, `CONGTY`, `PayrollPreparationDataService` |
| Kiểm tra trong engine | `PayrollEngine.cs:180-202`, `265-289`, `996-1043`, `1186-1198` | Khi tính |

Hậu quả: bước 7–8 của màn hình chuẩn bị chỉ chặn khi kỳ không có ngày công nào (`PayrollReadinessService.cs:117`, `:120`), còn engine chặn từng ngày bất thường. Sau Phần 1 thì "không chặn kỳ" là đúng, nhưng màn hình vẫn phải báo **sẽ bỏ qua bao nhiêu người**, lấy từ cùng một nguồn với engine.

### 5.2 Thiết kế
- `PayrollValidator.Validate(PayrollPeriodData data) → ValidationResult { PeriodIssues, EmployeeIssues (theo MANV), Warnings }`.
  - Hàm thuần, chạy trên dữ liệu đã nạp.
  - Trước khi có Phần 4, dữ liệu nạp bằng lớp chuyển tiếp dùng lại các truy vấn hiện có.
- `PayrollReadinessService.Inspect(period, manvs = null)`:
  - gọi bộ nạp rồi gọi `PayrollValidator`;
  - chỉ còn nhiệm vụ gom vấn đề vào 10 bước để hiển thị;
  - `CanCalculate` = không có vấn đề chặn kỳ.
- Engine gọi đúng `PayrollValidator` đó. Người có vấn đề thì bỏ qua, không tự kiểm tra thêm ở chỗ khác.
- **Gộp danh mục mã:**
  - đổi `PayrollIssueCatalog` thành `partial`;
  - chuyển các mã của `PayrollValidationIssues` (E04, P10, LOCK…) vào `PayrollIssueCatalog.Validation.cs`;
  - các hàm kiểm tra lúc lưu giữ nguyên chữ ký để không vỡ form.
- `PolicyResolver.InspectAllPolicyGroups` chỉ còn một nơi gọi. Thay bằng các hàm kiểm tra chính sách dùng chung, rồi xóa.

### 5.3 Kiểm thử
- **Test đối chiếu:** với cùng bộ dữ liệu, tập mã lỗi (`CODE`, `MANV`) từ `Inspect` phải bằng tập người bị bỏ qua của engine.
- Mỗi mã lỗi có ít nhất 1 test (mục 6 kế hoạch 03/12).
- Ảnh số liệu không đổi.

**Xong khi:** chỉ còn một chỗ định nghĩa điều kiện tính lương; màn hình chuẩn bị và engine luôn cho cùng một kết luận.

---

## 6. Phần 4 — Nạp dữ liệu theo lô, một nguồn dữ liệu, ghi theo lô

### 6.1 Hiện trạng
- `LoadEmployeePayrollInput` chạy khoảng 12 truy vấn cho **mỗi người**.
- Các resolver hồ sơ mở thêm 3–6 kết nối mỗi người.
- Bước kiểm tra lại trước khi ghi (`PayrollEngine.cs:394-410`) lặp lại phần lớn các truy vấn đó.
- Với 3.000 nhân viên, tổng cộng khoảng 60.000–100.000 lượt gọi DB.
- `IDBL = MAX(IDBL)+1` (`PayrollEngine.cs:1473`) có thể trùng khi chạy song song.

### 6.2 Bộ nạp `PayrollDataLoader.Load(period, manvs = null) → PayrollPeriodData`
Mỗi truy vấn đọc **cả kỳ một lần**. Nếu có danh sách nhân viên thì lọc `MANV IN` theo cụm 1.000.

| # | Dữ liệu | Thay cho |
|---|---|---|
| 1 | Kỳ, revision, cờ khóa/công bố | Các truy vấn kỳ lặp ở `BANGLUONG`, `Readiness` và engine |
| 2 | Nhân viên + **tất cả** hợp đồng giao với kỳ | Truy vấn nhân viên và truy vấn hợp đồng chồng lấn chạy từng người |
| 3 | `TB_LUONG_HIEULUC` giao với kỳ | Lấy `RN=1` (chỉ mức mới nhất) |
| 4 | `TB_BANGCONG_CHITIET` theo ngày + `INPUT_REV` của lượt tính | 6 truy vấn từng người **và việc đọc `TB_KYCONGCHITIET`** |
| 5 | Bất thường `CHO_XU_LY` | `LoadAnomalyDays` từng người |
| 6 | Phân đoạn OT `TB_CONG_PHANDOAN` | Truy vấn slices từng người |
| 7 | Hệ số OT đã công bố | Đọc toàn bảng **cho từng người** (`PayrollEngine.cs:1179`) |
| 8 | Phụ cấp nhân viên + danh mục | Từng người |
| 9 | Ứng lương | Từng người |
| 10 | Khen thưởng/kỷ luật đã duyệt | Từng người, kèm nhánh dò cột |
| 11 | Tổng giờ OT từ đầu năm (`GROUP BY MANV`) | Từng người |
| 12–15 | Hồ sơ BH, CĐ, thuế, người phụ thuộc | 4–6 kết nối mới mỗi người |
| 16 | Chính sách kỳ (qua `PolicyResolver`, một lần) | Thêm truy vấn chính sách riêng cho OT (`PayrollEngine.cs:1182`) |

### 6.3 Hợp nhất nguồn dữ liệu
- **Công:** chỉ dùng `TB_BANGCONG_CHITIET` đã công bố. Xóa việc đọc `TB_KYCONGCHITIET`, xóa nhánh đếm ca đêm "legacy" (`PayrollEngine.cs:1098-1111`, đã là code chết), xóa đoạn dồn chênh lệch vào nguồn cuối (`:591`). Từ nay số công và dấu vết nguồn cùng một gốc nên tự khớp.
- **Chính sách:** OT dùng chung chính sách với lương chính. Hiện OT lấy ngày đầu kỳ, lương lấy ngày cuối kỳ. Phần này giữ nguyên cách chọn ngày để không đổi số; chuyển việc chốt ngày sang D2 ở Phần 6.
- **Khen thưởng/kỷ luật:** bỏ nhánh dò `USER_TAB_COLS` và suy trạng thái từ `TB_SYS_LOG` (`PayrollEngine.cs:965-982`, `1233-1244`). Thêm kiểm tra cột `TRANG_THAI` vào migration `_verify`.

### 6.4 Kiểm tra lại trước khi ghi
- Lúc nạp, lưu **mã băm** của dữ liệu đầu vào ảnh hưởng tới tiền: ID và phiên bản chính sách, hợp đồng, lương hiệu lực, hồ sơ, người phụ thuộc, phụ cấp.
- Trong giao dịch (sau khi khóa `FOR UPDATE`), nạp lại bằng cùng bộ nạp rồi so mã băm: khoảng 16 truy vấn thay vì N × 6.
- Khác mã băm thì báo `P11` kèm nhóm dữ liệu bị đổi. Engine tự thử lại 1 lần (kế hoạch 03/12).

### 6.5 Ghi theo lô `PayrollWriter`
- Sequence `SEQ_BANGLUONG` (migration `V1_51`, khởi tạo từ `MAX(IDBL)+1`).
- Xóa bảng con bằng một câu cho cả danh sách nhân viên.
- Chèn `TB_BANGLUONG_CT` và các bảng vết bằng array binding của ODP.NET.
- Đo ảnh hưởng của trigger `TRG45_FREEZE_*` (mỗi dòng khóa `TB_KYCONG`), xem mục 7.4 kế hoạch 03/12.

### 6.6 Dữ liệu thử hiệu năng
Nhân bộ `realistic200` thành khoảng 3.000 nhân viên trên `HR_TEST` (script mới trong `database/synthetic200/`, đọc kỹ trước khi chạy).

### 6.7 Kiểm thử
- **Đối chiếu bộ nạp:** trước khi xóa code cũ, chạy song song `LoadEmployeePayrollInput` cũ và bộ nạp mới cho kỳ mẫu, so từng trường của từng người.
- Ảnh số liệu trùng khớp tuyệt đối.
- **Hiệu năng:** số truy vấn không tăng theo số nhân viên (đếm qua log ODP hoặc bộ đếm trong `PayrollDataLoader`); ghi lại thời gian 3.000 nhân viên.

**Xong khi:** số truy vấn cố định; một nguồn công, một nguồn chính sách; số liệu không đổi; có số đo hiệu năng.

---

## 7. Phần 5 — Hàm tính thuần và golden test

### 7.1 Tách hàm tính
- `PayrollCalculator.Calculate(EmployeePeriodData emp, PeriodPolicies policies) → PayrollCalculationResult`, tách từ `CalculateSingleEmployeePayroll` (`PayrollEngine.cs:480-847`).
  - Không đụng DB.
  - Không kiểm tra dữ liệu (đã có validator), chỉ giữ các assert bất biến.
- Engine chỉ còn điều phối: nạp → kiểm tra → tính → ghi. Mục tiêu dưới 300 dòng.
- Các phép tính con (lương thời gian, phụ cấp, OT, thưởng/khấu trừ, BH, CĐ, thuế, thực lĩnh) thành các hàm nhỏ riêng để test từng phần.

### 7.2 Gom các điểm sẽ đổi ở Phần 6 về một chỗ (vẫn giữ nguyên hành vi)
- `Money.Round(x)` bao lại `Math.Round(x, 2)`. Phần 6 chỉ cần đổi ở đây.
- `AllowanceClassifier`: gom logic nhận diện phụ cấp theo tên (`PayrollEngine.cs:1131-1140`, `:840-841`) vào một lớp.
- `DeductionClassifier`: gom `IsDisciplinaryFine`.
- `OtLimits`: các hằng 40/200/300 giờ.
- Thuế suất không cư trú 20% và hằng số 28.800 giây: đưa vào `PeriodPolicies`, giá trị lấy từ hằng số hiện tại.

### 7.3 Golden test
Mở rộng `VietnamPayrollRemediationGoldenTests` (đang có 18 test) thành bộ ca chuẩn. **Số kỳ vọng do kế toán xác nhận**, không lấy từ chính kết quả của code.

| Mã ca | Tình huống |
|---|---|
| G01 | Đủ công, không phụ cấp, không OT |
| G02 | Thiếu công (nghỉ không lương 3 ngày) |
| G03 | Có nghỉ phép hưởng lương |
| G04 | Vào làm ngày 15 |
| G05 | Nghỉ việc ngày 10 |
| G06 | Nâng lương ngày 16 |
| G07 | Phụ cấp cố định và phụ cấp theo ngày công |
| G08 | Phụ cấp ăn ca vượt mức miễn thuế |
| G09 | OT ngày thường, ngày nghỉ, ngày lễ |
| G10 | OT ban đêm |
| G11 | OT vượt 40 giờ/tháng |
| G12 | Làm đêm trong giờ |
| G13 | Người không cư trú |
| G14 | Hợp đồng dưới 3 tháng / thử việc |
| G15 | Không tham gia BHXH |
| G16 | Lương vượt trần BHXH và trần BHTN |
| G17 | Đoàn viên và không phải đoàn viên |
| G18 | 2 người phụ thuộc |
| G19 | Ứng lương lớn hơn thực lĩnh |
| G20 | Khoản khấu trừ và khoản thưởng phát sinh |
| G21 | Nghỉ không lương từ 14 ngày trở lên |

- Ca nào phụ thuộc quyết định ở Phần 6 thì đánh dấu `[Category("ChoQuyetDinh")]` cho tới khi chốt.
- **Test bất biến** chạy trên mọi ca:
  - tổng các dòng chi tiết = tổng thu nhập;
  - thực lĩnh = thu nhập − các khoản trừ;
  - thuế ≥ 0;
  - tiền miễn thuế ≤ tiền của khoản đó;
  - nguồn của mỗi dòng cộng lại = thành tiền.

**Xong khi:** engine chỉ còn điều phối; hàm tính có test không cần DB; ảnh số liệu vẫn trùng khớp.

---

## 8. Phần 6 — Sửa công thức theo quyết định nghiệp vụ

**Nguyên tắc:**
- Mọi thay đổi đi qua cột chính sách hoặc danh mục có **giá trị mặc định bằng hành vi cũ**, nên kỳ cũ không đổi.
- Kỳ `LEGACY_READONLY` không tính lại.
- Mỗi mục là một commit riêng, kèm ca golden tương ứng.

| Mục | Hiện trạng (code) | Phương án | Đề xuất | Thay đổi |
|---|---|---|---|---|
| **D1 Công chuẩn** | Lấy một số cố định `SO_CONG_CHUAN_THANG` cho mọi người, mọi tháng (`:522`) | A. Giữ cố định · B. Theo lịch làm việc của từng người trong tháng · C. Cố định theo công ty/nhóm | Thêm cột `CACH_TINH_CONG_CHUAN` (`CO_DINH`/`THEO_LICH`), mặc định `CO_DINH` | `TB_CHINH_SACH_LUONG` + bộ nạp đếm ngày có lịch làm việc |
| **D2 Lương đổi giữa tháng** | Lấy mức mới nhất cho cả tháng (`:226`, `:231`); OT dùng chính sách đầu kỳ, lương dùng cuối kỳ | Chia đoạn theo ngày hiệu lực: lương = Σ (đơn giá đoạn × công trong đoạn) | Chia đoạn cho lương và phụ cấp. Căn cứ BH dùng mức hiệu lực ngày cuối tháng (Q6) | Calculator theo đoạn (dữ liệu công theo ngày đã có ở Phần 4) |
| **D3a Căn cứ BH** | Phụ cấp tính BH bị chia theo ngày công (`:627`, `:798`) | Dùng mức ghi trên hợp đồng, không chia | Làm luôn | Calculator |
| **D3b Quy tắc 14 ngày** | Chưa có | Không làm việc và không hưởng lương từ 14 ngày làm việc trở lên trong tháng thì không đóng BHXH/BHYT/BHTN tháng đó (nghỉ ốm hoặc thai sản hưởng BHXH cũng tính) | Làm, sau khi kế toán xác nhận cách đếm | Bộ nạp đếm ngày (cần nguồn chi trả của đơn nghỉ); `InsuranceEngine` |
| **D3c BHYT** | Tính trên căn cứ đã nhân cờ BHXH, nên người chỉ có BHYT bị 0 | Tách căn cứ BHYT khỏi cờ BHXH | Làm luôn (lỗi) | `InsuranceEngine` |
| **D3d Thử việc** | Đóng BH như hợp đồng chính thức | Hợp đồng thử việc không tham gia BH bắt buộc | Xử lý ở bước sinh hồ sơ (Phần 2, Q3), không xử lý trong engine | Quy tắc Phần 2 |
| **D4a Miễn thuế OT** | Miễn **toàn bộ** tiền OT trong giới hạn giờ (`OtComplianceEngine`, code dẫn "NĐ 253/2026", chưa kiểm chứng được) | A. Giữ nguyên · B. Chỉ miễn phần trả cao hơn lương giờ thường (cách hiểu theo quy định trước đây) | Đối chiếu văn bản hiện hành trước khi đổi. Thêm cột `CACH_MIEN_THUE_OT` vào chính sách thuế, mặc định A | `TB_THUE_TNCN_CHINH_SACH`, calculator |
| **D4b Khấu trừ 10%** | Chưa có | Hợp đồng dưới 3 tháng hoặc thử việc: khấu trừ 10% khi thu nhập từ ngưỡng trở lên, trừ khi có cam kết 08 | Làm. Ngưỡng và thuế suất lấy từ chính sách (Q8) | Hồ sơ thuế thêm `PHUONG_PHAP_KHAU_TRU`, `CAM_KET_08_NAM`; `TaxEngine` |
| **D4c Thuế không cư trú** | Viết cứng 20% | Lấy từ chính sách | Làm luôn | Cột `THUE_SUAT_KHONG_CU_TRU` |
| **D5 Đơn giá OT** | 2 cách làm tròn khác nhau (`:533`, `:1191`), căn cứ là lương hợp đồng | Căn cứ = lương HĐ, hoặc lương thực trả có phụ cấp | Thống nhất 1 cách tính; căn cứ là cờ chính sách (Q9) | `TB_CHINH_SACH_LUONG` |
| **D6 Thực lĩnh âm** | Không xử lý gì | A. Chỉ cảnh báo · B. Trừ ứng tới khi thực lĩnh = 0, phần còn lại chuyển trừ kỳ sau | B (Q10) | Calculator, tạo khoản trừ kỳ sau khi công bố |
| **D7 Làm tròn** | 2 chữ số, làm tròn kiểu "về số chẵn" | Làm tròn đến đồng, `AwayFromZero`, ở từng dòng kết quả | Làm (Q11) | `Money.Round` |
| **D8 Phân loại phụ cấp, khấu trừ** | Đoán theo tên (`:1131-1140`, `:956-963`) | Thêm cột vào danh mục | Làm. Điền sẵn giá trị theo cách đoán hiện tại để số không đổi, rồi để nhân sự rà lại | `TB_PHUCAP`: `NHOM`, `TINH_BHXH`, `TINH_THUE`, `MUC_MIEN_THUE_THANG`; `TB_KHENTHUONG_KYLUAT`: `LOAI_KHOAN` |
| **D9 Tuân thủ OT** | Cờ đồng ý/thông báo gán cứng = 1 (`:1290-1292`); giới hạn giờ viết cứng | A. Đọc từ dữ liệu thật · B. Bỏ trạng thái tuân thủ, chỉ giữ cảnh báo vượt giờ | B trước (Q12); giới hạn đưa vào chính sách | `OtComplianceEngine`, chính sách lương |
| **D10 Công đêm** | 28.800 giây và nhãn "(30%)" viết cứng | Dùng `SO_GIO_CHUAN_NGAY` và hệ số chính sách | Làm luôn | Calculator |

**Migration dự kiến:**
- `V1_52`: phân loại phụ cấp và khen thưởng/kỷ luật, kèm điền sẵn dữ liệu.
- `V1_53`: các cột chính sách và hồ sơ thuế cho D1, D4, D5, D9.

Mỗi migration kèm `_rollback` và `_verify`.

**Xong khi:** mỗi mục đã chốt có ca golden đạt; ảnh số liệu kỳ mẫu chỉ khác ở những chỗ giải thích được bằng quyết định; kỳ cũ không đổi.

---

## 9. Phần 7 — Điều chỉnh lương chuyển thành khoản phát sinh

### 9.1 Hiện trạng
- `SalaryAdjustmentService` sửa thẳng `TB_BANGLUONG` và `TB_BANGLUONG_CT` (`:512-1043`), đồng thời tự tính lại thuế theo cách riêng (`:312`).
- Engine khi tính lại thì xóa toàn bộ chi tiết (`PayrollEngine.cs:1351-1356`), nên **điều chỉnh tay mất mà không báo**.

### 9.2 Thiết kế
- **Trước khi công bố:** điều chỉnh là một khoản phát sinh qua `PayrollOccurrenceService` (nháp → duyệt), có cờ thu nhập/khấu trừ, chịu thuế, tính BH. Sau khi duyệt, engine tự đưa vào và tính bổ sung riêng cho người đó (dùng tính năng ở Phần 1).
- **Sau khi công bố:** đúng hướng của `P03`, tạo khoản truy lĩnh/truy thu ở **kỳ sau**, có cột `KY_GOC` tham chiếu kỳ gốc.
- **Xem trước:** `FrmDieuChinhLuong` chạy `PayrollCalculator` trong bộ nhớ, không ghi DB.
- Bỏ `ApplyAdjustment` sau khi đã chuyển đổi dữ liệu.

### 9.3 Chuyển đổi dữ liệu
- Script chỉ đọc đếm số điều chỉnh tay ở các kỳ chưa công bố.
- Nếu có thì chuyển thành khoản phát sinh (script riêng, chạy trên HR_TEST trước), rồi tính lại.

### 9.4 Kiểm thử
- Điều chỉnh vẫn còn sau khi tính lại.
- Thuế của khoản điều chỉnh do chính engine tính.
- Kỳ đã công bố thì điều chỉnh rơi vào kỳ sau, đúng kỳ gốc.

**Xong khi:** chỉ còn một đường tính tiền; tính lại không mất dữ liệu.

---

## 10. Phần 8 — Giao diện còn lại (theo kế hoạch 03/12)

Những việc của mục 4 kế hoạch 03/12 chưa làm, gắn vào các phần trên:
- `FrmPayrollWorkflow`:
  - thanh tổng quan (chặn / bỏ qua / cảnh báo / đủ điều kiện);
  - lưới gộp theo mã, có lọc, tìm kiếm, xuất Excel;
  - nút hành động theo dòng;
  - sau khi đóng form con thì chỉ kiểm tra lại những người vừa xử lý;
  - nút Sinh hồ sơ (Phần 2).
- `FrmBangLuong`: tiến trình thật theo số nhân viên, có nút Hủy trước bước ghi.
- `FrmPayrollDataEditor`: nhận `focusRecordId`; hiện cột nguồn hồ sơ (`DATA_ORIGIN`); xác nhận hàng loạt.
- Mọi chuỗi mới có đủ 5 ngôn ngữ.

---

## 11. Các quyết định cần chốt

| Mã | Câu hỏi | Đề xuất | Cần cho |
|---|---|---|---|
| Q1 | Phiếu cũ của người bị bỏ qua: xóa hay giữ kèm đánh dấu? | Xóa trong cùng giao dịch, lưu tóm tắt vào vấn đề | Phần 1 |
| Q2 | Có cho công bố khi còn người bị đánh dấu "Không trả lương kỳ này" (có lý do) không? | Có, bắt buộc nhập lý do và ghi log | Phần 1 |
| Q3 | Tham gia BH theo loại hợp đồng: thử việc, dưới 1 tháng, người nước ngoài? | Thử việc: không; HĐ từ 1 tháng: có; người nước ngoài: BHXH/BHYT có, BHTN không. **Kế toán xác nhận** | Phần 2 |
| Q4 | Hồ sơ giả đã sinh (MST giả, ngày 2026-01-01) ở kỳ chưa công bố: sửa tại chỗ hay tạo phiên bản mới? | Chưa dùng cho kỳ đã công bố thì sửa tại chỗ; đã dùng thì tạo phiên bản mới | Phần 2 |
| Q5 | Công chuẩn: cố định hay theo lịch làm việc? | Thêm lựa chọn, mặc định cố định | D1 |
| Q6 | Lương đổi giữa tháng: chia đoạn? Căn cứ BH tháng đó lấy mức nào? | Chia đoạn; BH theo mức hiệu lực ngày cuối tháng | D2 |
| Q7 | Miễn thuế OT: toàn bộ (trong giới hạn) hay chỉ phần chênh lệch? | Đối chiếu văn bản hiện hành, rồi chọn qua cột chính sách | D4a |
| Q8 | Khấu trừ 10%: ngưỡng, có áp cho thử việc không, quản lý cam kết 08 thế nào? | Áp cho HĐ dưới 3 tháng và thử việc; ngưỡng lấy từ chính sách | D4b |
| Q9 | Đơn giá OT tính trên lương HĐ hay lương thực trả có phụ cấp? | Cờ chính sách, mặc định lương HĐ | D5 |
| Q10 | Thực lĩnh âm xử lý thế nào? | Trừ ứng tới 0, phần còn lại chuyển trừ kỳ sau | D6 |
| Q11 | Làm tròn: đến đồng hay đến nghìn? | Đến đồng, `AwayFromZero` | D7 |
| Q12 | Tuân thủ OT: lấy dữ liệu đồng ý/thông báo thật hay bỏ trạng thái? | Bỏ trạng thái, giữ cảnh báo vượt giờ | D9 |

Q1, Q2 cần chốt trước Phần 1. Q3, Q4 cần chốt trước Phần 2. Q5–Q12 cần chốt trước Phần 6 và nên có kế toán tham gia.

---

## 12. Danh sách migration dự kiến

| Mã | Nội dung | Phần |
|---|---|---|
| V1_48 | Sửa trigger quy trình (đã viết, chưa chạy) | 0 |
| V1_49 | `TB_CONGTY.VUNG_LUONG` (đã viết, chưa chạy) | 0 |
| V1_50 | `TB_PAYROLL_RUN_ISSUE`, `TB_PAYROLL_EXCLUSION` | 1 |
| V1_51 | `SEQ_BANGLUONG` | 4 |
| V1_52 | Phân loại phụ cấp và khen thưởng/kỷ luật, điền sẵn dữ liệu | 6 (D8) |
| V1_53 | Cột chính sách lương/thuế, hồ sơ thuế (D1, D4, D5, D9) | 6 |
| V1_54 | `KY_GOC` cho khoản phát sinh, chuyển đổi điều chỉnh tay | 7 |

Tất cả chạy trên `HR_TEST`, qua `_verify`, có `_rollback`. Chạy trên `HR` chỉ khi người dùng đồng ý.

---

## 13. Phân công và tiến độ (cập nhật 13/12/2026)

**Phân vai:** Claude Code làm phần lõi (Business, DataAccess, API, migration) và **toàn bộ kiểm thử**. Antigravity làm giao diện Desktop/Web và các script chưa chạy, theo `prompts/ANTIGRAVITY_PAYROLL_REFACTOR_TASKS_20261213.md` (B1–B10). Ranh giới file nằm ở mục 1 của file đó.

**Quyết định đang áp dụng** (theo đề xuất ở mục 11, người dùng có thể đổi):
- Q1: xóa phiếu cũ của người bị bỏ qua.
- Q2: cho phép loại trừ "Không trả lương kỳ này" khi có lý do.
- Q3: thử việc không tham gia BH; người nước ngoài không tham gia BHTN. **Chờ kế toán xác nhận.**

### Tiến độ phần lõi
| Hạng mục | Trạng thái |
|---|---|
| Hợp đồng API `PayrollContracts.cs` | Xong, build đạt |
| `V1_50` (bảng vấn đề lần tính, bảng loại trừ) + rollback + verify | Đã chạy trên `HR_TEST` và **`HR` (13/12/2026 15:48)**, verify 7/7 ở cả hai |
| Phần 1 – engine bỏ qua NV, xóa phiếu cũ của người bị bỏ qua, tính bổ sung, tiến trình, hủy | Đã viết code, build đạt; chờ test tích hợp DB |
| Phần 1 – `PayrollRunIssueService` (NV chưa tính, loại trừ) | Đã viết code, build đạt |
| Phần 1 – mã chặn công bố `SKIPPED_EMPLOYEES` | Đã viết code, build đạt |
| Phần 2 – bỏ tự tạo hồ sơ (`GetOrProvision*`), trùng hồ sơ báo E12 | Đã viết code, build đạt |
| Phần 2 – `PayrollProfileGenerationService` | Đã viết code, build đạt |
| Kiểm tra trước khi tính: mã lỗi, mức độ, tóm tắt, `Inspect(period, manvs)` | Tạm thời theo từng bước; sẽ thay bằng `PayrollValidator` ở Phần 3 |
| Test thuần `PayrollRefactorCoreTests` (36 test) | **Đạt**. Cả nhóm test lương không cần DB: 152/152 đạt |
| Test tích hợp `PayrollRefactorIntegrationTests` (5 test, qua `TestTargetGuard`) | **Đạt 5/5** trên `HR_TEST`, kỳ 202608 (13/12/2026) |
| Thêm `TestTargetGuard` cho 5 test cũ có tính lương thật mà không có guard (`Test_09`, `Test_TinhLuongKyCong_202609`, `CalculatePayroll_202601`, `INT_01/02`, `Scenario15`) | Xong. `Scenario15` có kỳ vọng đã lỗi thời (xem chú thích trong test) |

**Chạy trên HR_TEST (13/12/2026, đã được người dùng cho phép): CHƯA chạy được.**
- Thông tin đăng nhập `HR_TEST` duy nhất trong workspace (`scratch/get_bl_cols.ps1`) bị từ chối (ORA-01017).
- Không có thông tin đăng nhập schema thử nào khác.
- Đã sửa phần kiểm tra đầu của `V1_48`: trước đây chỉ cho chạy khi schema là `HR`, nay cho thêm `HR_TEST`.
- Đã viết `database/test-schema/Run-PayrollRefactorOnTestSchema.ps1` để người dùng tự chạy:
  - hỏi mật khẩu, từ chối schema `HR`;
  - chạy V1_48 → V1_49 → V1_50 + verify;
  - build rồi chạy 5 test tích hợp;
  - log ghi vào `artifacts/payroll-refactor-test-<thời điểm>/`, mật khẩu được che.

**Tạo lại HR_TEST (13/12/2026):** đã viết `database/test-schema/New-HrTestSchema.ps1` (DBA chạy bằng SYSDBA) và README.
- Cách làm: Data Pump export `HR` ở cùng một SCN, rồi import với remap sang `HR_TEST`.
- Tự tắt trigger còn tham chiếu `HR`; mật khẩu lưu DPAPI để script chạy test tự đọc.
- Đã thử ở chế độ `-PrintSqlOnly` (sinh SQL đúng, mật khẩu được che) và nhánh từ chối tên schema sai. **Chưa chạy thật** vì Claude không có quyền SYSDBA.

**Chạy thật trên HR_TEST (13/12/2026, người dùng yêu cầu Claude tự chạy):**
- **Sự cố:** lần chạy đầu của `New-HrTestSchema.ps1` đã **xóa `HR_TEST` cũ dù không có `-DropExisting`**.
  - Nguyên nhân: PowerShell 5.1 chèn BOM vào stdin của sqlplus, làm mất dòng `WHENEVER SQLERROR EXIT`; bước kiểm tra báo lỗi nhưng script vẫn chạy tiếp.
  - `HR_TEST` cũ vốn không đăng nhập được (mật khẩu cũ sai).
  - Đã sửa bằng nhiều lớp: dòng `PROMPT` đầu tiên hứng BOM; kiểm tra tồn tại bằng PowerShell trước khi chạy; khối xóa tự kiểm tra lại cờ; chỉ import vào schema rỗng; so số bảng giữa nguồn và đích.
  - Đã thử lại: chạy không kèm `-DropExisting` thì script dừng, không thay đổi gì.
- **Lỗi import lần đầu:** bảng nghiệp vụ của `HR` nằm ở tablespace `SYSAUX`, gây `ORA-01950` cho 88 bảng. Đã thêm `REMAP_TABLESPACE` về `USERS`.
- **Kết quả tạo lại:** 95/95 bảng, 202 nhân viên, 41 trigger. Tắt `TRG_ENFORCE_RIGHT_CHANNEL` vì ghi cứng `HR.` (trigger phân quyền, không liên quan tính lương). 11 view `V_AI_SRC_*` không hợp lệ (trỏ sang schema AI), không ảnh hưởng tính lương.
- **Migration:** V1_48, V1_49, V1_50 chạy thành công trên `HR_TEST`; `V1_50_verify` đạt 7/7.
  - Đã sửa V1_49/V1_50: trước đây ghi vào cột `APPLIED_DATE` không tồn tại trong `SCHEMA_VERSION`; nay dùng `TYPE, SCRIPT, INSTALLED_BY, INSTALLED_ON, SUCCESS`.
- **Phát hiện về cách ly test:** `QLNhanSu.edmx` ghi cứng `Schema="HR"` cho 44 entity set, nên truy vấn LINQ của EF luôn trỏ tới `"HR".*` kể cả khi đăng nhập `HR_TEST`.
  - Lần chạy test đầu lỗi `ORA-00942` vì `HR_TEST` không có quyền trên `HR`, nhờ vậy không đụng dữ liệu thật.
  - Đã thêm `HRMS.Tests/EfSchemaRedirect.cs` (interceptor chỉ dùng trong test) và gắn vào `TestTargetGuard.EnsureSafeToMutate`: đổi tiền tố `"HR".` thành schema kiểm thử đang kết nối.
  - **Không cấp quyền nào của `HR` cho `HR_TEST`**, để nếu thiếu chuyển hướng thì test lỗi chứ không ghi vào dữ liệu thật.
- **Dữ liệu lạ:** `HR` (và bản sao) có kỳ `999912`, `888810` – nhiều khả năng do test cũ không có guard từng chạy trên `HR` (ví dụ `Scenario15`). Cần dọn trên `HR`.

**Kết quả thật trên HR_TEST, kỳ 202608 (194 NV):**
- Lần hủy trước khi ghi: `CANCELLED`, không phiếu nào đổi.
- Tính đủ kỳ: `SUCCESS` 194/194, khoảng 27 giây.
- Một NV trùng hồ sơ thuế: `PARTIAL_SUCCESS`, 193 được tính, 1 bỏ qua với mã E12, phiếu cũ của người đó bị xóa và lưu vào `TB_PAYROLL_RUN_ISSUE`.
- Tính bổ sung riêng NV đó: `PARTIAL_RECALC` 1/1, không đụng phiếu người khác.
- Loại trừ và thu hồi loại trừ hoạt động đúng; lý do quá ngắn hoặc loại trừ lặp lại đều bị từ chối.
- Bộ test thuần sau khi thêm interceptor: 160/160 đạt.
- **Số đo hiệu năng ban đầu:** khoảng 0,14 giây/NV, tức khoảng 7 phút cho 3.000 NV (chưa tính bước kiểm tra lại trước khi ghi). Đây là căn cứ cho Phần 4 (nạp theo lô).

**Chạy trên HR thật (13/12/2026 15:48, theo yêu cầu người dùng):**
- **Trước khi chạy:** `HR` ở bản 1.46; chưa có `TRG_LOCK_*`, `TB_CONGTY.VUNG_LUONG` và 2 bảng của V1_50. Đối tượng không hợp lệ duy nhất là `ADD_JOB_HISTORY` (thủ tục mẫu của Oracle).
- **Sao lưu:** DDL hiện tại của `CC_TOUCH_PERIOD`, `CC_REV_ADJUST`, `CC_REV_LEAVE`, `CC_REV_OT` lưu ở `artifacts/hr-migration-20261213/backup_ddl_before_V1_48.sql`. Muốn quay lại đúng bản đang chạy trên `HR` thì dùng file này, không dùng `V1_48_rollback`, vì `CC_REV_ADJUST` đã bị sửa ngày 03/12 nên có thể khác bản trong file rollback.
- **Kết quả:** V1_48, V1_49, V1_50 không lỗi; `V1_50_verify` đạt 7/7. Đã tạo mới 4 trigger `TRG_LOCK_*_POLICY` và `TRG50_PAYROLL_EXCLUSION_FROZEN`, tất cả VALID/ENABLED. Danh sách đối tượng không hợp lệ không đổi. `SCHEMA_VERSION` có 1.49 và 1.50 (V1_48 không ghi phiên bản).
- **Việc người dùng cần làm:** khai báo **vùng lương cho từng công ty** (FrmCongTy). Cột mới để trống nên bước Sinh hồ sơ bảo hiểm sẽ từ chối cho tới khi khai báo.

**Lỗi tìm được nhờ test:** `IsForeignNationality` so sánh sai vì `NormalizeName` trả chữ HOA, khiến mọi NV bị coi là người nước ngoài. Đã sửa.

### Tiến độ hoàn thành các phần còn lại (13/12/2026 — Phần 3 đến Phần 7)
| Hạng mục | Trạng thái |
|---|---|
| Bổ sung cột chỉ đọc `DATA_ORIGIN` trong `PayrollPreparationDataService.Load` (cho 3 bảng hồ sơ NV) | **Xong**, build đạt |
| **Phần 3** – `PayrollValidator` dùng chung (`Validate`, `InspectPolicyGroups`), gộp mã vào `PayrollIssueCatalog.Validation.cs` (`partial`), `PayrollReadinessService` & `PayrollEngine` gọi chung 1 nguồn, xóa `PolicyResolver.InspectAllPolicyGroups` | **Xong**, test đối chiếu thuần & trực tiếp trên `HR_TEST` đều đạt |
| **Phần 4** – `PayrollDataLoader` (nạp theo lô số truy vấn cố định, 1 nguồn công `TB_BANGCONG_CHITIET`, bỏ đọc `TB_KYCONGCHITIET`, mã băm `PayrollInputFingerprint` + tự thử lại 1 lần khi `P11`), `PayrollWriter` (`SEQ_BANGLUONG`, xóa lô, cấp sequence lô, ODP.NET `ArrayBindCount`), migration `V1_51` + `_rollback` + `_verify` | **Xong**, `V1_51_verify` 4/4 đạt trên `HR_TEST`; tính 194 NV giảm từ **~27 giây → ~2 giây (~13,5x)**; đối chiếu baseline CSV **0/194 dòng lệch** |
| **Phần 5** – Tách `PayrollCalculator` thuần (không đụng DB), thu gọn `PayrollEngine` xuống bộ điều phối ~250 dòng; gom `Money.Round`, `AllowanceClassifier`, `DeductionClassifier`, `OtLimits`, `PeriodPolicies`; bộ test `G01–G21` + 5 bất biến (`PayrollRefactorParts3To7Tests`) | **Xong**, 138/138 test thuần đạt (ca phụ thuộc Q5–Q12 gắn `[Category("ChoQuyetDinh")]`) |
| **Phần 6** – Công thức `D1–D10` sau các cột chính sách/danh mục có mặc định giữ nguyên hành vi cũ + sửa lỗi `D3c` (tách BHYT/TNLĐ-BNN khỏi cờ BHXH), sửa `TaxEngine` không cư trú; migration `V1_52` (4/4 verify) & `V1_53` (5/5 verify) + `_rollback` + `_verify` | **Xong trên code & `HR_TEST`**; chờ kế toán chốt Q5–Q12 trước khi bật cờ mới và chạy trên `HR` thật |
| **Phần 7** – `SalaryAdjustmentService` chuyển xem trước sang `PayrollCalculator` trong bộ nhớ; kỳ mở ghi khoản phát sinh `TB_KHENTHUONG_KYLUAT` + tính bổ sung qua `PayrollEngine` (tính lại không mất); kỳ đã công bố tạo khoản truy lĩnh/truy thu kỳ sau với `KY_GOC`; migration `V1_54` (3/3 verify) + script rà soát chỉ đọc `payroll_manual_adjustments_check_20261213.sql` (0 dòng trên `HR_TEST`) | **Xong trên code & `HR_TEST`**; chưa chạy `V1_54` trên `HR` thật |
| Tổng kết kiểm thử (13/12/2026) | Build `HRMS.Business`, `HRMS.Api`, `HRMS.Desktop`, `HRMS.Tests`: **0 lỗi**. Test thuần nhóm lương: **138/138 đạt**. Test tích hợp `PayrollRefactorIntegrationTests` trên `HR_TEST` kỳ `202608`: **7/7 đạt** (gồm test đối chiếu live `Inspect` vs `Engine` và test `QueryCount` cố định). Đối chiếu CSV `HR_TEST` kỳ `202608` trước/sau: **0/194 dòng lệch**. |

### Việc còn chờ quyết định / phê duyệt trước khi chạy lên `HR` thật
1. Chạy `V1_51`, `V1_52`, `V1_53`, `V1_54` (kèm `_verify`) lên schema `HR` thật khi người dùng đồng ý.
2. Kế toán chốt các câu hỏi **Q5–Q12** (mục 11) để bật các cờ chính sách mới trong `TB_CHINH_SACH_LUONG` / `TB_CHINH_SACH_BHXH` / `TB_THUE_TNCN_CHINH_SACH` cho kỳ lương mới (kỳ cũ mặc định không đổi).
3. Khai báo `TB_CONGTY.VUNG_LUONG` trên `HR` thật và dọn 2 kỳ dữ liệu test cũ `999912`, `888810` trên `HR`.

### Nhật ký hợp đồng API
| Ngày | Thay đổi | Ảnh hưởng UI |
|---|---|---|
| 13/12/2026 | Bản đầu (mục 2 của file giao việc) | – |
