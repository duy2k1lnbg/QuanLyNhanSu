# Báo cáo phần việc song song của Antigravity — Tính lương Desktop (03/12/2026)

- **Workspace:** `D:\QL_NS\QuanLyNhanSu` (nhánh `master`, không commit/stash/checkout).
- **Tài liệu nhiệm vụ:** `prompts/ANTIGRAVITY_PAYROLL_PARALLEL_TASKS_20261203.md` và `docs/ke-hoach-tinh-luong-ui-va-thong-bao-loi-20261203.md`.
- **Phạm vi hoàn thành:** A1, A2, A3, A4, A5, A6, A7. Không chỉnh sửa bất kỳ tệp nào thuộc cột "Claude Code", không chạy migration trên Oracle, không sửa Web/Mobile.

---

## 1. Danh sách file đã sửa hoặc tạo

### Tạo mới (6 file)
| Hạng mục | Tệp | Nội dung chính |
| :--- | :--- | :--- |
| **A1–A4** | `HRMS.Business/CLASS_PAYROLL/PayrollValidationIssues.cs` | Lớp tĩnh thuần (`PayrollValidationIssues`) kèm DTO kiểm tra điều kiện khóa sổ kỳ công (A1), kiểm tra hợp đồng chồng lấn / loại HĐ / lương > 0 (A2), kiểm tra chính sách trùng khoảng ngày / BHXH đủ 4 vùng / thuế tháng đủ 5 bậc liên tục / định dạng lỗi `ORA-20021..20026` (A3), và kiểm tra vùng lương công ty (A4). Không sửa `PayrollIssues.cs`. |
| **A4** | `database/migrations/V1_49__company_wage_region.sql` | Migration idempotent theo mẫu preflight của `V1_45`: kiểm tra `TB_CONGTY`, thêm cột `TB_CONGTY.VUNG_LUONG NUMBER(1) NULL` và ràng buộc `CK_CONGTY_VUNG_LUONG CHECK (VUNG_LUONG IS NULL OR VUNG_LUONG IN (1, 2, 3, 4))`, ghi nhận `SCHEMA_VERSION` (`1.49`). |
| **A4** | `database/migrations/V1_49_rollback__company_wage_region.sql` | Rollback idempotent gỡ ràng buộc `CK_CONGTY_VUNG_LUONG`, xóa cột `TB_CONGTY.VUNG_LUONG`, xóa dòng `1.49` khỏi `SCHEMA_VERSION`. |
| **A4** | `HRMS.DataAccess/TB_CONGTY.Partial.cs` | Bổ sung thuộc tính `[NotMapped] public int? VUNG_LUONG { get; set; }` cho `DA.TB_CONGTY` (giữ nguyên EDMX để không vỡ `ORA-00904` trước khi DBA chạy `V1_49`). |
| **A7** | `HRMS.Tests/AntigravityPayrollValidationTests.cs` | 40 test cases NUnit thuần (offline, không cần Oracle) kiểm thử toàn bộ nhánh hợp lệ/lỗi và nội dung thông báo có số liệu cho A1, A2, A3, A4, A5. |
| **Báo cáo** | `docs/antigravity-payroll-parallel-report-20261203.md` | Báo cáo kết quả thực thi và đề nghị phối hợp cho Claude Code. |

