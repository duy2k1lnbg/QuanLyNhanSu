<#
.SYNOPSIS
  Tạo lại schema kiểm thử HR_TEST bằng bản sao của schema HR (Oracle Data Pump), để chạy test ghi dữ liệu
  mà không đụng vào dữ liệu thật.

.DESCRIPTION
  Dành cho DBA / người quản trị máy chạy Oracle, chạy bằng SYSDBA (mặc định '/ as sysdba' – xác thực hệ điều hành).
  Các bước:
    0. Kiểm tra: đang là SYSDBA, có schema nguồn, có DATA_PUMP_DIR, schema đích chưa tồn tại (hoặc có -DropExisting),
       không còn phiên nào đăng nhập schema đích.
    1. (Nếu -DropExisting) DROP USER <đích> CASCADE; tạo user mới với mật khẩu ngẫu nhiên.
    2. Export schema nguồn ở cùng một SCN (nhất quán) ra DATA_PUMP_DIR.
    3. Import với REMAP_SCHEMA nguồn → đích; giữ bảng, dữ liệu, sequence, procedure, trigger, view;
       bỏ user, grant, thống kê, db link.
    4. Biên dịch lại; VÔ HIỆU HÓA trigger nào còn tham chiếu schema nguồn (bảo vệ dữ liệu thật); báo cáo đối tượng lỗi
       và mã nguồn còn ghi cứng tên schema nguồn.
    5. Xóa file dump (trừ khi -KeepDump).
  Mật khẩu schema đích lưu mã hóa DPAPI (chỉ tài khoản Windows đang chạy giải mã được) tại
  artifacts\test-schema\<ĐÍCH>-password.dpapi; Run-PayrollRefactorOnTestSchema.ps1 tự đọc file này.

  LƯU Ý DỮ LIỆU: bản sao chứa toàn bộ dữ liệu của HR (hồ sơ nhân viên, lương, tài khoản ứng dụng) trong cùng database.
  Dùng -MetadataOnly nếu chỉ cần cấu trúc (khi đó test tích hợp không có dữ liệu để chạy).
  Dung lượng: cần chỗ trống trong tablespace cỡ dung lượng HR (dump HR gần nhất ~1 GB) và DATA_PUMP_DIR tương đương.

.EXAMPLE
  # Xem trước câu lệnh sẽ chạy (không cần kết nối, mật khẩu bị che):
  powershell -ExecutionPolicy Bypass -File database\test-schema\New-HrTestSchema.ps1 -PrintSqlOnly
  # Tạo mới (lần đầu):
  powershell -ExecutionPolicy Bypass -File database\test-schema\New-HrTestSchema.ps1
  # Xóa HR_TEST cũ rồi tạo lại:
  powershell -ExecutionPolicy Bypass -File database\test-schema\New-HrTestSchema.ps1 -DropExisting
#>
[CmdletBinding()]
param(
    [string]$TargetSchema = 'HR_TEST',
    [string]$SourceSchema = 'HR',
    [switch]$DropExisting,
    # Xác nhận xóa không cần gõ (dùng khi chạy tự động): phải bằng đúng tên schema đích.
    [string]$ConfirmDrop,
    [switch]$MetadataOnly,
    [switch]$KeepDump,
    [switch]$PrintSqlOnly,
    [string]$Tablespace = 'USERS',
    [string]$Quota = 'UNLIMITED',
    [string]$SysdbaLogon = '/ as sysdba',
    [string]$SqlPlus = 'D:\Oracle\bin\sqlplus.exe'
)

$ErrorActionPreference = 'Stop'

