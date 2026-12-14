# Chuẩn bị SQL Server cho TourV (một lần). Chạy từ PowerShell bất kỳ:
#   powershell -ExecutionPolicy Bypass -File E:\TourV\backend\scripts\setup-database.ps1
# Nếu chưa có quyền Administrator, script tự mở lại bằng quyền Administrator (Windows hỏi UAC).
# Việc script làm:
#   1. Bật dịch vụ SQL Server (SQLEXPRESS) đã cài sẵn trên máy.
#   2. Cho tài khoản dịch vụ SQL Server quyền ghi thư mục E:\DevTools\sqldata.
#   3. Tạo database TourV với file .mdf/.ldf nằm trên ổ E (không nằm trong C:\Program Files).
# Kết quả ghi vào E:\DevTools\tmp\setup-database.log.
param(
    [string]$Instance = 'SQLEXPRESS',
    [string]$Database = 'TourV',
    [string]$DataDir  = 'E:\DevTools\sqldata',
    [string]$LogFile  = 'E:\DevTools\tmp\setup-database.log'
)

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Host 'Cần quyền Administrator, đang mở lại script (hãy bấm Yes ở hộp thoại UAC)...'
    $elevatedArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"",
              '-Instance', $Instance, '-Database', $Database, '-DataDir', "`"$DataDir`"", '-LogFile', "`"$LogFile`"")
    Start-Process powershell -Verb RunAs -ArgumentList $elevatedArgs -Wait
    if (Test-Path $LogFile) { Get-Content $LogFile -Encoding UTF8 }
    return
}

New-Item -ItemType Directory -Force (Split-Path $LogFile) | Out-Null
Start-Transcript -Path $LogFile -Force | Out-Null
try {
    $ErrorActionPreference = 'Stop'
    $service = "MSSQL`$$Instance"
    New-Item -ItemType Directory -Force $DataDir | Out-Null

    Write-Host "1) Bật dịch vụ $service"
    Start-Service $service
    (Get-Service $service).WaitForStatus('Running', [TimeSpan]::FromSeconds(60))
    (Get-Service $service).Status

    Write-Host "2) Cấp quyền thư mục $DataDir cho NT SERVICE\$service"
    icacls $DataDir /grant "NT SERVICE\${service}:(OI)(CI)F"
    if ($LASTEXITCODE -ne 0) { throw "icacls lỗi (mã $LASTEXITCODE)" }

    Write-Host "3) Tạo database $Database trên $DataDir (bỏ qua nếu đã có)"
    $sql = @"
SET NOCOUNT ON;
IF DB_ID(N'$Database') IS NULL
    CREATE DATABASE [$Database]
        ON (NAME = N'$Database', FILENAME = N'$DataDir\$Database.mdf')
        LOG ON (NAME = N'${Database}_log', FILENAME = N'$DataDir\${Database}_log.ldf');
SELECT name, physical_name FROM sys.master_files WHERE database_id = DB_ID(N'$Database');
"@
    sqlcmd -S ".\$Instance" -E -C -b -Q $sql
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd lỗi (mã $LASTEXITCODE)" }
    Write-Host 'XONG. Bảng sẽ được tạo khi chạy API lần đầu (migration tự áp dụng).'
}
catch {
    Write-Host "LỖI: $($_.Exception.Message)" -ForegroundColor Red
}
finally {
    Stop-Transcript | Out-Null
    Read-Host 'Nhấn Enter để đóng cửa sổ'
}
