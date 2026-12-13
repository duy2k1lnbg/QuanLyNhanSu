# Kế hoạch: luồng tính lương Desktop, giao diện và thông báo lỗi cụ thể

Ngày lập: 03/12/2026. Trạng thái: **kế hoạch, chưa sửa code**.

Các quy tắc đã chốt:
- Lỗi **cấp kỳ** thì chặn cả kỳ.
- Thiếu dữ liệu ở **cấp nhân viên** thì bỏ qua người đó, vẫn tính cho những người còn lại, rồi tính bổ sung sau.
- Cư trú của người nước ngoài chỉ cảnh báo, chưa khai thì mặc định là cư trú.
- Hồ sơ BH/CĐ/thuế được sinh bằng một bước riêng "Sinh hồ sơ theo hợp đồng", không tự tạo ngầm khi đang tính.
- Người lao động tự khai thông tin bảo hiểm và người phụ thuộc.

---

## 1. Hiện trạng sau khi rà soát

### 1.1 Các form liên quan

| Form | Vai trò hiện tại | Vấn đề |
|---|---|---|
| `FrmBangLuong` | Chọn kỳ, nút Tính lương, xem kết quả, in, mở Công bố | Nút bị mờ khi chưa khóa kỳ, đã công bố hoặc thiếu quyền, nhưng **không nói lý do**. Lỗi chỉ hiện bằng MessageBox. Tiến trình giả (10% → 40% → 100%) |
| `FrmPayrollWorkflow` | Danh sách 10 bước chuẩn bị, chi tiết từng bước, nút "Mở nơi xử lý" | Sau commit `1c253b6`, các bước 4–8 không còn chặn, nên báo "Đủ điều kiện" rồi engine lại thất bại. Danh sách lỗi không nhóm, không lọc, không xuất được (không dùng được khi có vài nghìn dòng). Mỗi lần đóng form con thì kiểm tra lại toàn bộ kỳ |
| `FrmPayrollDataEditor` | Sửa trực tiếp 20 bảng (chính sách, hồ sơ, lịch làm việc, đơn từ, bất thường, hệ số OT) | Đã lọc được theo nhân viên và ngày. Chưa chọn sẵn đúng bản ghi lỗi, chưa có cột nguồn hồ sơ |
| `FrmPayrollPublication` | Công bố lương, khóa bất biến | Mỗi mã chặn chỉ có một câu hướng dẫn chung, không nêu số lượng hay tên người |
| `FrmBangCong`, `FrmBangCong_ChiTiet` | Khóa sổ kỳ, sửa công | **Cho khóa kỳ khi vẫn còn ngày chưa công bố hoặc bất thường.** Khi đã khóa thì không công bố hay sửa công được, còn engine lại bắt kỳ phải khóa, nên người dùng bị kẹt |
| `FrmHopDongLaoDong` | Hợp đồng | Không kiểm tra hợp đồng chồng lấn khi lưu, nên lỗi chỉ lộ ra lúc tính lương. Không mở thẳng theo mã nhân viên được |
| `FrmCauHinhLuong` | Chính sách lương, BHXH, thuế | Không kiểm tra lúc lưu: chính sách trùng hiệu lực, thiếu vùng, bậc thuế bị hở hoặc không đủ 5 bậc |
| `FrmCongTy` | Công ty | Chưa có trường vùng lương |
| `FrmChiTietLuong` | Chi tiết phiếu | Không hiển thị cảnh báo và nguồn hồ sơ đã dùng để tính |
| `FrmPheDuyetYeuCau` | Duyệt đơn và yêu cầu sửa hồ sơ (`INSURANCE_INFO`, `DEPENDENTS`) | Workflow tính lương không biết còn bao nhiêu yêu cầu đang chờ duyệt |

### 1.2 Vì sao thông báo lỗi chung chung

1. Mọi lỗi của `PayrollEngine` là `InvalidOperationException`. Các lỗi chính sách là `PolicyNotFoundException` / `AmbiguousPolicyException`, nhưng chúng kế thừa thẳng `Exception`, **không phải `BusinessException`**.
2. `ErrorHelper.ResolveUserFriendlyMessage` (trong `CLASS_SYSTEM/BusinessException.cs`) chỉ giữ nguyên nội dung lỗi khi đó là `BusinessException`. Mọi lỗi khác thành: *"Đã xảy ra sự cố kỹ thuật trong quá trình tính lương… (Mã đối chiếu: REF-xxxx)"*.
3. Một số thông báo đang viết bằng tiếng Anh: `Published attendance is stale…`, `Missing unambiguous effective OT rule.`, `No attendance days exist…`, `Overtime payroll inputs do not reconcile…`, `Expected 5 tax brackets…`, `Tax bracket continuity gap…`, `Expected 4 regional minimum wage…`.
4. Lỗi gộp của cả kỳ là một chuỗi rất dài trong MessageBox (`"[NV 25 - …]: …"`), không có nút xử lý. Với vài nghìn nhân viên thì không đọc được.
5. Bước kiểm tra trước (`PayrollReadinessService`) và engine kiểm tra **bằng hai bộ code khác nhau**, nên kết quả có thể vênh nhau, như đang xảy ra ở các bước 7 và 8.