# ---------------------------------------------------------------- Kiểm tra tham số (trước khi tạo bất kỳ file nào)
$TargetSchema = $TargetSchema.Trim().ToUpperInvariant()
$SourceSchema = $SourceSchema.Trim().ToUpperInvariant()
$Tablespace = $Tablespace.Trim().ToUpperInvariant()
$Quota = $Quota.Trim().ToUpperInvariant()
$name = '^[A-Z][A-Z0-9_]{0,29}$'
foreach ($v in @($TargetSchema, $SourceSchema, $Tablespace)) { if ($v -notmatch $name) { throw "Tên không hợp lệ: '$v'" } }
if ($TargetSchema -notmatch '^HR_TEST[A-Z0-9_]*$') { throw "Từ chối: schema đích phải bắt đầu bằng HR_TEST (đang là $TargetSchema)." }
if ($TargetSchema -eq $SourceSchema) { throw 'Từ chối: schema đích trùng schema nguồn.' }
if ($Quota -notmatch '^(UNLIMITED|\d+[KMGT])$') { throw "Quota không hợp lệ: '$Quota' (ví dụ UNLIMITED, 4G)" }

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$digits = $stamp.Replace('-', '')
$outDir = Join-Path $repo "artifacts\test-schema\$stamp"
$secretDir = Join-Path $repo 'artifacts\test-schema'
$secretPath = Join-Path $secretDir "$TargetSchema-password.dpapi"
$dumpFile = "${TargetSchema}_FROM_${SourceSchema}_$digits.dmp"
$expLog = "${TargetSchema}_FROM_${SourceSchema}_${digits}_exp.log"
$impLog = "${TargetSchema}_FROM_${SourceSchema}_${digits}_imp.log"

# Mật khẩu ngẫu nhiên: chỉ chữ và số, bắt đầu bằng chữ, 28 ký tự (giới hạn Oracle 30 byte).
$password = 'Ht' + [Guid]::NewGuid().ToString('N').Substring(0, 24) + 'x9'

$sql = @'
PROMPT HRMS New-HrTestSchema
WHENEVER SQLERROR EXIT SQL.SQLCODE
WHENEVER OSERROR EXIT 9
SET SERVEROUTPUT ON SIZE UNLIMITED
SET ECHO OFF FEEDBACK ON LINESIZE 250 PAGESIZE 500 TRIMSPOOL ON
COLUMN OBJECT_NAME FORMAT A40
COLUMN NAME FORMAT A40
COLUMN REFERENCED_NAME FORMAT A40

PROMPT === 0. Kiem tra truoc
DECLARE
  n NUMBER;
BEGIN
  IF SYS_CONTEXT('USERENV','ISDBA') <> 'TRUE' THEN RAISE_APPLICATION_ERROR(-20900, 'Can chay bang SYSDBA.'); END IF;
  SELECT COUNT(*) INTO n FROM DBA_USERS WHERE USERNAME = '__SOURCE__';
  IF n <> 1 THEN RAISE_APPLICATION_ERROR(-20901, 'Khong co schema nguon __SOURCE__.'); END IF;
  SELECT COUNT(*) INTO n FROM DBA_DIRECTORIES WHERE DIRECTORY_NAME = 'DATA_PUMP_DIR';
  IF n <> 1 THEN RAISE_APPLICATION_ERROR(-20902, 'Thieu directory DATA_PUMP_DIR.'); END IF;
  SELECT COUNT(*) INTO n FROM DBA_TABLESPACES WHERE TABLESPACE_NAME = '__TS__';
  IF n <> 1 THEN RAISE_APPLICATION_ERROR(-20905, 'Khong co tablespace __TS__.'); END IF;
  SELECT COUNT(*) INTO n FROM DBA_USERS WHERE USERNAME = '__TARGET__';
  IF n > 0 AND '__DROP__' <> 'Y' THEN
    RAISE_APPLICATION_ERROR(-20903, 'Schema __TARGET__ da ton tai. Chay lai voi -DropExisting de xoa va tao lai.');
  END IF;
  SELECT COUNT(*) INTO n FROM V$SESSION WHERE USERNAME = '__TARGET__';
  IF n > 0 THEN RAISE_APPLICATION_ERROR(-20904, 'Con ' || n || ' phien dang dang nhap __TARGET__; dong cac phien do truoc.'); END IF;
  SELECT COUNT(*) INTO n FROM DBA_DATAPUMP_JOBS WHERE JOB_NAME LIKE 'HRTEST\_%' ESCAPE '\' AND STATE <> 'NOT RUNNING';
  IF n > 0 THEN RAISE_APPLICATION_ERROR(-20906, 'Dang co job Data Pump HRTEST_* chay; doi job do xong.'); END IF;
END;
/
SELECT 'DPDIR=' || DIRECTORY_PATH AS X FROM DBA_DIRECTORIES WHERE DIRECTORY_NAME = 'DATA_PUMP_DIR';

PROMPT === 1. Tao lai user __TARGET__
DECLARE
  n NUMBER;