### Chỉnh sửa (11 file)
| Hạng mục | Tệp | Tóm tắt thay đổi |
| :--- | :--- | :--- |
| **A1** | `HRMS.Business/CLASS_CHAMCONG/KYCONG.cs` | Mở rộng `TryLockKyCong` và thêm overload `AssessLockAttendance(int period, IEnumerable<PeriodLockDayRow> rows)` đếm đồng thời ngày chưa công bố (`LANTINH_ID_HIENHANH IS NULL`), ngày bất thường (`DU_DIEUKIEN_CHOT = 0` và `TB_CHAMCONG_BATTHUONG`), và ngày lệch phiên bản (`TB_CHAMCONG_LANTINH.INPUT_REV <> TB_KYCONG.CONG_INPUT_REV`), kèm số ngày, số nhân viên và danh sách `Blockers`. `LockKyCong` ném `BusinessException("LOCK_NOT_READY", ...)`. |
| **A1** | `HRMS.Desktop/FORM_CHAMCONG/FrmBangCong.cs` | Cập nhật `ShowLockFailure` với hộp thoại chi tiết cho `LOCK_NOT_READY`: hiện thông báo đủ số ngày/số nhân viên qua `TranslationManager.Translate(...)`, kèm nút **Xem danh sách** (bật lưới DevExpress gồm Mã NV, Họ tên, Ngày, Lý do), nút **Mở Bảng công chi tiết** và **Mở Quy trình tính lương**. |
| **A2** | `HRMS.Business/CLASS_NHANSU/HOPDONGLAODONG.cs` | Bổ sung `ValidateContractForSave` và gọi tự động trước khi lưu ở cả `Add` và `Update`: chặn hợp đồng chồng lấn với các hợp đồng chưa xóa cùng `MANV` (nêu số HĐ trùng, khoảng ngày và gợi ý ngày kết thúc = ngày bắt đầu hợp đồng mới − 1), bắt buộc `LOAIHD` và `LUONG_THOA_THUAN > 0`, giữ nguyên `BusinessException`/`PayrollIssueException` khi ném ra. |
| **A2** | `HRMS.Desktop/FORM_NHANSU/FrmHopDongLaoDong.cs` | Thêm thuộc tính công khai `InitialManv` (`decimal?`) và `InitialSoHd` (`string`), tự động lọc lưới `gvDsHDLD` theo `[MANV] = InitialManv` và focus đúng hợp đồng khi mở form; xử lý `PayrollIssueException` khi lưu với nút hành động **Mở hợp đồng bị trùng (SOHD)** / **Đi tới trường cần sửa** (không còn MessageBox chỉ có OK cho lỗi nghiệp vụ). |
| **A3** | `HRMS.Business/CLASS_PAYROLL/PayrollPreparationDataService.cs` | Nâng cấp `CheckOverlap` cho 4 bảng chính sách (`TB_CHINH_SACH_LUONG`, `TB_CHINH_SACH_BHXH`, `TB_CHINH_SACH_CONG_DOAN`, `TB_THUE_TNCN_CHINH_SACH`) để nêu rõ mã chính sách, ID, khoảng ngày và ngày kết thúc gợi ý; thêm `ValidatePolicyCompleteness` kiểm tra BHXH đủ 4 vùng và thuế tháng đủ 5 bậc liên tục (cả khi kích hoạt chính sách lẫn khi lưu vùng/bậc lẻ); bắt lỗi trigger `ORA-20021..20026` trả câu tiếng Việt kèm hướng dẫn tạo chính sách mới & kết thúc bản cũ (vẫn cho phép chỉ đặt `NGAY_HET_HIEU_LUC`); thêm `InspectPolicyIntegrity()`. |
| **A3** | `HRMS.Desktop/FORM_CHAMCONG/FrmCauHinhLuong.cs` | Tích hợp `InspectPolicyIntegrity()` khi tải dữ liệu, bổ sung nút **Kiểm tra chính sách** (hiện lưới lỗi nêu rõ bản ghi và nút **Mở trình chỉnh sửa chính sách** tới đúng bảng lỗi), double-click dòng chính sách để mở `FrmPayrollDataEditor`, xử lý `ORA-20021..20026` bằng hộp thoại có hướng dẫn và nút mở nơi sửa. |
| **A4** | `HRMS.Business/CLASS_NHANSU/CONGTY.cs` | Thêm `ValidateCompany` bắt buộc `TENCTY` và `VUNG_LUONG` thuộc `1..4`; đọc/ghi `TB_CONGTY.VUNG_LUONG` bằng SQL có tham số (`OracleParameter`) kiểm tra tồn tại cột qua `USER_TAB_COLUMNS` trong transaction nguyên tử (nếu DB chưa chạy `V1_49` thì báo rõ đường dẫn migration). |
| **A4** | `HRMS.Desktop/FORM_NHANSU/FrmCongTy.cs` | Bổ sung trường **Vùng lương (*)** (`ComboBoxEdit` Vùng I–IV) và cột `VUNG_LUONG` trên lưới, bắt buộc chọn khi lưu (hộp thoại có nút **Đi tới trường cần nhập**, sửa lỗi `SaveData` không thoát chế độ chỉnh sửa khi thiếu dữ liệu). |
| **A5** | `HRMS.Business/CLASS_PAYROLL/PayrollPublicationService.cs` | Bổ sung `BlockerDetails` (`PayrollPublicationBlockerDetail`: `Code`, `AffectedCount`, `ReferenceTime`, `Summary`, `Guidance`, `Employees` tối đa 20 NV gồm `IdBl`, `Manv`, `HoTen`, `Reason`, `CalculatedAt`), bổ sung `HOTEN` trong `ReadRows`, theo dõi `NegativeNetCount`/`NegativeNetEmployees`, giữ nguyên chữ ký `BuildReview` và để sẵn chú thích `TODO(Phase 3 - Claude)` cho `SKIPPED_EMPLOYEES`. |
| **A5** | `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollPublication.cs` | Thêm overload `Guidance(string code, PayrollPublicationBlockerDetail detail)` hiển thị con số, danh sách NV, mốc thời gian và việc cần làm cụ thể; bổ sung nút **Xem danh sách** mở lưới chi tiết (Mã chặn/cảnh báo, Mã NV, Họ tên, Tính lúc, Lý do chi tiết); hiển thị cảnh báo W06 khi có phiếu thực lĩnh âm; để sẵn `TODO(Phase 3 - Claude)` cho `SKIPPED_EMPLOYEES`. |
| **A6** | `HRMS.Desktop/FORM_CHAMCONG/FrmChiTietLuong.cs` | Chỉ đọc thêm `POLICY_LUONG_ID`, `POLICY_BHXH_ID`, `POLICY_CONGDOAN_ID`, `POLICY_THUE_ID` (kèm mã chính sách), `PROFILE_BH_ID`, `PROFILE_CD_ID`, `PROFILE_THUE_ID`, `SO_NGUOI_PHU_THUOC`, `VUNG_LUONG` bằng SQL có tham số và hiển thị tại tab **Căn Cứ & Nguồn Tính**; bổ sung dải cảnh báo nổi bật (`W06`) và dòng cảnh báo trong bảng căn cứ khi `THUC_LINH < 0`. |
| **Project** | `HRMS.Business/HRMS.Business.csproj` | Chỉ chèn thêm 1 dòng `<Compile Include="CLASS_PAYROLL\PayrollValidationIssues.cs" />` ngay sau `PayrollIssues.cs`. |
| **Project** | `HRMS.DataAccess/HRMS.DataAccess.csproj` | Chỉ chèn thêm 1 dòng `<Compile Include="TB_CONGTY.Partial.cs" />` ngay sau `TB_SYS_FUNCTION.Partial.cs`. |