---

## 2. Mô hình lỗi mới (dùng chung cho kiểm tra trước, engine, form kết quả và công bố)

```csharp
enum PayrollIssueScope    { Period, Employee }
enum PayrollIssueSeverity { BlockPeriod, SkipEmployee, Warning }

sealed class PayrollIssue {
    string Code;                 // vd "E07_NGAY_BAT_THUONG"
    PayrollIssueScope Scope;
    PayrollIssueSeverity Severity;
    decimal? Manv; string HoTen; DateTime? Ngay;
    string Detail;               // câu cụ thể, có số liệu: "Ngày 05/12: thiếu giờ ra (ca HC 08:00–17:00)"
    string ActionCode;           // khóa trong bảng hành động (mục 3)
    string ActionLabel;          // chữ trên nút: "Mở đơn điều chỉnh công ngày 05/12"
    Dictionary<string,object> Args; // MANV, NGAY, SOHD, POLICY_ID... để mở form đúng bản ghi
}
```

- Thêm một lớp **`PayrollValidator`** dùng chung. `PayrollReadinessService.Inspect` và `PayrollEngine` đều gọi lớp này, nên **cùng dữ liệu thì cùng ra một danh sách lỗi**.
- Engine ném **`PayrollBlockedException : BusinessException`** (chứa `List<PayrollIssue>`) khi gặp lỗi cấp kỳ. Gặp lỗi cấp nhân viên thì không ném, mà trả về `PayrollRunResult { Calculated, Skipped: List<PayrollIssue>, Warnings }`.
- Sửa `PolicyNotFoundException`, `AmbiguousPolicyException` và các exception chính sách khác để kế thừa `BusinessException`, đồng thời có nội dung tiếng Việt.
- `ErrorHelper` thêm nhánh `PayrollBlockedException`: không trả về câu "sự cố kỹ thuật", mà form sẽ hiện danh sách lỗi.
- Câu "sự cố kỹ thuật + mã đối chiếu" **chỉ dùng cho lỗi thật sự ngoài dự kiến** (mất kết nối, bug). Những lỗi này vẫn ghi log kèm mã REF.
- Nhiều nhân viên cùng một nguyên nhân thì **gộp theo `Code` + tham số chung**. Ví dụ: "312 nhân viên · Thiếu hệ số tăng ca cho *Ngày nghỉ – Ca đêm* hiệu lực từ 01/12/2026" hiện thành **một dòng** với một nút xử lý.

---

## 3. Danh mục lỗi → thông báo cụ thể → việc cần làm

Mỗi thông báo đều trả lời đủ 3 ý: **cái gì sai** (có số liệu), **ở đâu** (form, bản ghi) và **bấm gì để sửa**.

### 3.1 Chặn cả kỳ (`BlockPeriod`)

