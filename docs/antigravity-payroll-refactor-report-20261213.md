# Báo cáo phần việc song song của Antigravity — Tái cấu trúc tính lương (13/12/2026)

- **Workspace:** `D:\QL_NS\QuanLyNhanSu` (nhánh `master`, không commit / stash / checkout / reset).
- **Tài liệu nhiệm vụ:** `prompts/ANTIGRAVITY_PAYROLL_REFACTOR_TASKS_20261213.md` và `docs/ke-hoach-chi-tiet-tai-cau-truc-tinh-luong-20261213.md`.
- **Phạm vi hoàn thành:** **B1, B2, B3, B4, B5, B6, B7, B8, B9, B10**. Không chỉnh sửa bất kỳ tệp nào thuộc `HRMS.Business`, `HRMS.DataAccess`, `HRMS.Api`, `HRMS.Tests`, `HRMS.Mobile` hay `database/migrations`; không chạy SQL trên Oracle.

---

## 1. Danh sách file đã sửa hoặc tạo

### 1.1. Tạo mới (8 file)
| Nhiệm vụ | Tệp | Tóm tắt nội dung |
| :--- | :--- | :--- |
| **B2 / B3** | `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollReasonDialog.cs` | Hộp thoại dùng chung bắt buộc nhập lý do tối thiểu 5 ký tự (`PayrollRunIssueService.MinReasonLength`), đếm ký tự trực tiếp, nút Xác nhận chỉ bật khi đủ độ dài. |
| **B2** | `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollPendingEmployees.cs` | Form quản lý nhân viên có hợp đồng trong kỳ nhưng chưa có phiếu lương: 2 tab **Chưa tính** (`GetPendingEmployees`, chọn nhiều dòng, hiển thị Phòng ban, Lý do lần tính gần nhất, Lần tính lúc) và **Đã loại trừ** (`GetExclusions`, nút Thu hồi có lý do); nút **Tính bổ sung** (`TinhBoSung` có thanh tiến trình + nút Hủy trước bước ghi + vòng lặp `FrmPayrollRunResult`), **Sinh hồ sơ cho NV đã chọn**, **Không trả lương kỳ này** (`ExcludeEmployees`). Tự ẩn thao tác loại trừ và hiện thông báo cần migration `V1_50` khi `IsSchemaReady() == false`. |
| **B5** | `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollProfileGeneration.cs` | Form **Sinh hồ sơ theo hợp đồng** (`Preview` trên luồng nền): hiển thị đếm theo từng loại (`CountOf`) và ghi chú nguồn mặc định; 2 tab **Sẽ tạo** (nhóm theo `ProfileType`, hiển thị Giá trị sẽ tạo & Cảnh báo) và **Không tạo được** (`RejectReason`, kèm nút mở `FrmCongTy` khi thiếu vùng lương công ty); nút **Tạo hồ sơ** (quyền `CanAdd("F_CC_BANGLUONG")`, hộp xác nhận số lượng, gọi `Generate(preview, actorId)` truyền đúng `preview`, báo kết quả kể cả `SkippedAlreadyExists`, sau đó reload preview). |
| **B8** | `database/translations/payroll_refactor_ui_labels_20261213.sql` | Script UTF-8 idempotent `MERGE INTO TB_TRANSLATIONS` (`TABLE_NAME = 'UI_LABEL'`) cho 92 chuỗi giao diện mới thêm ở B1–B6, đủ 4 ngôn ngữ dịch (`en`, `ja`, `ko`, `zh`/`zh-CN` tự phát hiện theo `TB_LANGUAGES`). |
| **B9** | `database/diagnostics/payroll_refactor_readonly_checks_20261213.sql` | Script chỉ đọc (`SELECT` + `DBMS_OUTPUT`, không ghi DB) gồm 5 khối có chú thích tiếng Việt: (1) hồ sơ giả tự sinh (`MST%`, `2026-01-01`, `DATA_ORIGIN='UNSPECIFIED'`) kèm số phiếu tham chiếu và số phiếu đã công bố; (2) công ty chưa có `VUNG_LUONG` kiểm tra `USER_TAB_COLUMNS` + `EXECUTE IMMEDIATE`; (3) trạng thái trigger & `USER_ERRORS` theo mục 7 kế hoạch `03/12`; (4) NV có hợp đồng nhưng chưa có phiếu theo từng kỳ chưa công bố (khớp điều kiện `PayrollSql.EligibleEmployees`); (5) số lượt & phiếu điều chỉnh lương tay ở kỳ chưa công bố theo dấu vết `TB_SYS_LOG` (`TEN_BANG='TB_BANGLUONG'`, `HANHDONG='DIEU_CHINH_LUONG'`). |
| **B10** | `database/synthetic3000/seed_3000_hr_test.sql` | Script sinh 3.000 nhân viên thử tải (`MANV 300001..303000`) cho kỳ `202610` trên `HR_TEST`, tự dừng ngay nếu `USER <> 'HR_TEST'`, không đụng dữ liệu gốc, cố ý để 30 NV cuối thiếu hồ sơ để test luôn nhánh bỏ qua & sinh hồ sơ. |
| **B10** | `database/synthetic3000/cleanup_3000_hr_test.sql` | Script xóa sạch dải dữ liệu `MANV 300001..303000` trên `HR_TEST` (có chốt `USER <> 'HR_TEST'` và chặn nếu kỳ đã khóa bất biến). |
| **B10** | `database/synthetic3000/README.md` | Hướng dẫn điều kiện tiên quyết, thứ tự chạy đo hiệu năng và cách dọn sạch bộ `synthetic3000`. |

