<#
.SYNOPSIS
  Chạy migration V1_48, V1_49, V1_50 và bộ test tích hợp tái cấu trúc tính lương trên schema KIỂM THỬ (mặc định HR_TEST).

.DESCRIPTION
  Script dành cho người dùng tự chạy trong terminal (cần nhập mật khẩu schema kiểm thử).
  - Từ chối chạy nếu schema đích là HR (schema thật) hoặc nếu USER đăng nhập khác schema yêu cầu.
  - Mật khẩu chỉ nằm trong bộ nhớ, được truyền cho sqlplus qua stdin; file cấu hình test có mật khẩu
    nằm trong thư mục tạm và bị xóa khi xong (kể cả khi lỗi).
  - Mọi kết quả ghi vào artifacts\payroll-refactor-test-<thời điểm>\ (không chứa mật khẩu).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File database\test-schema\Run-PayrollRefactorOnTestSchema.ps1
  powershell -ExecutionPolicy Bypass -File database\test-schema\Run-PayrollRefactorOnTestSchema.ps1 -Period 202609 -SkipMigrations
#>
[CmdletBinding()]
param(
    [string]$Schema = 'HR_TEST',
    [string]$DataSource = 'localhost:1521/orcl',
    [int]$Period = 202610,
    [switch]$SkipMigrations,
    [switch]$SkipTests,
    [string]$SqlPlus = 'D:\Oracle\bin\sqlplus.exe',
    [string]$MSBuild = 'C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe'
)

$ErrorActionPreference = 'Stop'
$Schema = $Schema.Trim().ToUpperInvariant()
if ($Schema -eq 'HR') { throw 'Từ chối: không chạy migration/test ghi dữ liệu trên schema thật HR.' }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$outDir = Join-Path $repo "artifacts\payroll-refactor-test-$stamp"
$tmp = Join-Path ([IO.Path]::GetTempPath()) "hrms-payroll-refactor-$stamp"
New-Item -ItemType Directory -Force $outDir, $tmp | Out-Null

function Write-Step([string]$text) { Write-Host ''; Write-Host "==> $text" -ForegroundColor Cyan }

if (-not (Test-Path $SqlPlus)) { throw "Không tìm thấy sqlplus: $SqlPlus" }

# Thứ tự lấy mật khẩu: biến môi trường HRMS_TEST_DB_PASSWORD → file DPAPI do New-HrTestSchema.ps1 tạo → hỏi người dùng.
$secretPath = Join-Path $repo "artifacts\test-schema\$Schema-password.dpapi"
$secure = if ($env:HRMS_TEST_DB_PASSWORD) { ConvertTo-SecureString $env:HRMS_TEST_DB_PASSWORD -AsPlainText -Force }
          elseif (Test-Path -LiteralPath $secretPath) { Write-Host "Dùng mật khẩu đã lưu: $secretPath"; Get-Content -LiteralPath $secretPath | ConvertTo-SecureString }
          else { Read-Host "Mật khẩu schema $Schema" -AsSecureString }
$password = [System.Net.NetworkCredential]::new('', $secure).Password
if ([string]::IsNullOrEmpty($password)) { throw 'Chưa nhập mật khẩu.' }
if ($password.Contains('"')) { throw 'Mật khẩu chứa dấu ngoặc kép; script này chưa hỗ trợ.' }

