# Khôi phục RAG nội quy/quy chế trên VPS — 15/10/2026

## Nguyên nhân xác nhận bằng runtime

Hai thiết bị có tên gần giống nhau nhưng là hai máy khác nhau:
- PC hiện tại: nguyenduy, Tailscale 100.85.173.52; alias hrms_knowledge_active trỏ tới hrms_knowledge_bgem3_20261012T054201_5cfefe2a, chứa 112 đoạn.
- VPS: NGUYENDUY, Tailscale 100.86.22.53; trước sửa không có alias nào. GET /collections/hrms_knowledge_active trả 404. Chỉ có hrms_knowledge_bgem3_v1 với 26 đoạn pháp luật cũ, thiếu embeddingDigest.
- Ollama: VuThanhHuyen, 100.111.179.99; có qwen2.5:7b và bge-m3:latest. Model bge-m3 digest khớp bản dữ liệu đã xuất bản.

Do đó thông báo Unavailable trong ảnh không chứng minh Ollama bị hỏng: service trả Unavailable ngay khi không tìm được collection/alias tri thức.

## Đã áp dụng trực tiếp trên Qdrant VPS

Người dùng xác nhận dùng cả phần pháp luật và bộ nội quy/quy chế demo cho toàn công ty. Phạm vi companyId=1, các ACL và nhãn demo hiện có được giữ nguyên; không biến nội quy một công ty thành GLOBAL.

Đối chiếu bộ DB_Doc: 123 điều khoản, 112 đủ điều kiện, 11 vẫn bị loại. Kiểm tra manifest, source IDs, payload đầy đủ, ACL, content/metadata hashes, vector 1024 chiều, descriptor bge-m3 và model digest.

Chuyển nguyên bộ 112 điểm đã xác minh từ PC sang collection mới:
hrms_knowledge_bgem3_restore_20261015T044522_be746279

Sau khi kiểm tra lại dữ liệu đích và chạy embedding/retrieval thật, tạo alias:
hrms_knowledge_active -> hrms_knowledge_bgem3_restore_20261015T044522_be746279

Không sửa/xóa collection cũ. hrms_vectors giữ 975 điểm; hrms_vectors_v2 giữ 297 điểm; hrms_knowledge_bgem3_v1 giữ 26 điểm. Không thay Oracle, TB_CONFIG, quyền người dùng hoặc các đơn nghiệp vụ trong lần khôi phục này. URL backend vẫn giữ http://100.86.22.53:6333.

## Kiểm thử runtime sau khôi phục

Dùng chính QdrantService và OllamaService của backend với HTTP thật, bge-m3 trên 100.111.179.99 và alias Qdrant VPS:
- Cách xử lý vi phạm kỷ luật và quy định về hành xử trong môi trường làm việc: Success, 10 dẫn chứng; CT-08, PL-06, CT-10, FAQ-01.
- Nội quy lao động và quy tắc ứng xử trong công ty: Success, 2 dẫn chứng; PL-06, CT-10.
- Quy chế nghỉ phép, đổi ca và nghỉ lễ: Success, 10 dẫn chứng; CT-04, BM-02, CT-01, PL-01.
- Quy định chấm công và quy trình sửa công: Success, 8 dẫn chứng; BM-01, SOP-01, CT-02, FAQ-01.
- Actor công ty 2 không nhận dẫn chứng công ty 1: PASS.
- Explicit deny POLICY_LOOKUP: Forbidden, PASS.

GET https://tryhardagain.com/api/api/ai/status sau khôi phục: HTTP 200, connected=true, llmAvailable=true, queryReady=true.

Giới hạn: kiểm thử live retrieval dùng security context công ty 1 được truyền vào fixture, không thay thế nghiệm thu JWT/chat Web bằng tài khoản thật. Không chạy generation bằng qwen2.5:7b trong đợt kiểm tra này; /api/ai/status chỉ xác nhận probe Ollama sẵn sàng. Người dùng cần gửi lại câu hỏi trên Web để nghiệm thu toàn luồng.

## Bằng chứng

Trong artifacts/knowledge-vps-restore-20261015:
- restore-receipt.json: trạng thái PUBLISHED, ID bộ dữ liệu, descriptor, số điểm trước/sau.
- verified-source-points.json: bản chuyển đã xác minh, giữ nội dung/vector/metadata gốc; có SHA256 trong receipt.
- live-retrieval.log: kết quả service RAG thật và kiểm tra phân quyền.
- restore_verified_corpus.py: script đã thực hiện. Script yêu cầu alias đích chưa tồn tại; không chạy lại để ghi đè alias đang phục vụ.

Không cần đổi QdrantUrl sang IP PC hoặc build lại Web/PC/Mobile cho lần khôi phục dữ liệu này. Vẫn dùng DLL sửa cấu hình đã xuất trong artifacts/ai-config-hotfix-20261015 nếu chưa triển khai bản đó.