| Mã | Ví dụ thông báo | Việc cần làm / nút |
|---|---|---|
| P01_KY_KHONG_TON_TAI | Chưa có kỳ công 12/2026. | **Mở Bảng công → Thêm kỳ 12/2026** (`FrmBangCong`) |
| P02_KY_CHUA_KHOA | Kỳ 12/2026 chưa khóa sổ. Trước khi khóa cần: 0 ngày chưa công bố, 0 bất thường. | **Mở Bảng công → Khóa sổ kỳ 12/2026**. Nếu còn ngày chưa công bố hoặc bất thường thì hướng sang P08 / E07 trước |
| P03_LUONG_DA_CONG_BO | Lương 11/2026 đã công bố ngày 05/12/2026 bởi *user*, không tính lại được. | **Lập điều chỉnh lương vào kỳ sau** (`FrmDieuChinhLuong`). Không có nút tính lại |
| P04_THIEU_CHINH_SACH | Không có **chính sách BHXH** hiệu lực ngày 31/12/2026 (chính sách gần nhất *BHXH-2026-01* hết hạn 30/11/2026). | **Mở Cấu hình lương → Chính sách BHXH** (`FrmPayrollDataEditor`, `TB_CHINH_SACH_BHXH`), gia hạn hoặc thêm bản mới |
| P05_TRUNG_CHINH_SACH | Có 2 chính sách lương cùng hiệu lực ngày 31/12/2026: *CSL-01* (01/01–…), *CSL-02* (01/12–…). | Mở đúng 2 bản ghi, **đặt ngày hết hiệu lực cho CSL-01 là 30/11/2026** |
| P06_THIEU_VUNG_LUONG | Chính sách BHXH *BHXH-2026-01* mới có 3/4 vùng (thiếu vùng 4). | Mở `TB_CHINH_SACH_BHXH_VUNG`, lọc theo chính sách đó |
| P07_BAC_THUE_SAI | Biểu thuế 2026 có 4/5 bậc; bậc 2 kết thúc 30 triệu nhưng bậc 3 bắt đầu 32 triệu (hở 2 triệu). | Mở `TB_THUE_TNCN_BAC`, lọc theo chính sách |
| P08_CONG_CHUA_CONG_BO | 37 ngày công của 12 nhân viên chưa công bố, mà kỳ đang khóa nên không công bố được. | Nút dẫn từng bước **"Mở khóa → Công bố lại → Khóa lại"** (mục 4.1). Chỉ hiện khi người dùng có quyền sửa Bảng công |
| P09_KHONG_CO_NV_HOP_LE | Không có nhân viên nào có hợp đồng hiệu lực trong 12/2026. | **Mở Hợp đồng lao động** |
| P10_CONG_TY_THIEU_VUNG | Công ty *ABC* chưa khai báo vùng lương. | **Mở Công ty → trường Vùng lương** (`FrmCongTy`) |
| P11_DU_LIEU_DOI_KHI_TINH | Trong lúc tính, *hợp đồng HD-0123 của NV 25* bị sửa (08:41 bởi *user*). Chưa ghi bảng lương nào. | Nút **Tính lại**. Engine tự thử lại 1 lần trước khi báo lỗi |
| P12_CSDL | Thiếu bảng/cột `…` (ORA-00942/00904); cần chạy `database/migrations/…`. | Chuyển cho quản trị viên/DBA. Nút **Sao chép chi tiết** |

### 3.2 Bỏ qua nhân viên (`SkipEmployee`)

| Mã | Ví dụ thông báo | Việc cần làm / nút |
|---|---|---|
| E01_KHONG_HOP_DONG | Không có hợp đồng hiệu lực trong 12/2026 (hợp đồng gần nhất HD-0099 hết hạn 31/10/2026). | **Mở hợp đồng của NV 25** (`FrmHopDongLaoDong`, lọc MANV) → gia hạn hoặc thêm phụ lục |
| E02_LUONG_BANG_0 | HD-0123 không có lương thỏa thuận, và không có mức lương hiệu lực. | Mở HD-0123, nhập lương, hoặc mở **Nâng lương** (`FrmNangLuong_NhanVien`) |
| E03_HOP_DONG_CHONG_LAN | HD-0120 (đến 15/12) trùng với HD-0123 (từ 10/12). | Mở 2 hợp đồng, sửa ngày kết thúc HD-0120 thành 09/12 |
| E04_THIEU_LOAI_HOP_DONG | HD-0123 chưa có loại/thời hạn, nên không xác định được việc đóng BH và cách khấu trừ thuế. | Mở HD-0123 và chọn loại hợp đồng |
| E05_KHONG_CO_NGAY_CONG | Không có dòng công nào trong 12/2026 (chưa phân ca). | **Mở Phân ca** (`TB_LICH_LAMVIEC`, lọc MANV, tháng) |
| E06_NGAY_CHUA_CONG_BO | Ngày 05, 06/12 chưa công bố. | **Công bố lại công** (nếu kỳ đang khóa thì chuyển sang P08) |
| E07_NGAY_BAT_THUONG | Ngày 05/12: *thiếu giờ ra* (ca HC 08:00–17:00), chưa xác minh. | Mở đúng bản ghi `TB_CHAMCONG_BATTHUONG`, hoặc lập **đơn điều chỉnh công ngày 05/12** theo `MA_LOI` (dùng `AttendanceAction()` có sẵn) |
| E08_CONG_LECH_PHIEN_BAN | Ngày 05/12 đã đổi dữ liệu nguồn sau lần công bố lúc 08:30. | **Công bố lại công** |
| E09_THIEU_HE_SO_OT | Ngày 06/12 có 3 giờ OT (*Ngày nghỉ – Ca đêm*) nhưng chưa có hệ số hiệu lực, hoặc có 2 hệ số trùng. | Mở `TB_HESO_TANGCA`, lọc theo loại công/ca. Lỗi thường dính nhiều người nên được gộp |
| E10_OT_KHONG_KHOP | Giờ OT tính được 12,5 giờ, khác với 12 giờ đã công bố. | **Công bố lại công** cho nhân viên này |
| E11_THIEU_HO_SO | Thiếu hồ sơ *bảo hiểm* hiệu lực ngày 31/12/2026. | Nút **Sinh hồ sơ theo hợp đồng** (cho các nhân viên đang chọn) hoặc mở editor hồ sơ |
| E12_TRUNG_HO_SO | 2 hồ sơ thuế cùng hiệu lực 31/12/2026 (ID 101: 01/01–…, ID 245: 01/06–…). | Mở 2 bản ghi, đặt ngày kết thúc cho ID 101 |
| E13_LOI_NPT | Không đọc được người phụ thuộc (bản ghi ID 77 thiếu tháng bắt đầu). | Mở `TB_DANG_KY_GIAM_TRU_NPT`, lọc MANV |