*(Không sửa `HRMS.Desktop.csproj` và `HRMS.Tests.csproj`.)*

---

## 2. Lệnh build và test đã chạy + Kết quả thật

Thư mục tạm dùng cho build/test:
`C:\Users\duyth\.gemini\antigravity\brain\90a4547b-8ef6-427c-9b63-4130864e4feb\scratch\build-20261203`

### 2.1. Build `HRMS.Business`
```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe" `
  "D:\QL_NS\QuanLyNhanSu\HRMS.Business\HRMS.Business.csproj" `
  /p:Configuration=Debug /p:OutDir="<tmp>\bu\" /v:m /nologo
```
- **Kết quả:** **THÀNH CÔNG (Exit Code 0)** — tạo ra `<tmp>\bu\DA.dll` và `<tmp>\bu\Bu.dll`, không phát sinh lỗi hay cảnh báo mới.

### 2.2. Build `HRMS.Desktop`
```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe" `
  "D:\QL_NS\QuanLyNhanSu\HRMS.Desktop\HRMS.Desktop.csproj" `
  /p:Configuration=Debug /p:Platform=AnyCPU `
  /p:OutDir="<tmp>\desk-bin\" /p:IntermediateOutputPath="<tmp>\desk-obj\" /p:FakesOutputPath="<tmp>\desk-fakes\" /v:m /nologo
```
- **Kết quả:** **THÀNH CÔNG (Exit Code 0)** — tạo mới cả `<tmp>\desk-obj\QLyNSu.exe` và `<tmp>\desk-bin\QLyNSu.exe`, không phát sinh lỗi hay cảnh báo mới.

### 2.3. Chạy NUnit Test
```powershell
dotnet test "D:\QL_NS\QuanLyNhanSu\HRMS.Tests\HRMS.Tests.csproj" -c Debug -o "<tmp>\tests" `
  -p:DesktopAssemblyPath="<tmp>\desk-bin\QLyNSu.exe" `
  --filter "FullyQualifiedName~AntigravityPayrollValidationTests|FullyQualifiedName~PayrollPublicationImmutabilityTests|FullyQualifiedName~PayrollPreparationWorkflowTests" `
  --logger "console;verbosity=normal"
```
- **Kết quả tổng hợp:** **83/83 PASSED, 0 FAILED, 0 SKIPPED** (thời gian 9,89s).
  - `AntigravityPayrollValidationTests` (mới tạo cho A1–A5): **40/40 PASSED, 0 FAILED, 0 SKIPPED** (613 ms).
  - `PayrollPublicationImmutabilityTests` (hồi quy A5): **PASSED 100%**.
  - `PayrollPreparationWorkflowTests` (hồi quy A3/workflow): **PASSED 100%**.

---

## 3. Những gì chưa xác minh được