### 1.2. Chỉnh sửa (12 file)
| Nhiệm vụ | Tệp | Tóm tắt thay đổi |
| :--- | :--- | :--- |
| **B1** | `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollRunResult.cs` | Bổ sung constructor `FrmPayrollRunResult(int period, PayrollRunResult result)` (giữ nguyên constructor `PayrollBlockedException`); dòng tóm tắt `Đã tính · Bỏ qua · Cảnh báo · Lần tính #RUN_ID`; 2 tab **Bỏ qua** (chọn nhiều dòng) và **Cảnh báo** nhóm theo mã lỗi + Xuất Excel + Sao chép; thêm 3 hành động mới (`GENERATE_PROFILES`, `OPEN_CONGTY`, `OPEN_UNGLUONG`), nối `InitialManv`/`InitialSoHd` cho `OPEN_HOPDONG` và `focusRecordId` cho `OPEN_DATA`; nút **Tính bổ sung các NV đã chọn** trả `RecalculateRequested` + `RecalculateEmployees`. |
| **B2** | `HRMS.Desktop/FORM_CHAMCONG/FrmBangLuong.cs` | Gọi `TinhLuongKyCong(..., progress, cts.Token)` và `TinhBoSung(...)`; thêm thanh tiến trình thật + nút **Hủy tính lương** (tự tắt khi vào bước `"ghi bảng lương"`, báo `"Đã hủy tính lương kỳ MM/yyyy. Chưa ghi phiếu nào."` khi hủy); mở `FrmPayrollRunResult(period, result)` khi có `Skipped`/`Warnings` và lặp tính bổ sung theo lựa chọn; thêm nút/nhãn **"Nhân viên chưa tính: N"** chạy nền sau `LoadData` (ẩn khi `N = 0`, bấm mở `FrmPayrollPendingEmployees`). |
| **B3** | `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollPublication.cs` | Thay `TODO(Phase 3 - Claude)` bằng hướng dẫn chi tiết có số liệu cho `SKIPPED_EMPLOYEES`; hộp thoại **Xem danh sách** hiển thị cột **Lý do**, hỗ trợ chọn nhiều dòng `SKIPPED_EMPLOYEES` để loại trừ trực tiếp; bổ sung 2 nút **Mở danh sách nhân viên chưa tính** và **Đánh dấu không trả lương kỳ này** (mở `FrmPayrollReasonDialog`, gọi `ExcludeEmployees`, sau đó tự `Reload()`). |
| **B4** | `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollWorkflow.cs` | Thanh tổng quan từ `report.Summary` (`Chặn kỳ · Sẽ bỏ qua · Cảnh báo · Đủ điều kiện`); lưới vấn đề có cột **Mức độ** (biểu tượng + màu theo `Severity`), cột **Mã vấn đề** (nhóm theo `Code`), ô tìm kiếm, bộ lọc theo mức độ, chọn nhiều dòng, **Xuất Excel**; sau khi đóng form con chỉ gọi `Inspect(period, manvsVừaXửLý)` và gộp cập nhật vào báo cáo hiện tại; thêm nút **Sinh hồ sơ theo hợp đồng**; nút Tính hiển thị `"Tính lương {EligibleEmployees} NV (bỏ qua {SkippedEmployees})"`. |
| **B6** | `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollDataEditor.cs` | Thêm tham số tùy chọn `decimal? focusRecordId = null` (giữ tương thích mọi nơi gọi cũ), tự chọn và tô sáng dòng bản ghi trùng `focusRecordId`; bổ sung nhãn và định dạng cột **Nguồn** (`DATA_ORIGIN`: `TU_DONG_THEO_HD` → *"Tự sinh theo HĐ"*, `NHAN_SU_XAC_NHAN` → *"Nhân sự xác nhận"*, `UNSPECIFIED` → *"Chưa rõ"*); bật chọn nhiều dòng cho 3 bảng hồ sơ BH/CĐ/Thuế và thêm nút **Xác nhận hồ sơ tự sinh** gọi `ConfirmProfiles` (quyền `CanAdd("F_CC_BANGLUONG")`). |
| **Project** | `HRMS.Desktop/HRMS.Desktop.csproj` | Chỉ chèn đúng 3 mục `<Compile Include="FORM_CHAMCONG\FrmPayroll{ReasonDialog,ProfileGeneration,PendingEmployees}.cs">` ngay sau `FrmPayrollRunResult.cs`. |
| **B7** | `HRMS.Web/src/components/PayrollPublicationPanel.tsx` | Bổ sung nhận `BlockerDetails`, hiển thị mã chặn `SKIPPED_EMPLOYEES` kèm số lượng, bảng tối đa 20 nhân viên (`Mã NV`, `Họ tên`, `Lý do`) và câu hướng dẫn chỉ xử lý trên Desktop (*"Xử lý trên Desktop: Tính bổ sung hoặc đánh dấu Không trả lương kỳ này"*); không thêm nút tính lương hay loại trừ lên Web. |
| **B7** | `HRMS.Web/src/locales/{vi,en,ja,ko,zh-CN}.ts` | Bổ sung đồng bộ 7 khóa mới (`ruleSKIPPED_EMPLOYEES`, `skippedDesktopHint`, `skippedCount`, `blockerDetailTitle`, `colEmployeeId`, `colEmployeeName`, `colReason`) vào `payrollPublication` ở đủ 5 ngôn ngữ. |