### 3.3 Cảnh báo (`Warning`, vẫn tính lương)

| Mã | Ví dụ | Gợi ý |
|---|---|---|
| W01_NN_CHUA_KHAI_CU_TRU | Nhân viên quốc tịch Nhật chưa khai cư trú, đang tính như người cư trú. Nếu thực tế không cư trú thì thuế bị khấu trừ thiếu. | Mở hồ sơ thuế. **Hiển thị nổi bật** |
| W02_THIEU_CCCD | Chưa có CCCD, nên không có mã số thuế cá nhân. | Mở hồ sơ nhân viên |
| W03_HO_SO_TU_DONG | 1.240 nhân viên đang dùng hồ sơ hệ thống tự sinh, chưa tự khai hoặc xác nhận. | Danh sách, xuất Excel để nhắc nhân viên khai qua Mobile/Web |
| W04_YEU_CAU_CHO_DUYET | 18 yêu cầu sửa hồ sơ BH / người phụ thuộc đang chờ duyệt. | Mở `FrmPheDuyetYeuCau` |
| W05_OT_VUOT_GIOI_HAN | 46 giờ OT trong tháng (giới hạn 40 giờ). | Mở đơn tăng ca |
| W06_THUC_LINH_AM | Thực lĩnh −1.200.000 đ (tạm ứng 5.000.000 đ). | Mở Ứng lương |
| W07_NGHI_TU_14_NGAY | Nghỉ không lương 16 ngày làm việc, nên không đóng BHXH tháng này (thông tin). | Không cần làm gì |

---

## 4. Kế hoạch giao diện theo từng form

### 4.1 `FrmPayrollWorkflow`: trung tâm chuẩn bị tính lương
- **Thanh tổng quan** (thay cho `_summary`): `Chặn kỳ: 0 · Sẽ bỏ qua: 50 NV · Cảnh báo: 120 · Đủ điều kiện: 2.950/3.000 NV`.
- **Lưới các bước:** thêm cột *Mức độ* (biểu tượng chặn/bỏ qua/cảnh báo) và *Số lượng*.
- **Lưới vấn đề:**
  - Nhóm theo `Code` (thu gọn/mở rộng), cột Mã NV · Họ tên · Phòng ban · Ngày · Vấn đề (`Detail`) · Việc cần làm (`ActionLabel`).
  - Có ô tìm kiếm, lọc theo phòng ban, chọn nhiều dòng, **Xuất Excel**.
- **Nút hành động động:** chữ trên nút lấy theo `ActionLabel` của dòng đang chọn, ví dụ "Mở đơn điều chỉnh công ngày 05/12 – NV 25". Bấm vào thì mở đúng form, đúng bản ghi qua `Args`.
- **Sau khi đóng form con:** chỉ kiểm tra lại **những nhân viên vừa được xử lý** (`Inspect(period, manvList)`), không chạy lại cả kỳ (với 3.000 nhân viên thì chạy lại cả kỳ rất chậm).
- **Nút mới:**
  - **Sinh hồ sơ theo hợp đồng:** xem trước "Sẽ tạo 1.240 hồ sơ BH, 1.240 CĐ, 300 thuế; mặc định …", xác nhận, rồi chạy trong một transaction.
  - **Mở khóa → Công bố lại → Khóa lại** (cho P08): hộp xác nhận ghi rõ 3 bước. Bước nào lỗi thì dừng và giữ nguyên trạng thái, có ghi log.
- **Nút Tính:** sáng khi **không còn lỗi chặn kỳ**. Chữ trên nút: "Tính lương 2.950 NV (bỏ qua 50)". Hộp xác nhận liệt kê các nhóm lý do bị bỏ qua.