1. **Chạy thực tế migration `V1_49` trên Oracle:** Theo quy tắc phối hợp mục 0.5, chỉ viết file `V1_49__company_wage_region.sql` và `V1_49_rollback__company_wage_region.sql`, chưa thực thi trên Oracle DB thực tế (chưa kiểm tra trực tiếp chạy lặp 2 lần và rollback trên Oracle instance).
2. **Kiểm thử tích hợp DB thực tế cho các truy vấn SQL mới:**
   - Truy vấn kiểm tra khóa sổ `TryLockKyCong` (join `TB_BANGCONG_CHITIET`, `TB_KYCONG`, `TB_CHAMCONG_LANTINH`, `TB_NHANVIEN`, `TB_CHAMCONG_BATTHUONG`).
   - Truy vấn `PayrollPreparationDataService.ValidatePolicyCompleteness` / `InspectPolicyIntegrity` và hành vi thực tế của trigger `TRG_LOCK_*` (`ORA-20021..20026`) sau khi áp dụng `V1_48`.
   - Truy vấn đọc/ghi `TB_CONGTY.VUNG_LUONG` trong `CONGTY.cs` (trước và sau `V1_49`).
   - Truy vấn chỉ đọc `POLICY_*_ID` / `PROFILE_*_ID` trong `FrmChiTietLuong.QueryPolicyAndProfileSnapshot`.
3. **Kiểm thử giao diện WinForms thủ công (E2E trên màn hình thực):** Chưa mở runtime `QLyNSu.exe` để bấm kiểm tra trực quan bố cục `FrmBangCong` (nút Xem danh sách), `FrmHopDongLaoDong` (mở với `InitialManv=25`), `FrmCauHinhLuong`, `FrmCongTy` (trường Vùng lương), `FrmPayrollPublication` (nút Xem danh sách) và `FrmChiTietLuong` (banner thực lĩnh âm).

---

## 4. Đề nghị cho Claude

1. **Đổi `PayrollIssueCatalog` thành `partial class`:**
   - Tại `HRMS.Business/CLASS_PAYROLL/PayrollIssues.cs` (dòng 66), đổi `public static class PayrollIssueCatalog` thành `public static partial class PayrollIssueCatalog` (và có thể thêm mã `E04_THIEU_LOAI_HOP_DONG`, `P10_CONG_TY_THIEU_VUNG` cùng action `PayrollIssueActions.OpenCompany = "OPEN_CONGTY"`).
   - Khi đó phần `PayrollValidationIssues.cs` có thể được gộp thẳng vào `PayrollIssueCatalog.Validation.cs` cho thống nhất một danh mục.
2. **Nối `InitialManv` và `InitialSoHd` trong `FrmPayrollRunResult.cs`:**
   - Tại `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollRunResult.cs` (nhánh `case PayrollIssueActions.OpenContracts:`), truyền trực tiếp tham số đã bổ sung trên `FrmHopDongLaoDong`:
     ```csharp
     string soHd = issue.Args != null && issue.Args.TryGetValue("SOHD", out var sohdObj) ? Convert.ToString(sohdObj) : null;
     await OpenForm(new QLyNSu.FrmHopDongLaoDong { InitialManv = manv, InitialSoHd = soHd }, "F_NV_HOPDONG");
     ```
3. **Hoàn thiện mã chặn `SKIPPED_EMPLOYEES` ở Giai đoạn 3:**
   - Đã để sẵn 2 điểm nối có chú thích `// TODO(Phase 3 - Claude)` tại `HRMS.Business/CLASS_PAYROLL/PayrollPublicationService.cs` (trong `BuildReview`) và `HRMS.Desktop/FORM_CHAMCONG/FrmPayrollPublication.cs` (trong `Guidance`). Khi có bảng `TB_PAYROLL_RUN_ISSUE` và `TB_PAYROLL_EXCLUSION`, chỉ cần bổ sung truy vấn đếm nhân viên bị bỏ qua chưa được đánh dấu "Không trả lương kỳ này" vào `BlockerDetails`.
4. **Nối `TB_CONGTY.VUNG_LUONG` vào Engine/Validator ở Giai đoạn 4:**
   - Cột `TB_CONGTY.VUNG_LUONG` (migration `V1_49__company_wage_region.sql`) cho phép `NULL` ban đầu; khi Claude nối vào `PayrollValidator`/`EmployeeProfileResolver` để phát sinh `P10_CONG_TY_THIEU_VUNG`, cần lưu ý thứ tự chạy migration `V1_48` -> `V1_49` và mở `FrmCongTy` từ action của `P10`.
5. **Đồng bộ thông báo `ORA-20021..20026` với trigger `V1_48`:**
   - `PayrollPreparationDataService.ProtectHistory` và `PayrollValidationIssues.TryFormatOraclePolicyLockError` đã cho phép chỉ cập nhật `NGAY_HET_HIEU_LUC` (từ ngày cuối kỳ lương muộn nhất đã dùng chính sách trở đi) và hiển thị hướng dẫn *"tạo chính sách mới, kết thúc bản cũ"*. Đề nghị kiểm tra `V1_48` giữ định dạng chuỗi `on or after YYYY-MM-DD` (nếu có) để `ErrorHelper` và `PayrollValidationIssues` trích xuất ngày chính xác.

