-- ============================================================================
-- B8: Bản dịch giao diện Desktop cho đợt tái cấu trúc tính lương (13/12/2026)
-- Phạm vi: B1 (FrmPayrollRunResult), B2 (FrmBangLuong, FrmPayrollPendingEmployees,
--          FrmPayrollReasonDialog), B3 (FrmPayrollPublication),
--          B4 (FrmPayrollWorkflow), B5 (FrmPayrollProfileGeneration),
--          B6 (FrmPayrollDataEditor).
-- Cách dùng: Chạy lặp lại nhiều lần an toàn (MERGE theo PK TB_TRANSLATIONS).
-- Lưu ý: TranslationManager.cs đọc TABLE_NAME = 'UI_LABEL', nhóm theo COLUMN_NAME
--        (chuỗi tiếng Việt gốc) và so sánh LANGUAGE_CODE theo 'EN', 'JA', 'ZH', 'KO'.
--        Script tự phát hiện mã ngôn ngữ đang có trong TB_LANGUAGES ('zh' hoặc 'zh-CN').
-- ============================================================================
SET DEFINE OFF;
WHENEVER SQLERROR EXIT SQL.SQLCODE ROLLBACK;

DECLARE
    v_lang_en VARCHAR2(5);
    v_lang_ja VARCHAR2(5);
    v_lang_ko VARCHAR2(5);
    v_lang_zh VARCHAR2(5);

    FUNCTION resolve_lang(p_primary VARCHAR2, p_fallback VARCHAR2) RETURN VARCHAR2 IS
        v_code VARCHAR2(5);
    BEGIN
        SELECT MIN(CODE) INTO v_code FROM TB_LANGUAGES WHERE UPPER(CODE) = UPPER(p_primary);
        IF v_code IS NOT NULL THEN RETURN v_code; END IF;
        IF p_fallback IS NOT NULL THEN
            SELECT MIN(CODE) INTO v_code FROM TB_LANGUAGES WHERE UPPER(CODE) = UPPER(p_fallback);
            IF v_code IS NOT NULL THEN RETURN v_code; END IF;
        END IF;
        RETURN p_primary;
    END;

    PROCEDURE upsert_one(p_rec_id VARCHAR2, p_vi NVARCHAR2, p_lang VARCHAR2, p_val NVARCHAR2) IS
    BEGIN
        MERGE INTO TB_TRANSLATIONS t
        USING (
            SELECT 'UI_LABEL' AS TABLE_NAME,
                   p_rec_id   AS RECORD_ID,
                   p_vi       AS COLUMN_NAME,
                   p_lang     AS LANGUAGE_CODE,
                   p_val      AS VALUE
            FROM DUAL
        ) s
        ON (    t.TABLE_NAME    = s.TABLE_NAME
            AND t.RECORD_ID     = s.RECORD_ID
            AND t.COLUMN_NAME   = s.COLUMN_NAME
            AND t.LANGUAGE_CODE = s.LANGUAGE_CODE)
        WHEN MATCHED THEN
            UPDATE SET t.VALUE = s.VALUE, t.DESCRIPTION = 'Payroll refactor UI 2026-12-13'
        WHEN NOT MATCHED THEN
            INSERT (TABLE_NAME, RECORD_ID, COLUMN_NAME, LANGUAGE_CODE, VALUE, DESCRIPTION)
            VALUES (s.TABLE_NAME, s.RECORD_ID, s.COLUMN_NAME, s.LANGUAGE_CODE, s.VALUE, 'Payroll refactor UI 2026-12-13');
    END;

    PROCEDURE add_label(
        p_rec_id VARCHAR2,
        p_vi NVARCHAR2,
        p_en NVARCHAR2,
        p_ja NVARCHAR2,
        p_ko NVARCHAR2,
        p_zh NVARCHAR2
    ) IS
    BEGIN
        upsert_one(p_rec_id, p_vi, v_lang_en, p_en);
        upsert_one(p_rec_id, p_vi, v_lang_ja, p_ja);
        upsert_one(p_rec_id, p_vi, v_lang_ko, p_ko);
        upsert_one(p_rec_id, p_vi, v_lang_zh, p_zh);
    END;