### 4.2 `FrmBangLuong`
- **Giải thích vì sao nút mờ:** thêm nhãn hoặc tooltip cạnh nút Tính lương, ví dụ "Chưa khóa sổ kỳ 12/2026 – Mở Bảng công", "Lương đã công bố 05/12 – không tính lại được", "Cần quyền sửa Bảng lương".
- **Tiến trình thật:** báo theo số nhân viên đã tính ("Đang tính 1.204/2.950 – Nguyễn Văn A"), có nút Hủy (hủy trước khi ghi DB).
- **Sau khi tính:** mở form mới **`FrmPayrollRunResult`** thay cho MessageBox:
  - Dòng đầu: `Đã tính 2.950 · Bỏ qua 50 · Cảnh báo 120 · Lần tính #RUN_ID`.
  - Hai tab *Bỏ qua* và *Cảnh báo*, dùng cùng lưới gộp và nút hành động như workflow. Có Xuất Excel và Sao chép.
- **Khi chặn cả kỳ:** cũng dùng `FrmPayrollRunResult`, ghi rõ "Chưa ghi bảng lương nào" và các lỗi P.
- **Khu "Nhân viên chưa tính"** trên form chính (badge số lượng), chọn nhiều người rồi bấm **Tính bổ sung**.
- **Lưới bảng lương:** thêm cột Trạng thái (đã tính / có cảnh báo) với biểu tượng. Bấm biểu tượng thì xem cảnh báo của dòng đó.

### 4.3 `FrmPayrollPublication`
- Mã chặn mới **`SKIPPED_EMPLOYEES`**: "50 nhân viên chưa được tính lương. Công bố sẽ khóa vĩnh viễn kỳ này nên họ không được tính bổ sung nữa". Hai nút:
  - **Mở danh sách.**
  - **Đánh dấu "Không trả lương kỳ này"**: bắt buộc nhập lý do cho từng người hoặc từng nhóm, có ghi log.
- Các câu trong `Guidance(code)` thay bằng câu có số liệu. Ví dụ `INPUT_CHANGED`: "Công của 3 nhân viên (NV 25, 31, 40) đổi sau khi tính lương lúc 08:41 – Công bố lại công rồi Tính bổ sung cho 3 nhân viên này".
- Trước khi công bố, hiển thị tóm tắt cảnh báo: W01 (người nước ngoài), W06 (thực lĩnh âm), W03.

### 4.4 `FrmPayrollDataEditor`
- Nhận thêm `focusRecordId`: tự chọn và tô sáng đúng bản ghi bị lỗi.
- Bảng hồ sơ thêm cột **Nguồn** (`TU_DONG` / `KHAI_BAO` / `NHAN_SU`) và thao tác **Xác nhận hàng loạt**.
- Có dải thông báo phía trên: "Đang xử lý: E07 – NV 25 – ngày 05/12" và nút **Quay lại danh sách**.

### 4.5 Chặn lỗi ngay tại form nguồn (để không đến lúc tính lương mới phát hiện)
| Form | Kiểm tra thêm |
|---|---|
| `FrmBangCong` (Khóa sổ) | Không cho khóa khi còn ngày chưa công bố, bất thường chặn chốt hoặc ngày lệch phiên bản. Thông báo nêu số ngày, số nhân viên và nút **Xem danh sách** |
| `FrmHopDongLaoDong` | Khi lưu: kiểm tra chồng lấn với hợp đồng khác của cùng nhân viên, bắt buộc loại hợp đồng và lương > 0. Có tham số mở thẳng theo `InitialManv` / `InitialSoHd` |
| `FrmCauHinhLuong` | Khi lưu: không cho chính sách trùng hiệu lực, BHXH đủ 4 vùng, bậc thuế đủ và liên tục |
| `FrmCongTy` | Thêm trường **Vùng lương** (bắt buộc) |
| `FrmChiTietLuong` | Hiện cảnh báo của phiếu và nguồn hồ sơ đã dùng (BH/CĐ/thuế, số người phụ thuộc) |
| `FrmPheDuyetYeuCau` | Badge số yêu cầu sửa hồ sơ đang chờ duyệt, liên kết từ W04 |

### 4.6 Quy ước chung
- Mọi chuỗi mới đi qua `TranslationManager`.
- Không MessageBox nào chỉ có nút OK cho lỗi nghiệp vụ: phải có nút dẫn đến nơi sửa.
- Câu thông báo luôn nêu **ai / ngày nào / giá trị gì / mở đâu**. Không dùng từ chung chung như "kiểm tra lại dữ liệu".

---

## 5. Thay đổi phía Business và DB