BEGIN
  SELECT COUNT(*) INTO n FROM DBA_USERS WHERE USERNAME = '__TARGET__';
  IF n > 0 THEN
    -- Kiểm tra lại ngay tại đây (không phụ thuộc WHENEVER SQLERROR ở trên).
    IF '__DROP__' <> 'Y' THEN RAISE_APPLICATION_ERROR(-20903, 'Schema __TARGET__ da ton tai; khong xoa khi chua co -DropExisting.'); END IF;
    EXECUTE IMMEDIATE 'DROP USER __TARGET__ CASCADE';
    DBMS_OUTPUT.PUT_LINE('DROPPED=__TARGET__');
  END IF;
  EXECUTE IMMEDIATE 'CREATE USER __TARGET__ IDENTIFIED BY "__PASSWORD__" DEFAULT TABLESPACE __TS__ QUOTA __QUOTA__ ON __TS__';
  EXECUTE IMMEDIATE 'GRANT CREATE SESSION, CREATE TABLE, CREATE VIEW, CREATE SEQUENCE, CREATE PROCEDURE, CREATE TRIGGER, CREATE TYPE, CREATE SYNONYM TO __TARGET__';
  DBMS_OUTPUT.PUT_LINE('CREATED=__TARGET__');
END;
/

PROMPT === 2. Export __SOURCE__ (cung mot SCN)
DECLARE
  h NUMBER;
  state VARCHAR2(30);
BEGIN
  h := DBMS_DATAPUMP.OPEN('EXPORT', 'SCHEMA', job_name => 'HRTEST_EXP___DIGITS__');
  DBMS_DATAPUMP.ADD_FILE(h, '__DUMP__', 'DATA_PUMP_DIR', reusefile => 1);
  DBMS_DATAPUMP.ADD_FILE(h, '__EXPLOG__', 'DATA_PUMP_DIR', filetype => DBMS_DATAPUMP.KU$_FILE_TYPE_LOG_FILE);
  DBMS_DATAPUMP.METADATA_FILTER(h, 'SCHEMA_EXPR', '= ''__SOURCE__''');
  DBMS_DATAPUMP.SET_PARAMETER(h, 'FLASHBACK_SCN', DBMS_FLASHBACK.GET_SYSTEM_CHANGE_NUMBER);
  DBMS_DATAPUMP.START_JOB(h);
  DBMS_DATAPUMP.WAIT_FOR_JOB(h, state);
  DBMS_OUTPUT.PUT_LINE('EXPORT_STATE=' || state);
  IF state <> 'COMPLETED' THEN RAISE_APPLICATION_ERROR(-20910, 'Export chua hoan tat: ' || state); END IF;
EXCEPTION WHEN OTHERS THEN
  IF h IS NOT NULL THEN BEGIN DBMS_DATAPUMP.STOP_JOB(h, 1, 0); EXCEPTION WHEN OTHERS THEN NULL; END; END IF;
  RAISE;
END;
/

PROMPT === 3. Import vao __TARGET__
DECLARE
  h NUMBER;
  state VARCHAR2(30);
  n NUMBER;