BEGIN
    v_lang_en := resolve_lang('en', NULL);
    v_lang_ja := resolve_lang('ja', NULL);
    v_lang_ko := resolve_lang('ko', NULL);
    v_lang_zh := resolve_lang('zh', 'zh-CN');

    -- ---- B1: FrmPayrollRunResult ----
    add_label('PR20261213_001', N'Kết quả tính lương', N'Payroll Calculation Result', N'給与計算結果', N'급여 계산 결과', N'工资计算结果');
    add_label('PR20261213_002', N'Đã tính', N'Calculated', N'計算済み', N'계산됨', N'已计算');
    add_label('PR20261213_003', N'Bỏ qua', N'Skipped', N'スキップ', N'건너뜀', N'已跳过');
    add_label('PR20261213_004', N'Cảnh báo', N'Warnings', N'警告', N'경고', N'警告');
    add_label('PR20261213_005', N'Lần tính', N'Run', N'計算回', N'실행 번호', N'计算批次');
    add_label('PR20261213_006', N'Tính bổ sung các NV đã chọn', N'Recalculate Selected Employees', N'選択従業員を追加計算', N'선택 직원 추가 계산', N'补充计算所选员工');
    add_label('PR20261213_007', N'Tính bổ sung', N'Supplementary Calculation', N'追加計算', N'추가 계산', N'补充计算');
    add_label('PR20261213_008', N'Chặn cả kỳ', N'Period Blocker', N'期間ブロック', N'기간 차단', N'期间阻塞');
    add_label('PR20261213_009', N'Mở Công ty', N'Open Company', N'会社設定を開く', N'회사 설정 열기', N'打开公司设置');
    add_label('PR20261213_010', N'Mở Ứng lương', N'Open Salary Advances', N'給与前払いを開く', N'급여 가불 열기', N'打开预支工资');
    add_label('PR20261213_011', N'DANH SÁCH BỎ QUA:', N'SKIPPED EMPLOYEES:', N'スキップ一覧：', N'건너뛴 직원 목록:', N'已跳过员工列表：');
    add_label('PR20261213_012', N'CẢNH BÁO:', N'WARNINGS:', N'警告一覧：', N'경고 목록:', N'警告列表：');
    add_label('PR20261213_013', N'Vui lòng chọn ít nhất một nhân viên trên tab Bỏ qua để tính bổ sung.', N'Please select at least one employee on the Skipped tab for supplementary calculation.', N'追加計算するには「スキップ」タブで1名以上選択してください。', N'추가 계산을 위해 건너뜀 탭에서 직원을 1명 이상 선택하세요.', N'请在“已跳过”标签页中至少选择一名员工进行补充计算。');

    -- ---- B2: FrmBangLuong & FrmPayrollPendingEmployees & FrmPayrollReasonDialog ----
    add_label('PR20261213_014', N'Nhân viên chưa tính', N'Pending Employees', N'未計算従業員', N'미계산 직원', N'未计算员工');
    add_label('PR20261213_015', N'Nhân viên chưa tính lương', N'Pending Payroll Employees', N'給与未計算の従業員', N'급여 미계산 직원', N'未计算工资员工');
    add_label('PR20261213_016', N'Hủy tính lương', N'Cancel Calculation', N'計算を中止', N'계산 취소', N'取消计算');
    add_label('PR20261213_017', N'Đang hủy tính lương...', N'Cancelling payroll calculation...', N'給与計算を中止しています...', N'급여 계산을 취소하는 중...', N'正在取消工资计算...');
    add_label('PR20261213_018', N'Đang chuẩn bị tính lương...', N'Preparing payroll calculation...', N'給与計算を準備しています...', N'급여 계산을 준비하는 중...', N'正在准备计算工资...');
    add_label('PR20261213_019', N'Đang chuẩn bị tính bổ sung...', N'Preparing supplementary calculation...', N'追加計算を準備しています...', N'추가 계산을 준비하는 중...', N'正在准备补充计算...');
    add_label('PR20261213_020', N'Đã hủy', N'Cancelled', N'中止済み', N'취소됨', N'已取消');
    add_label('PR20261213_021', N'Chưa tính', N'Pending', N'未計算', N'미계산', N'未计算');
    add_label('PR20261213_022', N'Đã loại trừ', N'Excluded', N'除外済み', N'제외됨', N'已排除');
    add_label('PR20261213_023', N'Sinh hồ sơ cho NV đã chọn', N'Generate Profiles for Selected', N'選択従業員のプロフィールを生成', N'선택 직원 프로필 생성', N'为所选员工生成档案');
    add_label('PR20261213_024', N'Không trả lương kỳ này', N'Do Not Pay This Period', N'今期支給対象外', N'이번 기간 미지급', N'本期不发薪');
    add_label('PR20261213_025', N'Thu hồi loại trừ', N'Revoke Exclusion', N'除外を取り消す', N'제외 철회', N'撤销排除');
    add_label('PR20261213_026', N'Xác nhận loại trừ', N'Confirm Exclusion', N'除外を確定', N'제외 확인', N'确认排除');
    add_label('PR20261213_027', N'Xác nhận thu hồi', N'Confirm Revocation', N'取消を確定', N'철회 확인', N'确认撤销');
    add_label('PR20261213_028', N'Lý do lần tính gần nhất', N'Latest Calculation Issue', N'前回計算時の理由', N'최근 계산 사유', N'最近一次计算原因');
    add_label('PR20261213_029', N'Lần tính lúc', N'Last Calculated At', N'最終計算日時', N'최근 계산 시각', N'最近计算时间');
    add_label('PR20261213_030', N'Lý do không trả lương kỳ này', N'Exclusion Reason', N'支給対象外の理由', N'미지급 사유', N'本期不发薪原因');
    add_label('PR20261213_031', N'Người đánh dấu', N'Marked By', N'設定者', N'등록자', N'标记人');
    add_label('PR20261213_032', N'Thời điểm', N'Timestamp', N'日時', N'일시', N'时间');
    add_label('PR20261213_033', N'Chưa từng tính trong kỳ.', N'Not yet calculated in this period.', N'この期間では未計算です。', N'해당 기간에 아직 계산되지 않았습니다.', N'本期尚未计算。');
    add_label('PR20261213_034', N'Kỳ đã công bố và khóa bất biến', N'Period published and permanently locked', N'公開済み・変更不可ロック中', N'공개 완료 및 영구 잠금', N'本期已发布并永久锁定');
    add_label('PR20261213_035', N'Cần chạy migration V1_50 (TB_PAYROLL_RUN_ISSUE / TB_PAYROLL_EXCLUSION) để sử dụng chức năng Không trả lương kỳ này và xem đầy đủ lý do lần tính trước.', N'Migration V1_50 (TB_PAYROLL_RUN_ISSUE / TB_PAYROLL_EXCLUSION) is required to use Do Not Pay This Period and view detailed issue history.', N'「今期支給対象外」および詳細理由の表示にはマイグレーション V1_50（TB_PAYROLL_RUN_ISSUE / TB_PAYROLL_EXCLUSION）の適用が必要です。', N'이번 기간 미지급 기능과 이전 계산 사유를 보려면 V1_50 마이그레이션(TB_PAYROLL_RUN_ISSUE / TB_PAYROLL_EXCLUSION)이 필요합니다.', N'需要运行迁移 V1_50（TB_PAYROLL_RUN_ISSUE / TB_PAYROLL_EXCLUSION）才能使用“本期不发薪”及查看详细原因。');
    add_label('PR20261213_036', N'Nhập lý do rõ ràng để lưu lịch sử đối chiếu...', N'Enter a clear reason for audit history...', N'監査履歴のため明確な理由を入力してください...', N'감사 이력을 위해 명확한 사유를 입력하세요...', N'请输入清晰原因以便留存审计记录...');
    add_label('PR20261213_037', N'Thiếu lý do', N'Missing Reason', N'理由未入力', N'사유 누락', N'缺少原因');
    add_label('PR20261213_038', N'ký tự (hợp lệ)', N'characters (valid)', N'文字（有効）', N'자 (유효)', N'字符（有效）');
    add_label('PR20261213_039', N'ký tự tối thiểu', N'minimum characters', N'文字以上必要', N'최소 글자 수', N'最少字符');
    add_label('PR20261213_040', N'Hoàn tất', N'Completed', N'完了', N'완료', N'完成');
    add_label('PR20261213_041', N'Mở danh sách nhân viên có hợp đồng nhưng chưa có phiếu lương để tính bổ sung hoặc loại trừ.', N'Open the list of contracted employees without payslips to run supplementary calculation or exclude them.', N'契約済みで明細未作成の従業員一覧を開き、追加計算または除外を行います。', N'계약이 있으나 급여명세서가 없는 직원 목록을 열어 추가 계산 또는 제외 처리합니다.', N'打开在合同期内但尚无工资单的员工列表以进行补充计算或排除。');

    -- ---- B3: FrmPayrollPublication ----
    add_label('PR20261213_042', N'Mở danh sách nhân viên chưa tính', N'Open Pending Employees List', N'未計算従業員一覧を開く', N'미계산 직원 목록 열기', N'打开未计算员工列表');
    add_label('PR20261213_043', N'Đánh dấu không trả lương kỳ này', N'Mark Do Not Pay This Period', N'今期支給対象外に設定', N'이번 기간 미지급 표시', N'标记为本期不发薪');
    add_label('PR20261213_044', N'Nhân viên chưa tính (chặn công bố)', N'Pending Employees (Blocking Publication)', N'未計算従業員（公開ブロック）', N'미계산 직원 (공개 차단)', N'未计算员工（阻止发布）');
    add_label('PR20261213_045', N'Lý do', N'Reason', N'理由', N'사유', N'原因');
    add_label('PR20261213_046', N'Cần chạy migration V1_50 để đánh dấu Không trả lương kỳ này.', N'Migration V1_50 is required to mark employees as Do Not Pay This Period.', N'「今期支給対象外」を設定するにはマイグレーション V1_50 が必要です。', N'이번 기간 미지급 표시를 하려면 V1_50 마이그레이션이 필요합니다.', N'需要运行迁移 V1_50 才能标记“本期不发薪”。');
    add_label('PR20261213_047', N'Chọn ít nhất một dòng có mã SKIPPED_EMPLOYEES để đánh dấu không trả lương kỳ này.', N'Select at least one SKIPPED_EMPLOYEES row to mark as Do Not Pay This Period.', N'今期支給対象外にするには SKIPPED_EMPLOYEES の行を1件以上選択してください。', N'이번 기간 미지급으로 표시할 SKIPPED_EMPLOYEES 행을 1개 이상 선택하세요.', N'请至少选择一条 SKIPPED_EMPLOYEES 记录以标记为本期不发薪。');
    add_label('PR20261213_048', N'Đánh dấu chọn các dòng SKIPPED_EMPLOYEES để loại trừ có lý do, hoặc bấm ''Mở danh sách nhân viên chưa tính'' để xem đầy đủ.', N'Check SKIPPED_EMPLOYEES rows to exclude with a reason, or click Open Pending Employees List to see all.', N'SKIPPED_EMPLOYEES の行を選択して理由付きで除外するか、「未計算従業員一覧を開く」で全件確認してください。', N'SKIPPED_EMPLOYEES 행을 선택해 사유와 함께 제외하거나 ''미계산 직원 목록 열기''에서 전체를 확인하세요.', N'勾选 SKIPPED_EMPLOYEES 行以填写原因排除，或点击“打开未计算员工列表”查看全部。');

    -- ---- B4: FrmPayrollWorkflow ----
    add_label('PR20261213_049', N'Chặn kỳ', N'Period Blockers', N'期間ブロック', N'기간 차단', N'阻塞期间');
    add_label('PR20261213_050', N'Sẽ bỏ qua', N'Will Skip', N'スキップ予定', N'건너뛸 예정', N'将跳过');
    add_label('PR20261213_051', N'Đủ điều kiện', N'Eligible', N'計算可能', N'계산 가능', N'符合条件');
    add_label('PR20261213_052', N'Tất cả mức độ', N'All Severities', N'すべての重要度', N'모든 수준', N'全部级别');
    add_label('PR20261213_053', N'Tìm theo mã, tên NV, lý do...', N'Search by code, employee name, reason...', N'コード・氏名・理由で検索...', N'코드, 직원명, 사유 검색...', N'按代码、姓名、原因搜索...');
    add_label('PR20261213_054', N'Mã vấn đề', N'Issue Code', N'問題コード', N'이슈 코드', N'问题代码');
    add_label('PR20261213_055', N'Mức độ', N'Severity', N'重要度', N'수준', N'级别');
    add_label('PR20261213_056', N'Số mục', N'Count', N'件数', N'건수', N'数量');
    add_label('PR20261213_057', N'Kiểm tra lại cả kỳ', N'Re-check Entire Period', N'期間全体を再確認', N'전체 기간 재검사', N'重新检查整个期间');
    add_label('PR20261213_058', N'Sinh hồ sơ theo hợp đồng', N'Generate Profiles from Contracts', N'契約からプロフィール生成', N'계약 기준 프로필 생성', N'按合同生成档案');
    add_label('PR20261213_059', N'Sinh hồ sơ', N'Generate Profiles', N'プロフィール生成', N'프로필 생성', N'生成档案');
    add_label('PR20261213_060', N'Công ty (Vùng lương)', N'Company (Wage Region)', N'会社（地域賃金区分）', N'회사 (임금 지역)', N'公司（工资地区）');
    add_label('PR20261213_061', N'CHUNG', N'GENERAL', N'全般', N'일반', N'通用');

    -- ---- B5: FrmPayrollProfileGeneration ----
    add_label('PR20261213_062', N'Sẽ tạo', N'To Create', N'作成予定', N'생성 예정', N'将创建');
    add_label('PR20261213_063', N'Không tạo được', N'Cannot Create', N'作成不可', N'생성 불가', N'无法创建');
    add_label('PR20261213_064', N'Tạo hồ sơ', N'Create Profiles', N'プロフィールを作成', N'프로필 생성', N'创建档案');
    add_label('PR20261213_065', N'Mở Công ty (khai báo vùng lương)', N'Open Company (Set Wage Region)', N'会社設定を開く（地域区分）', N'회사 설정 열기 (임금 지역)', N'打开公司（设置工资地区）');
    add_label('PR20261213_066', N'Đang kiểm tra danh sách hồ sơ cần tạo...', N'Inspecting profiles to generate...', N'生成対象のプロフィールを確認中...', N'생성할 프로필 목록 확인 중...', N'正在检查待生成的档案列表...');
    add_label('PR20261213_067', N'Mặc định khi sinh: Đoàn viên = Không, Ủy quyền quyết toán = Không, Người phụ thuộc = 0, MST lấy từ CCCD; người lao động tự khai để thay thế.', N'Defaults: Union Member = No, Tax Finalization Proxy = No, Dependents = 0, Tax Code from Citizen ID; employees may self-declare to replace.', N'既定値：組合員＝いいえ、年末調整委任＝いいえ、扶養家族＝0、納税者番号＝ID番号から取得。従業員の自己申告で上書き可能です。', N'기본값: 노조원=아니오, 연말정산 위임=아니오, 부양가족=0, 납세번호=신분증 번호 기준. 직원이 직접 신고하여 대체할 수 있습니다.', N'默认值：工会会员=否，汇算清缴授权=否，抚养人数=0，税号取自身份证号；员工可自行申报替换。');
    add_label('PR20261213_068', N'Bảo hiểm', N'Insurance', N'保険', N'보험', N'社保');
    add_label('PR20261213_069', N'Công đoàn', N'Union', N'労働組合', N'노조', N'工会');
    add_label('PR20261213_070', N'Thuế TNCN', N'Personal Income Tax', N'個人所得税', N'개인소득세', N'个人所得税');
    add_label('PR20261213_071', N'Tổng sẽ tạo', N'Total to Create', N'作成予定合計', N'생성 예정 합계', N'预计创建总数');
    add_label('PR20261213_072', N'Loại hồ sơ', N'Profile Type', N'プロフィール種別', N'프로필 유형', N'档案类型');
    add_label('PR20261213_073', N'Số HĐ', N'Contract No.', N'契約番号', N'계약번호', N'合同编号');
    add_label('PR20261213_074', N'Hiệu lực từ', N'Effective From', N'適用開始日', N'적용 시작일', N'生效日期');
    add_label('PR20261213_075', N'Giá trị sẽ tạo', N'Values to Create', N'作成される内容', N'생성될 값', N'将创建的内容');
    add_label('PR20261213_076', N'Lý do không tạo được', N'Rejection Reason', N'作成不可の理由', N'생성 불가 사유', N'无法创建原因');
    add_label('PR20261213_077', N'Hồ sơ bảo hiểm', N'Insurance Profile', N'保険プロフィール', N'보험 프로필', N'社保档案');
    add_label('PR20261213_078', N'Hồ sơ công đoàn', N'Union Profile', N'労働組合プロフィール', N'노조 프로필', N'工会档案');
    add_label('PR20261213_079', N'Hồ sơ thuế TNCN', N'Tax Profile', N'税務プロフィール', N'세무 프로필', N'税务档案');
    add_label('PR20261213_080', N'Xác nhận sinh hồ sơ', N'Confirm Profile Generation', N'プロフィール生成の確認', N'프로필 생성 확인', N'确认生成档案');
    add_label('PR20261213_081', N'Kết quả sinh hồ sơ', N'Profile Generation Result', N'プロフィール生成結果', N'프로필 생성 결과', N'档案生成结果');
    add_label('PR20261213_082', N'Đã tạo mới', N'Created', N'新規作成', N'신규 생성', N'已新建');
    add_label('PR20261213_083', N'hồ sơ', N'profiles', N'件', N'건', N'份档案');
    add_label('PR20261213_084', N'Đã bỏ qua (đã tồn tại trước đó)', N'Skipped (already existed)', N'スキップ（既存あり）', N'건너뜀(이미 존재)', N'已跳过（此前已存在）');
    add_label('PR20261213_085', N'Không tạo được (giữ nguyên)', N'Cannot create (unchanged)', N'作成不可（変更なし）', N'생성 불가(유지)', N'无法创建（保持不变）');

    -- ---- B6: FrmPayrollDataEditor ----
    add_label('PR20261213_086', N'Nguồn', N'Source', N'作成元', N'출처', N'来源');
    add_label('PR20261213_087', N'Ghi chú nguồn', N'Source Note', N'作成元メモ', N'출처 비고', N'来源备注');
    add_label('PR20261213_088', N'Tự sinh theo HĐ', N'Generated from Contract', N'契約から自動生成', N'계약 기준 자동 생성', N'按合同自动生成');
    add_label('PR20261213_089', N'Nhân sự xác nhận', N'Confirmed by HR', N'人事確認済み', N'인사팀 확인됨', N'人事已确认');
    add_label('PR20261213_090', N'Chưa rõ', N'Unspecified', N'未指定', N'미지정', N'未指定');
    add_label('PR20261213_091', N'Xác nhận hồ sơ tự sinh', N'Confirm Generated Profiles', N'自動生成プロフィールを確認', N'자동 생성 프로필 확인', N'确认自动生成的档案');
    add_label('PR20261213_092', N'Không có hồ sơ nào được cập nhật (chỉ hồ sơ có nguồn Tự sinh theo HĐ mới cần xác nhận).', N'No profiles were updated (only profiles generated from contracts require confirmation).', N'更新されたプロフィールはありません（契約から自動生成されたプロフィールのみ確認対象です）。', N'업데이트된 프로필이 없습니다 (계약 기준 자동 생성된 프로필만 확인 대상입니다).', N'没有档案被更新（仅按合同自动生成的档案需要确认）。');

    COMMIT;
END;
/

