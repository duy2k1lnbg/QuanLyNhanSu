# Bản sửa hội thoại và chẩn đoán cache AI — 15/10/2026

## Trạng thái

Đã sửa mã nguồn, build và kiểm thử. **Chưa thay DLL trên IIS/VPS**. Kiểm tra mô hình thật chạy từ tiến trình kiểm thử trên máy phát triển, kết nối Ollama và Qdrant đang dùng; không phải bằng phiên đăng nhập Web trên IIS. Bộ tri thức 112 chunks trên VPS đã được khôi phục trước đó; bản sửa này không thay collection hay dữ liệu Oracle.

## Cache thực sự đang làm gì?

| Lớp | Được gọi trong luồng hiện tại | Thời hạn / giới hạn |
| --- | --- | --- |
| Embedding câu hỏi | Có: tránh tính lại vector với cùng khóa câu hỏi, model/version và namespace | 24 giờ, 5.000 mục |
| Kết quả SQL | Chỉ EMPLOYEE COUNT có SourceRevision > 0; khóa bao gồm quyền, phạm vi, tham số và revision | 60 giây, 1.000 mục |
| PlanCache / EntityCache | Có khai báo kho, chưa nối vào luồng xử lý production | Không được tính là cache đang hoạt động |
| Kết quả tìm kiếm Qdrant / câu trả lời Ollama | Chưa có cache | Mỗi câu vẫn tìm dẫn chứng và sinh câu trả lời |

Vì vậy hỏi lại nội quy có thể vẫn chậm: embedding đã hit, nhưng Qdrant và phần sinh câu trả lời qwen2.5:7b vẫn chạy. Khác cách diễn đạt, khác chủ đề được phân giải hoặc khác model/version có thể tạo khóa embedding khác; đây không phải semantic answer cache. Cache SQL không áp dụng cho lương, bảo hiểm, thông tin cá nhân. SourceRevision không hợp lệ thì truy vấn đếm cũng bỏ qua cache.

Tất cả các cache trên ở RAM trong từng tiến trình. Recycle IIS/restart làm mất cache; nhiều worker/máy chủ có cache và bộ đếm riêng. Không có Redis hay bảng cache bền vững được bổ sung.

## Các thay đổi

- Thêm bộ đếm embedding: entries, hits, misses, loads, published, coalesced, rejected; thêm coalesced cho kết quả SQL và trace CACHE_EMBEDDING không ghi câu hỏi thô.
- Gộp các yêu cầu cùng khóa đang tính để chỉ tính một lần. Không lưu vector rỗng, NaN hoặc Infinity; sao chép mảng để caller không làm hỏng vector trong cache.
- Thêm GET /api/ai/cache-status, yêu cầu JWT của Admin. Trả processId, bộ đếm hai lớp và TTL; không trả nội dung cache.
- Câu tiếp nối chính sách như “yêu cầu đó”, “đơn này”, “quy trình trên” sử dụng chủ đề trước do người dùng đưa ra và truy xuất dẫn chứng mới. Thiếu hoặc mơ hồ chủ đề phê duyệt thì yêu cầu làm rõ. Chủ đề được giữ riêng theo phiên, không sử dụng câu trả lời cũ làm sự thật.
- Phần sinh trả lời nhận câu hỏi hiện tại, còn chủ đề trước nằm trong ngữ cảnh; tránh lặp lại toàn bộ câu trả lời trước. Các quy tắc nhận diện nhân viên/thời gian hiện có được giữ lại. Đây chưa phải bộ phân giải mọi từ ám chỉ trong mọi lĩnh vực.
- Yêu cầu trả lời tiếng Việt; chặn đầu ra có đoạn chữ Trung/Nhật/Hàn bất thường, cho phép tên/trích dẫn đã có trong đầu vào. Không đưa đầu ra bị chặn cho người dùng; luồng có dẫn chứng sử dụng phương án dự phòng hiện có. Không phải bộ kiểm định mọi ngôn ngữ.
- Nguồn hiển thị lấy từ provenance thực tế, bỏ nhãn AI_READONLY mặc định cho câu trả lời không đọc Oracle.
- Bu.dll cũng bao gồm bản sửa Qdrant lấy endpoint từ cấu hình tập trung đã làm trước đó.

## Chứng cứ kiểm thử