function Invoke-SqlPlus([string]$body, [string]$logName) {
    $script = "PROMPT HRMS Run-PayrollRefactorOnTestSchema`r`nSET ECHO ON`r`nSET FEEDBACK ON`r`nSET SERVEROUTPUT ON SIZE UNLIMITED`r`nSET LINESIZE 250`r`nSET PAGESIZE 200`r`nWHENEVER OSERROR EXIT 9`r`nCONNECT $Schema/`"$password`"@$DataSource`r`n$body`r`nEXIT`r`n"
    $env:NLS_LANG = 'AMERICAN_AMERICA.AL32UTF8'
    # UTF-8 không BOM: BOM làm sqlplus bỏ qua dòng đầu của script.
    $OutputEncoding = New-Object System.Text.UTF8Encoding $false
    $output = $script | & $SqlPlus -S -L /nolog 2>&1 | Out-String
    $output = $output.Replace($password, '***')
    # Windows PowerShell 5.1 vẫn chèn BOM vào stdin của sqlplus; dòng PROMPT đầu tiên hứng BOM và sinh đúng một lỗi
    # SP2-0734 vô hại. Bỏ riêng dòng đó để không báo nhầm lỗi.
    $output = (($output -split "`r?`n") | Where-Object { $_.IndexOf([char]0xFEFF) -lt 0 }) -join "`r`n"
    $log = Join-Path $outDir $logName
    Set-Content -LiteralPath $log -Value $output -Encoding UTF8
    return @{ Code = $LASTEXITCODE; Output = $output; Log = $log }
}

# ---------------------------------------------------------------- 1. Kết nối & hiện trạng
Write-Step "Kiểm tra kết nối $Schema@$DataSource"
$check = Invoke-SqlPlus @"
SELECT 'CURRENT_USER=' || USER AS X FROM DUAL;
WHENEVER SQLERROR CONTINUE
COLUMN DESCRIPTION FORMAT A60
SELECT VERSION, DESCRIPTION FROM (SELECT VERSION, DESCRIPTION FROM SCHEMA_VERSION ORDER BY INSTALLED_ON DESC) WHERE ROWNUM <= 8;
SELECT OBJECT_NAME, OBJECT_TYPE, STATUS FROM USER_OBJECTS WHERE OBJECT_NAME IN ('HRMS_ASSERT_PAYROLL_OPEN','CC_TOUCH_PERIOD','TB_PAYROLL_RUN_ISSUE','TB_PAYROLL_EXCLUSION') ORDER BY 1;
SELECT k.MAKYCONG, NVL(k.KHOA,0) KHOA, NVL(k.LUONG_CONGBO_LOCKED,0) DA_CONG_BO,
       (SELECT COUNT(*) FROM TB_BANGLUONG b WHERE b.MAKYCONG=k.MAKYCONG) SO_PHIEU,
       (SELECT COUNT(*) FROM TB_BANGCONG_CHITIET c WHERE c.MAKYCONG=k.MAKYCONG AND c.LANTINH_ID_HIENHANH IS NULL) NGAY_CHUA_CONG_BO
FROM TB_KYCONG k ORDER BY k.MAKYCONG DESC;
"@ '01_hien_trang.log'
if ($check.Code -ne 0 -or $check.Output -notmatch "CURRENT_USER=$Schema") {
    throw "Không đăng nhập được hoặc USER khác $Schema. Xem $($check.Log)"
}
Write-Host $check.Output

# ---------------------------------------------------------------- 2. Migration
if (-not $SkipMigrations) {
    $migrations = @(
        'V1_48__payroll_trigger_workflow_fixes.sql',
        'V1_49__company_wage_region.sql',
        'V1_50__payroll_run_issue_and_exclusion.sql'
    )
    $i = 2
    foreach ($m in $migrations) {
        $path = Join-Path $repo "database\migrations\$m"
        Write-Step "Chạy $m"
        $r = Invoke-SqlPlus "@`"$path`"" ("{0:00}_{1}.log" -f $i, $m)
        $i++
        # Lỗi thật của Oracle/SQL*Plus nằm ở đầu dòng; dòng chú thích được echo bắt đầu bằng "--".
        if ($r.Code -ne 0 -or $r.Output -match '(?m)^(ORA|SP2)-\d{4,5}') {
            Write-Host $r.Output
            throw "Migration $m lỗi (mã $($r.Code)). Dừng; xem $($r.Log). Rollback tương ứng: database\migrations\$($m -replace '__','_rollback__')"
        }
        Write-Host "   OK ($($r.Log))" -ForegroundColor Green
    }
    Write-Step 'Chạy V1_50_verify'
    $v = Invoke-SqlPlus "@`"$(Join-Path $repo 'database\migrations\V1_50_verify__payroll_run_issue_and_exclusion.sql')`"" '05_V1_50_verify.log'
    Write-Host $v.Output
}

# ---------------------------------------------------------------- 3. Build & test tích hợp
if (-not $SkipTests) {
    if (-not (Test-Path $MSBuild)) { throw "Không tìm thấy MSBuild: $MSBuild" }
    Write-Step 'Build API và Desktop ra thư mục tạm (test tham chiếu HRMS_API.dll và QLyNSu.exe)'
    & $MSBuild (Join-Path $repo 'HRMS.Api\HRMS.Api.csproj') /p:Configuration=Debug "/p:OutDir=$tmp\api\\" /v:q /nologo | Out-File (Join-Path $outDir '06_build_api.log') -Encoding UTF8
    if (-not (Test-Path "$tmp\api\HRMS_API.dll")) { throw "Build API lỗi; xem $outDir\06_build_api.log" }
    & $MSBuild (Join-Path $repo 'HRMS.Desktop\HRMS.Desktop.csproj') /p:Configuration=Debug /p:Platform=AnyCPU "/p:OutDir=$tmp\desk-bin\\" "/p:IntermediateOutputPath=$tmp\desk-obj\\" "/p:FakesOutputPath=$tmp\desk-fakes\\" /v:q /nologo | Out-File (Join-Path $outDir '07_build_desktop.log') -Encoding UTF8
    $desktopExe = @("$tmp\desk-bin\QLyNSu.exe", "$tmp\desk-obj\QLyNSu.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $desktopExe) { throw "Build Desktop lỗi; xem $outDir\07_build_desktop.log (lỗi MSB3231 app.publish ở cuối là lỗi môi trường, bỏ qua được nếu có QLyNSu.exe)" }

    Write-Step 'Build HRMS.Tests'
    $testOut = Join-Path $tmp 'tests'
    & dotnet build (Join-Path $repo 'HRMS.Tests\HRMS.Tests.csproj') -c Debug -o $testOut "-p:DesktopAssemblyPath=$desktopExe" "-p:ApiAssemblyPath=$tmp\api\HRMS_API.dll" --nologo -v q | Out-File (Join-Path $outDir '08_build_tests.log') -Encoding UTF8
    $dll = Join-Path $testOut 'HRMS.Tests.dll'
    if (-not (Test-Path $dll)) { throw "Build test lỗi; xem $outDir\08_build_tests.log" }

    $config = "$dll.config"
    try {
        # Trỏ MyEntities sang schema kiểm thử (chỉ trong bản cấu hình ở thư mục tạm).
        [xml]$xml = Get-Content $config -Raw
        $entry = $xml.configuration.connectionStrings.add | Where-Object { $_.name -eq 'MyEntities' } | Select-Object -First 1
        $outer = New-Object System.Data.Common.DbConnectionStringBuilder
        $outer.set_ConnectionString([string]$entry.connectionString)
        # Dựng chuỗi kết nối bằng builder để mật khẩu có ký tự đặc biệt (;, =, ") vẫn được bao đúng.
        $inner = New-Object System.Data.Common.DbConnectionStringBuilder
        $inner['DATA SOURCE'] = $DataSource
        $inner['USER ID'] = $Schema
        $inner['PASSWORD'] = $password
        $outer['provider connection string'] = $inner.ConnectionString
        $entry.connectionString = $outer.ConnectionString
        $xml.Save($config)

        $env:HRMS_ALLOW_TEST_DB_WRITE = 'true'
        $env:HRMS_ISOLATED_TEST_SCHEMA = $Schema
        $env:HRMS_TEST_PAYROLL_PERIOD = "$Period"
        Write-Step "Chạy test tích hợp trên $Schema, kỳ $Period"
        $results = Join-Path $outDir 'test-results'
        & dotnet test $dll --filter 'FullyQualifiedName~PayrollRefactorIntegrationTests' --logger 'console;verbosity=normal' --logger 'trx;LogFileName=payroll-refactor.trx' --results-directory $results 2>&1 |
            ForEach-Object { $_.ToString().Replace($password, '***') } | Tee-Object -FilePath (Join-Path $outDir '09_tests.log')
        $testCode = $LASTEXITCODE
    }
    finally {
        Remove-Item Env:HRMS_ALLOW_TEST_DB_WRITE, Env:HRMS_ISOLATED_TEST_SCHEMA -ErrorAction SilentlyContinue
        if (Test-Path $config) { Remove-Item -LiteralPath $config -Force }
        $password = $null
    }
    Write-Step "Xong. Mã thoát test: $testCode. Log: $outDir"
    exit $testCode
}
Write-Step "Xong. Log: $outDir"