BEGIN
  -- Chỉ import vào schema đích rỗng vừa tạo ở bước 1.
  SELECT COUNT(*) INTO n FROM DBA_OBJECTS WHERE OWNER = '__TARGET__';
  IF n > 0 THEN RAISE_APPLICATION_ERROR(-20912, 'Schema __TARGET__ khong rong (' || n || ' doi tuong); dung import.'); END IF;
  h := DBMS_DATAPUMP.OPEN('IMPORT', 'SCHEMA', job_name => 'HRTEST_IMP___DIGITS__');
  DBMS_DATAPUMP.ADD_FILE(h, '__DUMP__', 'DATA_PUMP_DIR');
  DBMS_DATAPUMP.ADD_FILE(h, '__IMPLOG__', 'DATA_PUMP_DIR', filetype => DBMS_DATAPUMP.KU$_FILE_TYPE_LOG_FILE);
  DBMS_DATAPUMP.METADATA_FILTER(h, 'SCHEMA_EXPR', '= ''__SOURCE__''');
  DBMS_DATAPUMP.METADATA_REMAP(h, 'REMAP_SCHEMA', '__SOURCE__', '__TARGET__');
  -- Bảng của schema nguồn có thể nằm ở tablespace khác (ví dụ SYSAUX): đưa hết về tablespace đích.
  FOR t IN (
    SELECT TABLESPACE_NAME FROM DBA_TABLES WHERE OWNER = '__SOURCE__' AND TABLESPACE_NAME IS NOT NULL
    UNION SELECT TABLESPACE_NAME FROM DBA_INDEXES WHERE OWNER = '__SOURCE__' AND TABLESPACE_NAME IS NOT NULL
    UNION SELECT TABLESPACE_NAME FROM DBA_LOBS WHERE OWNER = '__SOURCE__' AND TABLESPACE_NAME IS NOT NULL
    UNION SELECT TABLESPACE_NAME FROM DBA_SEGMENTS WHERE OWNER = '__SOURCE__'
    UNION SELECT DEFAULT_TABLESPACE FROM DBA_USERS WHERE USERNAME = '__SOURCE__')
  LOOP
    IF t.TABLESPACE_NAME <> '__TS__' THEN
      DBMS_DATAPUMP.METADATA_REMAP(h, 'REMAP_TABLESPACE', t.TABLESPACE_NAME, '__TS__');
      DBMS_OUTPUT.PUT_LINE('REMAP_TABLESPACE ' || t.TABLESPACE_NAME || ' -> __TS__');
    END IF;
  END LOOP;
  -- Giu bang, du lieu, sequence, procedure, trigger, view. Bo user/quyen/thong ke/db link cua schema nguon.
  DBMS_DATAPUMP.METADATA_FILTER(h, 'EXCLUDE_PATH_EXPR', 'IN (''USER'',''SYSTEM_GRANT'',''ROLE_GRANT'',''DEFAULT_ROLE'',''TABLESPACE_QUOTA'',''GRANT'',''STATISTICS'',''DB_LINK'')');
  __ROWS_FILTER__
  DBMS_DATAPUMP.START_JOB(h);
  DBMS_DATAPUMP.WAIT_FOR_JOB(h, state);
  DBMS_OUTPUT.PUT_LINE('IMPORT_STATE=' || state);
  IF state <> 'COMPLETED' THEN RAISE_APPLICATION_ERROR(-20911, 'Import chua hoan tat: ' || state); END IF;
EXCEPTION WHEN OTHERS THEN
  IF h IS NOT NULL THEN BEGIN DBMS_DATAPUMP.STOP_JOB(h, 1, 0); EXCEPTION WHEN OTHERS THEN NULL; END; END IF;
  RAISE;
END;
/

PROMPT === 4. Bien dich lai va cach ly khoi __SOURCE__
BEGIN
  DBMS_UTILITY.COMPILE_SCHEMA(schema => '__TARGET__', compile_all => FALSE);
END;
/
DECLARE
  cnt NUMBER := 0;
BEGIN
  -- Trigger con tham chieu schema nguon (qua dependency hoac ma nguon ghi cung "__SOURCE__.") bi vo hieu hoa
  -- de test tren __TARGET__ khong bao gio ghi vao du lieu that.
  FOR t IN (
    SELECT TRIGGER_NAME FROM DBA_TRIGGERS tr WHERE tr.OWNER = '__TARGET__' AND (
      EXISTS (SELECT 1 FROM DBA_DEPENDENCIES d WHERE d.OWNER = '__TARGET__' AND d.NAME = tr.TRIGGER_NAME AND d.TYPE = 'TRIGGER' AND d.REFERENCED_OWNER = '__SOURCE__')
      OR EXISTS (SELECT 1 FROM DBA_SOURCE s WHERE s.OWNER = '__TARGET__' AND s.NAME = tr.TRIGGER_NAME AND s.TYPE = 'TRIGGER'
                 AND REGEXP_LIKE(s.TEXT, '(^|[^A-Za-z0-9_$#"])"?__SOURCE__"?\.', 'c'))))
  LOOP
    EXECUTE IMMEDIATE 'ALTER TRIGGER __TARGET__."' || t.TRIGGER_NAME || '" DISABLE';
    DBMS_OUTPUT.PUT_LINE('DISABLED_TRIGGER=' || t.TRIGGER_NAME);
    cnt := cnt + 1;
  END LOOP;
  DBMS_OUTPUT.PUT_LINE('DISABLED_TRIGGER_COUNT=' || cnt);
END;
/