- 22/22 ca mới qua: định tuyến chính sách, tham chiếu chủ đề, yêu cầu làm rõ, cô lập phiên, ngôn ngữ, hit cache, hết TTL, bỏ qua dữ liệu nhạy cảm và gộp 10 yêu cầu thành một lần tính embedding.
- Bộ kiểm tra liên quan: 212 ca, 207 qua, 5 lỗi. Đã chạy đúng 5 ca này trên binary trước thay đổi và xác nhận cả 5 lỗi đã tồn tại. Tên lỗi ở manifest.json; không sửa logic Payroll ngoài phạm vi hiện tại.
- Build Bu.dll và HRMS_API.dll thành công; vẫn có cảnh báo cũ của dự án.
- Kiểm tra thật với qwen2.5:7b, bge-m3:latest và Qdrant VPS: câu “Ai có thẩm quyền phê duyệt yêu cầu đó?” sau chủ đề sửa công trả lời tiếng Việt, dẫn BM-01/MUC-01 v2.0.0-demo, BypassedLlm=false. Tài liệu demo được ghi rõ là demo, không thay thế quy chế thực tế.
- Lặp truy xuất cùng câu đã phân giải: số lần HTTP embedding vẫn là 1, entries=1, hits=1, misses=1, loads=1, published=1. Xem final-live-followup-cache.log.
- Kiểm tra thật dùng quyền được thiết lập trong test, không kiểm tra trực tiếp tài khoản Web hay cơ chế cấp quyền Oracle của VPS. Chưa chứng minh hit trong tiến trình IIS đang phục vụ người dùng cho đến khi cài bản sửa.

## Cài trên VPS

1. Sao lưu bin/Bu.dll và bin/HRMS_API.dll hiện tại.
2. Dừng ứng dụng/App Pool trong cửa sổ bảo trì ngắn để tránh nạp hai assembly khác phiên bản.
3. Chép **cả Bu.dll và HRMS_API.dll ở thư mục này** vào bin của API đang phục vụ tryhardagain.com; không chỉ chép Bu.dll.
4. Khởi động lại App Pool. Không chép nguyên build/ hay Web.config từ workspace. Giữ cấu hình Oracle, TB_CONFIG, endpoint Qdrant localhost/127.0.0.1 đã chọn trên VPS và các khóa bí mật hiện có.
5. Không cần build APK, PC hoặc frontend Web cho các sửa đổi backend này. Không có migration/schema hoặc tác vụ reindex đi kèm.
6. Nếu cần hoàn tác: dừng ứng dụng, khôi phục cả hai DLL từ cùng bản sao lưu rồi khởi động lại.

## Xem cache trên VPS sau khi cài

Gọi **GET https://tryhardagain.com/api/api/ai/cache-status** với Authorization: Bearer <JWT_ADMIN>. Không dùng token trong URL; không chia sẻ token. Thiếu quyền nhận lỗi xác thực/phân quyền; bản API cũ chưa có endpoint có thể trả 404.

- Ghi nhận processId và embedding.loads/hits trước khi hỏi.
- Dùng nguyên một câu độc lập như “Nội quy lao động và quy tắc ứng xử trong công ty gồm những gì?” hai lần liên tiếp với cùng cấu hình; tránh câu chứa “đó/này” khi đo hit vì truy vấn đã phân giải có thể khác nhau.
- Gọi lại cache-status. Sau lần đầu chưa có khóa, lần lặp cần tăng hits, không tăng loads cho chính khóa đó. Các request đồng thời khác có thể làm tăng bộ đếm tổng; nên thử khi ít người dùng.
- So sánh cùng processId. Nếu IIS recycle hoặc request sang worker khác, bộ đếm không thể đối chiếu trực tiếp. entries là số mục vật lý trong kho, có thể còn mục hết hạn chưa được truy cập/dọn.
- Để kiểm tra result cache: hỏi lặp câu đếm nhân viên trong dưới 60 giây, cùng quyền/phạm vi và source revision hợp lệ. result.hits tăng; nếu bypasses tăng thì yêu cầu không đủ điều kiện cache. Câu nội quy không làm tăng result.hits vì chưa có cache câu trả lời RAG.

Muốn giảm mạnh thời gian của câu nội quy lặp lại cần thiết kế thêm cache retrieval/câu trả lời có khóa quyền và phiên bản corpus, cùng quy tắc vô hiệu hóa khi sửa tài liệu. Bản sửa này cung cấp bằng chứng và chẩn đoán chính xác, chưa triển khai lớp cache mới đó.