---

## 2. Lệnh build & kiểm tra đã chạy + Kết quả thật

Thư mục tạm dùng cho build:
`C:\Users\duyth\.gemini\antigravity\brain\66387c94-9775-415d-bf25-e7cd0e666530\scratch\build-20261213`

### 2.1. Build `HRMS.Desktop` (MSBuild ra thư mục tạm)
```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe" `
  "D:\QL_NS\QuanLyNhanSu\HRMS.Desktop\HRMS.Desktop.csproj" `
  /p:Configuration=Debug /p:Platform=AnyCPU `
  /p:OutDir="<tmp>\desk-bin\" /p:IntermediateOutputPath="<tmp>\desk-obj\" /p:FakesOutputPath="<tmp>\desk-fakes\" /v:m /nologo
```
- **Kết quả:** **THÀNH CÔNG (Exit Code 0)**.
  - Đã tạo `<tmp>\desk-obj\QLyNSu.exe` (`True`) và `<tmp>\desk-bin\QLyNSu.exe` (`True`).
  - Không phát sinh lỗi hay cảnh báo mới nào từ các file Antigravity vừa sửa/tạo (chỉ còn 2 cảnh báo cũ ở `FrmBangCong.cs(509)` và `FrmChiTietPhatSinh.cs(20)` và `FAKESW001`).

### 2.2. Kiểm tra Web (`HRMS.Web`)
```powershell
Set-Location "D:\QL_NS\QuanLyNhanSu\HRMS.Web"
npm run lint
npx tsc -b
npx vite build --outDir "<tmp>\web-dist"
node --experimental-strip-types tests/payrollPublication.test.ts
```
- **`npm run lint` (`oxlint`):** **Exit Code 0** — `0 errors`, `65 warnings` (96 files, 354 ms; không phát sinh cảnh báo mới trong `PayrollPublicationPanel.tsx`, chỉ giữ nguyên 2 cảnh báo `useEffect` đã tồn tại từ bản gốc).
- **`npx tsc -b`:** **Exit Code 0** — không có lỗi kiểu TypeScript.
- **`npx vite build --outDir "<tmp>\web-dist"`:** **Exit Code 0** — `3825 modules transformed`, built in `5.36s` (`index-sJN8NF0m.js` 2.601,55 kB / gzip 791,53 kB).
- **`node --experimental-strip-types tests/payrollPublication.test.ts`:** **Exit Code 0** — `Payroll publication translations and interpolation passed for 5 languages.` (xác nhận 5 file ngôn ngữ khớp khóa 100%).

---

## 3. Những gì chưa xác minh được

1. **Thao tác UI thực tế trên runtime `QLyNSu.exe` và trình duyệt Web:** Chưa mở trực tiếp ứng dụng Desktop/Web kết nối Oracle sống để bấm thử bố cục hiển thị DPI, kiểm tra tốc độ cuộn lưới, kéo-thả/checkbox nhóm, hành vi hủy tính lương giữa chừng trước bước ghi, và luồng `PayrollPublicationPanel` nhận payload thật từ `/api/bangluong/{period}/publication`.
2. **Thực thi các script SQL (B8, B9, B10) trên Oracle:** Theo quy tắc mục 0.4, không chạy bất kỳ script SQL nào lên Oracle. Cú pháp PL/SQL và truy vấn của B8, B9, B10 mới được kiểm tra tĩnh theo schema `HR` / `V1_38` / `V1_49` / `V1_50` và `seed.sql`; cần DBA hoặc bước test Phần 0 chạy xác nhận trên `HR_TEST`.
3. **Cột `DATA_ORIGIN` hiển thị thực tế trong `FrmPayrollDataEditor`:** Hiện chưa hiển thị trên runtime vì `PayrollPreparationDataService.Load` chưa `SELECT` cột `DATA_ORIGIN` (xem mục 4.1 bên dưới).

---

## 4. Đề nghị cho Claude

1. **Bổ sung cột `DATA_ORIGIN` (chỉ đọc trên lưới) trong `PayrollPreparationDataService.Load` (cho B6):**
   - Hiện `PayrollPreparationDataService.cs` (dòng 55–57 và 100) chỉ `SELECT` các cột nằm trong `s.Fields` cho 3 bảng `TB_NHANVIEN_BAOHIEM_THAM_GIA`, `TB_NHANVIEN_CONG_DOAN_THAM_GIA`, `TB_NHANVIEN_THUE`, chưa có cột `DATA_ORIGIN`.
   - Đề nghị Claude trong `PayrollPreparationDataService.Load(...)`: nếu `table` là 1 trong 3 bảng hồ sơ trên và `ALL_TAB_COLUMNS` có cột `DATA_ORIGIN` (từ `V1_38`), tự động nối thêm `, DATA_ORIGIN` vào câu `SELECT` (nhưng không đưa vào `page.Fields` để người dùng không sửa tay). `FrmPayrollDataEditor.cs` đã xử lý sẵn `DATA_ORIGIN` trong `ConfigureColumns`, `DisplayCell` và `Labels` nên sẽ tự động hiển thị cột **Nguồn** ngay khi cột xuất hiện trong `page.Rows`.
2. **Truyền `Args["RECORD_ID"]` cho các lỗi hồ sơ/bất thường/NPT khi hoàn thiện `PayrollValidator` (Phần 3):**
   - `FrmPayrollRunResult.OpenSelected` (`case PayrollIssueActions.OpenData`) đã đọc `Args["RECORD_ID"]` (fallback `Args["POLICY_ID"]`) và truyền vào `FrmPayrollDataEditor(..., focusRecordId)`. Khi Claude gắn `With("RECORD_ID", id)` cho `E12` (trùng hồ sơ), `E07` (bất thường), `E13` (NPT), editor sẽ tự chọn và tô sáng đúng bản ghi lỗi.
3. **Tối ưu truy vấn cục bộ cho `PayrollReadinessService.Inspect(period, onlyEmployees)` (Phần 4):**
   - Hiện `Inspect(period, onlyEmployees)` gọi `InspectCore(period)` cho cả kỳ rồi mới lọc lại trong `Classify`. Khi có `PayrollDataLoader` theo lô ở Phần 4, nếu lọc sớm theo `onlyEmployees` ở tầng SQL thì thao tác cập nhật riêng các NV vừa xử lý trên `FrmPayrollWorkflow` sẽ phản hồi gần như tức thời ở quy mô 3.000 NV.
4. **Kiểm tra payload JSON của `GET /api/bangluong/{period}/publication`:**
   - Đảm bảo `PayrollPublicationReview.BlockerDetails` được serialize đầy đủ (`Code`, `AffectedCount`, `Summary`, `Guidance`, `Employees`) về `HRMS.Web`. `PayrollPublicationPanel.tsx` đã hỗ trợ cả hai trường hợp (có `BlockerDetails` → hiển thị bảng tối đa 20 NV + lý do; chưa có → fallback hiện thông báo `ruleSKIPPED_EMPLOYEES` + hướng dẫn Desktop).
5. **Đồng bộ mã ngôn ngữ tiếng Trung trên Desktop (`TranslationManager.cs`):**
   - `TranslationManager.cs` (dòng 853) đang so khớp `r.LANGUAGE_CODE.ToUpper() == "ZH"`, trong khi Web dùng `'zh-CN'`. Script B8 (`payroll_refactor_ui_labels_20261213.sql`) đã tự dò `TB_LANGUAGES` để chọn `'zh'` nếu tồn tại (fallback `'zh-CN'`).
6. **Xóa hardcode `USERNAME == "ADMIN"` trong `PayrollPublicationService.Authorize` (dòng 107):**
   - Hiện có nhánh kiểm tra tên tài khoản `"ADMIN"` để xác định phạm vi toàn kỳ; đề nghị chuẩn hóa theo quyền/phạm vi công ty trong đợt dọn sau.

---

## 5. Danh sách màn hình & tình huống đề nghị Claude viết kiểm thử

| Màn hình / Thành phần | Tình huống cần kiểm thử |
| :--- | :--- |
| **`FrmPayrollRunResult` (B1)** | (1) Khởi tạo với `PayrollRunResult` có 2 NV bị bỏ qua và 1 cảnh báo: kiểm tra dòng tóm tắt đúng số `SUCCESS_COUNT`, `SkippedEmployeeCount`, `WarningEmployeeCount`, `RUN_ID`; kiểm tra 2 tab **Bỏ qua** và **Cảnh báo** có đủ dòng. (2) Chọn 1 NV trên tab Bỏ qua và bấm Tính bổ sung → `RecalculateRequested == true` và `RecalculateEmployees` chứa đúng `MANV` đó. (3) Khởi tạo với `PayrollBlockedException` vẫn hoạt động như cũ; các hành động `OPEN_HOPDONG` (`InitialManv`/`InitialSoHd`), `GENERATE_PROFILES`, `OPEN_CONGTY`, `OPEN_UNGLUONG`, `OPEN_DATA` (`focusRecordId`) ánh xạ đúng form/quyền. |
| **`FrmBangLuong` & `FrmPayrollPendingEmployees` (B2)** | (1) Kỳ có NV thiếu hồ sơ → chạy tính lương trả `PARTIAL_SUCCESS` → mở `FrmPayrollRunResult` và nhãn **Nhân viên chưa tính** hiện đúng số `CountPending(period)`. (2) Bấm hủy khi `progress` đang ở bước tính từng NV → nhận `OperationCanceledException`, không có phiếu nào thay đổi; khi `progress` báo `"Đang ghi bảng lương"` → nút Hủy bị khóa. (3) Tính bổ sung cho 1 NV trên `FrmPayrollPendingEmployees` → số chưa tính giảm đúng 1. (4) Khi `IsSchemaReady() == false` → nút loại trừ ẩn và hiện cảnh báo `V1_50`. (5) Đánh dấu loại trừ với lý do < 5 ký tự bị chặn bởi `FrmPayrollReasonDialog`; lý do ≥ 5 ký tự chuyển NV sang tab **Đã loại trừ**, và Thu hồi (kèm lý do ≥ 5 ký tự) đưa NV quay lại tab **Chưa tính**. |
| **`FrmPayrollPublication` (B3)** | (1) Kỳ còn NV chưa tính → `Review` có `SKIPPED_EMPLOYEES`, nút Công bố bị khóa, `Guidance("SKIPPED_EMPLOYEES", detail)` hiển thị đúng số người và hướng dẫn. (2) Mở **Xem danh sách** thấy cột Lý do và danh sách NV `SKIPPED_EMPLOYEES`. (3) Loại trừ hết NV chưa tính (có lý do) và tải lại `Review` → mã `SKIPPED_EMPLOYEES` biến mất. |
| **`FrmPayrollWorkflow` (B4)** | (1) Kỳ có 3 NV thiếu hồ sơ → thanh tổng quan hiển thị `Sẽ bỏ qua: 3 NV`, nút Tính ghi đúng `Tính lương {Eligible} NV (bỏ qua 3)`. (2) Lọc theo mức độ (`BlockPeriod` / `SkipEmployee` / `Warning`) và tìm kiếm theo mã/tên NV hoạt động chính xác. (3) Sinh hồ sơ cho 3 NV đó rồi đóng form con → gọi `Inspect(period, 3_manvs)` và gộp vào báo cáo hiện tại khiến `Sẽ bỏ qua` giảm về 0 mà không chạy kiểm tra lại các NV khác. |
| **`FrmPayrollProfileGeneration` (B5)** | (1) Mở form với kỳ có cả mục tạo được và mục bị từ chối do thiếu `VUNG_LUONG` → hiển thị đúng số lượng theo từng loại (`CountOf`) và hiện nút mở `FrmCongTy` ở tab **Không tạo được**. (2) Bấm **Tạo hồ sơ** 2 lần liên tiếp → lần 1 tạo đủ hồ sơ, lần 2 báo 0 hồ sơ mới (và báo `SkippedAlreadyExists` nếu chạy trên cùng snapshot). (3) Dòng có `RejectReason` không bao giờ bị tạo. |
| **`FrmPayrollDataEditor` (B6)** | (1) Mở với `focusRecordId` hợp lệ → lưới tự chọn đúng dòng có khóa trùng `focusRecordId` và nạp vào khung sửa. (2) Khi `page.Rows` có cột `DATA_ORIGIN` → hiển thị đúng nhãn `"Tự sinh theo HĐ"` / `"Nhân sự xác nhận"` / `"Chưa rõ"` / giá trị khác nguyên văn. (3) Chọn nhiều dòng trên bảng hồ sơ BH/CĐ/Thuế và bấm **Xác nhận hồ sơ tự sinh** → gọi `ConfirmProfiles` với đúng `profileType` và danh sách `ID`, chỉ đổi nguồn hồ sơ `TU_DONG_THEO_HD`. |
| **`PayrollPublicationPanel.tsx` & Locales (B7)** | (1) `Review` có `BlockerCodes: ['SKIPPED_EMPLOYEES']` kèm `BlockerDetails` → hiển thị cảnh báo, số người, bảng tối đa 20 NV kèm lý do và câu hướng dẫn xử lý trên Desktop; không render nút Tính lương hay Loại trừ. (2) Kiểm tra 5 file locale khớp đủ khóa (đã kiểm tra qua `payrollPublication.test.ts`). |
| **SQL Scripts (B8, B9, B10)** | (1) B8: chạy 2 lần liên tiếp trên `HR_TEST`, xác nhận không lỗi trùng khóa và `TranslationManager.LoadDictionaryFromDBAsync()` nạp được đủ 4 ngôn ngữ. (2) B9: chạy chỉ đọc trên `HR_TEST` (có và chưa có `V1_49`), xác nhận không lỗi cú pháp. (3) B10: kiểm chứng guard `USER <> 'HR_TEST'` từ chối khi chạy sai user; chạy `seed_3000_hr_test.sql` → tính lương kỳ `202610` → chạy `cleanup_3000_hr_test.sql` trả nguyên trạng. |