WHENEVER SQLERROR CONTINUE
PROMPT === 5. Bao cao
SELECT OBJECT_TYPE, COUNT(*) AS SO_LUONG FROM DBA_OBJECTS WHERE OWNER = '__TARGET__' GROUP BY OBJECT_TYPE ORDER BY 1;
PROMPT --- Doi tuong khong hop le (INVALID):
SELECT OBJECT_TYPE, OBJECT_NAME FROM DBA_OBJECTS WHERE OWNER = '__TARGET__' AND STATUS <> 'VALID' ORDER BY 1, 2;
PROMPT --- Ma nguon con ghi cung ten schema nguon:
SELECT DISTINCT TYPE, NAME FROM DBA_SOURCE WHERE OWNER = '__TARGET__' AND REGEXP_LIKE(TEXT, '(^|[^A-Za-z0-9_$#"])"?__SOURCE__"?\.', 'c') ORDER BY 1, 2;
PROMPT --- Trigger dang tat:
SELECT TRIGGER_NAME FROM DBA_TRIGGERS WHERE OWNER = '__TARGET__' AND STATUS = 'DISABLED' ORDER BY 1;
SELECT 'NHANVIEN=' || COUNT(*) AS X FROM __TARGET__.TB_NHANVIEN;
SELECT MAKYCONG, NVL(KHOA,0) KHOA, NVL(LUONG_CONGBO_LOCKED,0) DA_CONG_BO FROM __TARGET__.TB_KYCONG ORDER BY MAKYCONG DESC;
SELECT VERSION FROM (SELECT VERSION FROM __TARGET__.SCHEMA_VERSION ORDER BY INSTALLED_ON DESC) WHERE ROWNUM <= 5;

WHENEVER SQLERROR EXIT SQL.SQLCODE
PROMPT === 6. Don file dump
BEGIN
  IF '__KEEP__' <> 'Y' THEN
    UTL_FILE.FREMOVE('DATA_PUMP_DIR', '__DUMP__');
    DBMS_OUTPUT.PUT_LINE('REMOVED_DUMP=__DUMP__');
  ELSE
    DBMS_OUTPUT.PUT_LINE('KEPT_DUMP=__DUMP__');
  END IF;
END;
/
DECLARE
  src NUMBER;
  dst NUMBER;
BEGIN
  SELECT COUNT(*) INTO src FROM DBA_TABLES WHERE OWNER = '__SOURCE__';
  SELECT COUNT(*) INTO dst FROM DBA_TABLES WHERE OWNER = '__TARGET__';
  DBMS_OUTPUT.PUT_LINE('TABLES __SOURCE__=' || src || ' __TARGET__=' || dst);
  IF dst <> src THEN RAISE_APPLICATION_ERROR(-20913, 'So bang khong khop (' || src || ' / ' || dst || '); xem log import.'); END IF;
END;
/
SELECT 'HRTEST_READY=__TARGET__' AS X FROM DUAL;
EXIT
'@

$rowsFilter = if ($MetadataOnly) { "DBMS_DATAPUMP.DATA_FILTER(h, 'INCLUDE_ROWS', 0);" } else { '-- Sao chep ca du lieu.' }
$map = [ordered]@{
    '__SOURCE__' = $SourceSchema; '__TARGET__' = $TargetSchema; '__TS__' = $Tablespace; '__QUOTA__' = $Quota
    '__DROP__' = $(if ($DropExisting) { 'Y' } else { 'N' }); '__KEEP__' = $(if ($KeepDump) { 'Y' } else { 'N' })
    '__DIGITS__' = $digits; '__DUMP__' = $dumpFile; '__EXPLOG__' = $expLog; '__IMPLOG__' = $impLog
    '__ROWS_FILTER__' = $rowsFilter
}
foreach ($k in $map.Keys) { $sql = $sql.Replace($k, [string]$map[$k]) }
$masked = $sql.Replace('__PASSWORD__', '***')
$sql = $sql.Replace('__PASSWORD__', $password)

New-Item -ItemType Directory -Force $outDir | Out-Null
Set-Content -LiteralPath (Join-Path $outDir 'create_hr_test.sql') -Value $masked -Encoding UTF8

if ($PrintSqlOnly) {
    Write-Host "Đã ghi câu lệnh (mật khẩu che) vào: $(Join-Path $outDir 'create_hr_test.sql')"
    return
}

if (-not (Test-Path $SqlPlus)) { throw "Không tìm thấy sqlplus: $SqlPlus" }