1. `PayrollValidator`, `PayrollIssue`, `PayrollBlockedException`, danh mục mã ở mục 3 (đặt mã và câu mẫu trong một lớp tĩnh `PayrollIssueCatalog`).
2. `PayrollEngine`:
   - Trả về `PARTIAL_SUCCESS` khi có người bị bỏ qua.
   - Thêm `RecalculateEmployees(period, manvList)` để tính bổ sung.
   - Bỏ `GetOrProvision*`.
   - Đổi các thông báo tiếng Anh sang mã lỗi.
   - Báo tiến trình theo từng nhân viên.
   - Tự thử lại 1 lần khi gặp P11.
3. Bảng mới **`TB_PAYROLL_RUN_ISSUE`** (RUN_ID, MANV, CODE, SEVERITY, DETAIL, ARGS_JSON, RESOLVED_AT) để lưu người bị bỏ qua và cảnh báo của mỗi lần tính.
4. Các bảng hồ sơ thêm cột `NGUON_HO_SO`. `TB_CONGTY` thêm cột `VUNG_LUONG`.
5. `PayrollPublicationService`: thêm mã chặn `SKIPPED_EMPLOYEES` và bảng `TB_PAYROLL_EXCLUSION` (MANV, kỳ, lý do, người đánh dấu).
6. `ErrorHelper`: thêm nhánh `PayrollBlockedException`, đổi các exception chính sách sang kế thừa `BusinessException`.
7. **Hiệu năng (rủi ro):** `LoadEmployeePayrollInput` chạy khoảng 10 câu SQL cho mỗi nhân viên, tức khoảng 30.000 câu cho 3.000 người. Nên chuyển sang đọc theo lô (đọc theo kỳ một lần, rồi chia theo MANV) trước khi triển khai thật.

## 6. Thứ tự triển khai

| Giai đoạn | Nội dung | Kết quả thấy được |
|---|---|---|
| 1 | Mô hình lỗi, danh mục mã, `ErrorHelper`, đổi thông báo sang tiếng Việt | Hết câu "sự cố kỹ thuật" với lỗi nghiệp vụ |
| 2 | `PayrollValidator` dùng chung; kiểm tra trước và engine ra cùng một kết quả | Hết tình trạng báo "đủ điều kiện" rồi engine lại lỗi |
| 3 | Bỏ qua nhân viên thiếu dữ liệu, `TB_PAYROLL_RUN_ISSUE`, tính bổ sung | Không còn "1 người lỗi là hủy cả kỳ" |
| 4 | Bước sinh hồ sơ theo hợp đồng, mặc định mới, dọn mã số thuế giả | Không còn tự tạo hồ sơ ngầm |
| 5 | Giao diện: `FrmPayrollWorkflow`, `FrmPayrollRunResult`, `FrmBangLuong`, `FrmPayrollPublication`, `FrmPayrollDataEditor` | Lỗi có nút dẫn đến đúng chỗ sửa |
| 6 | Kiểm tra tại form nguồn (mục 4.5) và `FrmCongTy` | Lỗi bị chặn từ lúc nhập liệu |
| 7 | Test: mỗi mã lỗi một test; test bỏ qua/tính bổ sung; cập nhật test 09/10; test hiệu năng 3.000 NV | Bảo vệ hồi quy |

## 7. Rà soát trigger Oracle liên quan tính lương (03/12/2026, theo file migration)

Chưa truy vấn trực tiếp DB được, nên phần này dựa trên định nghĩa trigger trong `database/migrations` và `database/synthetic200`. Câu SQL kiểm tra trạng thái thật trong DB nằm ở cuối mục.