Write-Host ("Sẽ tạo $TargetSchema từ bản sao của $SourceSchema" + $(if ($MetadataOnly) { ' (chỉ cấu trúc)' } else { ' (cấu trúc + dữ liệu)' }))
# Gửi script sang sqlplus bằng UTF-8 KHÔNG BOM: BOM làm sqlplus bỏ qua dòng đầu.
$OutputEncoding = New-Object System.Text.UTF8Encoding $false
$env:NLS_LANG = 'AMERICAN_AMERICA.AL32UTF8'

# Kiểm tra trước bằng một lệnh chỉ đọc, tách khỏi khối chính.
$probe = ("PROMPT probe`r`nSET HEADING OFF FEEDBACK OFF`r`nSELECT 'EXISTS=' || COUNT(*) FROM DBA_USERS WHERE USERNAME = '$TargetSchema';`r`nEXIT`r`n" | & $SqlPlus -S -L $SysdbaLogon 2>&1 | Out-String)
$exists = [regex]::Match($probe, 'EXISTS=(\d+)')
if (-not $exists.Success) { throw "Không đọc được trạng thái schema $TargetSchema (kiểm tra quyền SYSDBA):`n$probe" }
$targetExists = [int]$exists.Groups[1].Value -gt 0
if ($targetExists -and -not $DropExisting) { throw "Schema $TargetSchema đã tồn tại. Chạy lại với -DropExisting để xóa và tạo lại." }
if ($targetExists) {
    Write-Host "CẢNH BÁO: schema $TargetSchema hiện có sẽ bị XÓA HẲN (DROP USER ... CASCADE)." -ForegroundColor Yellow
    $confirm = if ($ConfirmDrop) { $ConfirmDrop } else { Read-Host "Gõ đúng '$TargetSchema' để xác nhận" }
    if ($confirm -cne $TargetSchema) { throw 'Chưa xác nhận; dừng, không thay đổi gì.' }
}

# Lưu mật khẩu (DPAPI theo tài khoản Windows hiện tại) trước khi chạy, để còn đăng nhập kiểm tra nếu bước sau lỗi.
New-Item -ItemType Directory -Force $secretDir | Out-Null
$password | ConvertTo-SecureString -AsPlainText -Force | ConvertFrom-SecureString | Set-Content -LiteralPath $secretPath

$output = ($sql | & $SqlPlus -S -L $SysdbaLogon 2>&1 | Out-String).Replace($password, '***')
$code = $LASTEXITCODE
    # Windows PowerShell 5.1 vẫn chèn BOM vào stdin của sqlplus; dòng PROMPT đầu tiên hứng BOM và sinh đúng một lỗi
    # SP2-0734 vô hại. Bỏ riêng dòng đó để không báo nhầm lỗi.
    $output = (($output -split "`r?`n") | Where-Object { $_.IndexOf([char]0xFEFF) -lt 0 }) -join "`r`n"
$log = Join-Path $outDir 'create_hr_test.log'
Set-Content -LiteralPath $log -Value $output -Encoding UTF8
Write-Host $output

# Chép log Data Pump (nếu DATA_PUMP_DIR nằm trên máy này).
$dp = [regex]::Match($output, 'DPDIR=(\S.*)')
if ($dp.Success) {
    $dir = $dp.Groups[1].Value.Trim()
    foreach ($f in @($expLog, $impLog)) {
        $p = Join-Path $dir $f
        if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p -Destination $outDir -ErrorAction SilentlyContinue }
    }
}

if ($code -ne 0 -or $output -notmatch "HRTEST_READY=$TargetSchema") {
    throw "Tạo $TargetSchema chưa xong (mã $code). Xem $log và log Data Pump trong $outDir. Có thể chạy lại với -DropExisting."
}

Write-Host ''
Write-Host "Đã tạo $TargetSchema. Mật khẩu lưu mã hóa tại: $secretPath" -ForegroundColor Green
Write-Host 'Xem mật khẩu (chỉ trên tài khoản Windows này):'
Write-Host "  [Net.NetworkCredential]::new('', (Get-Content '$secretPath' | ConvertTo-SecureString)).Password"
Write-Host 'Bước tiếp theo: chạy database\test-schema\Run-PayrollRefactorOnTestSchema.ps1 (tự đọc mật khẩu ở trên).'