| Nhóm trigger | Nguồn | Tác dụng | Ảnh hưởng tới tính lương |
|---|---|---|---|
| `CC_REV_LICH/RAW/OT/LEAVE/ADJUST/POLICY/SHIFT/FRAME` + thủ tục `CC_TOUCH_PERIOD` | `synthetic200/hr_input_revisions.sql` (cài qua `finalize_hr.sql`) | Mỗi lần thêm/sửa/xóa lịch làm việc, bảng công thô, đơn OT, đơn nghỉ, đơn điều chỉnh, quy định công, phiên bản ca, khung giờ thì tăng `CONG_INPUT_REV`. **Nếu kỳ đang `KHOA<>0` thì báo ORA-20193** | 🔴 **Mâu thuẫn với quy tắc "phải khóa kỳ mới tính lương"**: khi kỳ đã khóa thì mọi đơn nghỉ/OT/điều chỉnh rơi vào kỳ đó (kể cả đơn nhân viên gửi từ Mobile/Web) đều bị từ chối. `CC_REV_POLICY` và `CC_REV_SHIFT` quét toàn bộ khoảng `TU_NGAY..DEN_NGAY` (hoặc đến 9999), nên khi tháng cũ đã khóa thì **không sửa hay đóng được phiên bản ca/quy định cũ nữa**. Trước đây ORA-20193 hiện thành "sự cố kỹ thuật"; nay đã có thông báo cụ thể |
| `TRG45_PERIOD_FROZEN`, `TRG45_PAYROLL_FROZEN`, `TRG45_FREEZE_01..25` + `HRMS_ASSERT_PAYROLL_OPEN` | V1_45 | Khi `LUONG_CONGBO_LOCKED=1`: cấm sửa bảng lương, công và đơn từ của kỳ (ORA-20044). Công bố một phiếu lương sẽ tự đặt `LUONG_CONGBO_LOCKED=1, KHOA=1` cho cả kỳ | 🟢 Đúng thiết kế. 🟠 Mỗi dòng ghi vào 25 bảng đều chạy `SELECT … FOR UPDATE` trên dòng kỳ trong `TB_KYCONG`. Với vài nghìn nhân viên, việc ghi bảng lương (khoảng 10 dòng con mỗi người) và import công (nhân viên × 31 ngày) tốn thêm hàng chục nghìn lần khóa. Ngoài ra, mọi người sửa công cùng một kỳ sẽ phải chờ nhau đến khi giao dịch kia commit |
| `TRG_LOCK_LUONG_POLICY`, `_BHXH_POLICY`, `_BHXH_VUNG`, `_CONGDOAN_POLICY`, `_THUE_POLICY`, `_THUE_BAC` | V1_16, V1_37 | Cấm **mọi** UPDATE/DELETE chính sách đã có bảng lương tham chiếu (ORA-20021) | 🔴 **Bẫy quy trình:** muốn ra chính sách mới thì phải đặt ngày hết hiệu lực cho bản cũ, nhưng trigger cấm luôn việc sửa ngày đó. Hệ quả là có 2 chính sách cùng hiệu lực (P05) hoặc phải nhờ DBA sửa tay. **Cần sửa trigger để cho phép riêng việc đặt `NGAY_HET_HIEU_LUC`** khi ngày đó ≥ kỳ lương cuối cùng đã dùng chính sách này. Test 07 lỗi vì dữ liệu test (IDBL=1934 không tồn tại), không chứng minh được trigger thiếu |
| `TRG_AUTO_BAOHIEM` | V1_4; bị `DISABLE` ở V1_19 / `finalize_hr.sql` | Tự sinh hồ sơ bảo hiểm giả `BH_<MANV>`, `LUONG_BHXH=0` khi thêm nhân viên | 🟠 `cutover_hr.sql` có `ENABLE` lại trước khi `finalize_hr.sql` tắt. Cần xác nhận trong DB rằng trigger đang **DISABLED** |
| `TR_AI_*` (có `TR_AI_BANGLUONG`, `TR_AI_PAYROLL_RUN`, `TR_AI_KYCONG`…) | V1_22/23 | Trigger cấp câu lệnh, tăng `TB_AI_REVISION` để làm mới cache AI | 🟢 Nhẹ (mỗi câu lệnh chỉ chạy 1 lần), không ảnh hưởng số liệu |
| `TRG_AUDIT_*`, `TRG_ENFORCE_*`, `USER_INSERT`, `INSERT_FUNC/REPORT` | các migration khác | Audit và phân quyền | Không liên quan tính lương |
| `UAT_REV_*` | `synthetic200/input_revisions.sql` | Bản dành cho schema `HR_UAT_200` | Không chạy trên schema HR |

**Việc cần làm thêm do trigger** (đưa vào giai đoạn 2/6):
1. Quyết định lại thứ tự khóa: hoặc (a) cho phép đơn từ của kỳ đã khóa nhưng chưa công bố lương (sửa `CC_TOUCH_PERIOD` chỉ chặn khi `LUONG_CONGBO_LOCKED=1`, dựa vào revision để buộc công bố và tính lại), hoặc (b) giữ chặn nhưng có nút dẫn từng bước "Mở khóa → Công bố lại → Khóa lại" như mục 4.1. **Khuyến nghị (a)**, vì nhân viên nộp đơn muộn qua Mobile là chuyện thường xuyên.
2. Sửa `CC_REV_POLICY/SHIFT`: chỉ tăng revision cho các kỳ **chưa khóa**, và không báo lỗi khi chỉ đóng `DEN_NGAY` về một ngày thuộc kỳ chưa khóa.
3. Sửa `TRG_LOCK_*`: cho phép UPDATE riêng cột `NGAY_HET_HIEU_LUC` (và `TRANG_THAI` sang hết hiệu lực) với điều kiện không cắt vào kỳ lương đã dùng chính sách.
4. Đo thời gian ghi bảng lương 3.000 người khi có `TRG45_FREEZE_*`. Nếu chậm, đổi sang kiểm tra 1 lần mỗi câu lệnh (compound trigger) thay vì mỗi dòng.

SQL kiểm tra trạng thái thật (chạy bằng user HR, chỉ đọc):

```sql
SELECT TRIGGER_NAME, TABLE_NAME, STATUS, TRIGGERING_EVENT
FROM USER_TRIGGERS
WHERE TRIGGER_NAME LIKE 'CC_REV%' OR TRIGGER_NAME LIKE 'TRG45%' OR TRIGGER_NAME LIKE 'TRG_LOCK%'
   OR TRIGGER_NAME IN ('TRG_AUTO_BAOHIEM','TRG_AUTO_PHUCAP')
ORDER BY TRIGGER_NAME;
SELECT NAME, TYPE, LINE, TEXT FROM USER_ERRORS WHERE TYPE IN ('TRIGGER','PROCEDURE') ORDER BY NAME, LINE;
```

## 8. Tiến độ

- **Giai đoạn 1 (03/12/2026): đã làm.**
  - Thêm `CLASS_PAYROLL/PayrollIssues.cs` (`PayrollIssue`, `PayrollIssueCatalog`, `PayrollIssueException`, `PayrollBlockedException`).
  - Engine, `PolicyResolver` và `EmployeeProfileResolver` ném lỗi có mã kèm nội dung tiếng Việt cụ thể; các exception chính sách kế thừa `BusinessException`.
  - `ErrorHelper` có thông báo cho ORA-20193 và ORA-20021.
  - Desktop có form mới `FrmPayrollRunResult` (gộp theo nhóm, lọc, xuất Excel, nút mở nơi xử lý, nút Tính lại). `FrmBangLuong` hiện lý do khi nút Tính lương bị mờ.
  - Sửa luôn lỗi phụ: hệ số OT bị trùng trước đây gây lỗi `Sequence contains more than one element`, nay báo E09.
- **Sửa trigger (03/12/2026): đã viết migration, CHƯA chạy trên Oracle.**
  - `database/migrations/V1_48__payroll_trigger_workflow_fixes.sql` và file rollback `V1_48_rollback__…` (khôi phục nguyên văn định nghĩa cũ).
  - `CC_TOUCH_PERIOD` bỏ ORA-20193: kỳ đã công bố lương thì bỏ qua; kỳ `KHOA=1` vẫn tăng revision.
  - `CC_REV_LEAVE/OT/ADJUST` chỉ tính đơn đã `APPROVED`.
  - `TRG_LOCK_*_POLICY` cho phép riêng việc đặt `NGAY_HET_HIEU_LUC` từ ngày cuối kỳ lương muộn nhất đã dùng chính sách trở đi.
  - Có preflight: chỉ chạy khi các trigger cũ và các cột cần dùng đều tồn tại.
  - `AttendanceApprovalService` dùng cùng quy tắc: chỉ chặn duyệt đơn khi lương đã công bố.
  - `ErrorHelper` có thông báo cho ORA-20021..20026.
  - Test: thêm `PayrollIssueCatalogTests` (6 test); cập nhật 2 test `TransactionalIntegrityTests` theo cách báo lỗi mới. Toàn bộ test không thuộc nhóm AI: không có lỗi mới so với bản trước (41 lỗi cũ do dữ liệu DB/môi trường).
  - Chưa làm: `TRG_LOCK_BHXH_VUNG` và `TRG_LOCK_THUE_BAC` vẫn chặn tuyệt đối (đúng ý: không sửa vùng hay bậc của chính sách đã dùng); chưa đo hiệu năng `TRG45_FREEZE_*`.
- **Song song với Antigravity:** xem `prompts/ANTIGRAVITY_PAYROLL_PARALLEL_TASKS_20261203.md` (A1–A7, migration `V1_49`).

## 9. Cần xác nhận trước khi làm
- Có cho phép **công bố lương khi còn người bị đánh dấu "Không trả lương kỳ này"** không, hay bắt buộc phải tính hết?
- Nút "Mở khóa → Công bố lại → Khóa lại" cần quyền nào: chỉ nhân sự chấm công, hay quản lý cấp cao hơn?
- Mức độ của W01 (người nước ngoài chưa khai cư trú): giữ cảnh báo như đã chốt, hay chặn riêng khi thu nhập vượt một ngưỡng nào đó?
