#requires -Version 3.0
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Bat TLS 1.2 (bat buoc tren Windows Server 2012 / 2012 R2 de tai file HTTPS tu Microsoft)
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 -bor [Net.SecurityProtocolType]::Tls11 -bor [Net.SecurityProtocolType]::Tls
} catch {
    [Net.ServicePointManager]::SecurityProtocol = 3072
}

$RootDir = Split-Path -Parent $PSScriptRoot
$FixedWv2Dir = Join-Path $RootDir "TuTien2D.Panel\webview2-fixed"
$TempDir = Join-Path $env:TEMP "TuTien2D_VpsSetup"
if (!(Test-Path $TempDir)) { New-Item -ItemType Directory -Path $TempDir -Force | Out-Null }

$OsVer = [Environment]::OSVersion.Version
$IsWin2012OrOlder = ($OsVer.Major -lt 10)
$OsName = try { (Get-CimInstance Win32_OperatingSystem -ErrorAction Stop).Caption } catch { "Windows $($OsVer.Major).$($OsVer.Minor)" }

function Test-Dotnet8Runtime($namePattern) {
    try {
        $dotnetExe = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
        if (!(Test-Path $dotnetExe)) { $dotnetExe = "dotnet" }
        $out = & $dotnetExe --list-runtimes 2>$null
        return [bool]($out | Where-Object { $_ -match "$namePattern\s+8\." })
    } catch { return $false }
}

function Find-FixedWebView2Exe {
    if (!(Test-Path $FixedWv2Dir)) { return $null }
    $hit = Get-ChildItem -Path $FixedWv2Dir -Filter "msedgewebview2.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($hit) { return $hit.DirectoryName }
    return $null
}

function Test-SystemWebView2 {
    $regPaths = @(
        "HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
        "HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}",
        "HKCU:\SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
    )
    foreach ($p in $regPaths) {
        if (Test-Path $p) {
            $pv = (Get-ItemProperty -Path $p -ErrorAction SilentlyContinue).pv
            if ($pv -and $pv -ne "0.0.0.0") { return $pv }
        }
    }
    return $null
}

function Get-Dotnet8Urls {
    $aspUrl = "https://builds.dotnet.microsoft.com/dotnet/aspnetcore/Runtime/8.0.34/aspnetcore-runtime-8.0.34-win-x64.exe"
    $deskUrl = "https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/8.0.34/windowsdesktop-runtime-8.0.34-win-x64.exe"
    try {
        $meta = Invoke-RestMethod -Uri "https://builds.dotnet.microsoft.com/dotnet/release-metadata/8.0/releases.json" -TimeoutSec 12
        $rel = $meta.releases[0]
        $u1 = ($rel.'aspnetcore-runtime'.files | Where-Object { $_.rid -eq 'win-x64' -and $_.name -like '*.exe' } | Select-Object -First 1).url
        $u2 = ($rel.windowsdesktop.files | Where-Object { $_.rid -eq 'win-x64' -and $_.name -like '*.exe' } | Select-Object -First 1).url
        if ($u1) { $aspUrl = $u1 }
        if ($u2) { $deskUrl = $u2 }
    } catch { }
    return @{ Asp = $aspUrl; Desktop = $deskUrl }
}

# Build clean dark WinForms UI
[System.Windows.Forms.Application]::EnableVisualStyles()
$form = New-Object System.Windows.Forms.Form
$form.Text = "MANAGER TUTIEN2D — Cài Môi Trường VPS (.NET 8 & WebView2)"
$form.Size = New-Object System.Drawing.Size(720, 560)
$form.StartPosition = "CenterScreen"
$form.FormBorderStyle = "FixedDialog"
$form.MaximizeBox = $false
$form.BackColor = [System.Drawing.Color]::FromArgb(15, 17, 23)
$form.ForeColor = [System.Drawing.Color]::FromArgb(248, 250, 252)
$form.Font = New-Object System.Drawing.Font("Segoe UI", 9.5)

$icoPath = Join-Path $RootDir "TuTien2D.Panel\bearlogo.ico"
if (Test-Path $icoPath) { try { $form.Icon = New-Object System.Drawing.Icon($icoPath) } catch { } }

$lblTitle = New-Object System.Windows.Forms.Label
$lblTitle.Text = "CÀI ĐẶT MÔI TRƯỜNG VPS — TUTIEN2D (BEAR DEV)"
$lblTitle.Font = New-Object System.Drawing.Font("Segoe UI", 13, [System.Drawing.FontStyle]::Bold)
$lblTitle.ForeColor = [System.Drawing.Color]::FromArgb(248, 250, 252)
$lblTitle.Location = New-Object System.Drawing.Point(20, 16)
$lblTitle.AutoSize = $true
$form.Controls.Add($lblTitle)

$lblOs = New-Object System.Windows.Forms.Label
$lblOs.Text = "Hệ điều hành: $OsName  |  Chế độ WebView2: " + ($(if ($IsWin2012OrOlder) { "Win 2012/2012 R2 (Tự dùng bản v109.0.1518.78 tương thích)" } else { "Windows 10/11/2016+ (Evergreen mới nhất)" }))
$lblOs.ForeColor = [System.Drawing.Color]::FromArgb(148, 163, 184)
$lblOs.Location = New-Object System.Drawing.Point(20, 46)
$lblOs.Size = New-Object System.Drawing.Size(665, 22)
$form.Controls.Add($lblOs)

$statusBox = New-Object System.Windows.Forms.Label
$statusBox.Location = New-Object System.Drawing.Point(20, 74)
$statusBox.Size = New-Object System.Drawing.Size(665, 62)
$statusBox.BackColor = [System.Drawing.Color]::FromArgb(22, 26, 35)
$statusBox.ForeColor = [System.Drawing.Color]::FromArgb(203, 213, 225)
$statusBox.BorderStyle = "FixedSingle"
$statusBox.Padding = New-Object System.Windows.Forms.Padding(10, 8, 10, 8)
$form.Controls.Add($statusBox)

function Make-Btn($text, $x, $y, $w, $h, $bg) {
    $b = New-Object System.Windows.Forms.Button
    $b.Text = $text
    $b.Location = New-Object System.Drawing.Point($x, $y)
    $b.Size = New-Object System.Drawing.Size($w, $h)
    $b.FlatStyle = "Flat"
    $b.FlatAppearance.BorderSize = 0
    $b.BackColor = $bg
    $b.ForeColor = [System.Drawing.Color]::White
    $b.Font = New-Object System.Drawing.Font("Segoe UI", 9.5, [System.Drawing.FontStyle]::Bold)
    $b.Cursor = [System.Windows.Forms.Cursors]::Hand
    $form.Controls.Add($b)
    return $b
}

$cBlue = [System.Drawing.Color]::FromArgb(37, 99, 235)
$cGreen = [System.Drawing.Color]::FromArgb(22, 163, 74)
$cSlate = [System.Drawing.Color]::FromArgb(37, 43, 58)

$btnAll    = Make-Btn "1-CLICK CÀI FULL MÔI TRƯỜNG (.NET 8 + WebView2 + Mở Cổng 41740)" 20 148 665 40 $cBlue
$btnDotnet = Make-Btn "Cài .NET 8 Runtime (ASP.NET + Desktop)" 20 198 326 36 $cSlate
$btnWv2    = Make-Btn ($(if ($IsWin2012OrOlder) { "Cài WebView2 v109 (Chuẩn Win 2012)" } else { "Cài WebView2 Runtime (Microsoft)" })) 359 198 326 36 $cSlate
$btnFw     = Make-Btn "Mở cổng Firewall TCP 41740" 20 242 214 34 $cSlate
$btnWebWv2 = Make-Btn "Mở trang tải WebView2" 245 242 214 34 $cSlate
$btnWebNet = Make-Btn "Mở trang tải .NET 8.0" 471 242 214 34 $cSlate

$txtLog = New-Object System.Windows.Forms.TextBox
$txtLog.Multiline = $true
$txtLog.ReadOnly = $true
$txtLog.ScrollBars = "Vertical"
$txtLog.Location = New-Object System.Drawing.Point(20, 288)
$txtLog.Size = New-Object System.Drawing.Size(665, 200)
$txtLog.BackColor = [System.Drawing.Color]::FromArgb(11, 14, 20)
$txtLog.ForeColor = [System.Drawing.Color]::FromArgb(134, 239, 172)
$txtLog.Font = New-Object System.Drawing.Font("Consolas", 9.0)
$form.Controls.Add($txtLog)

$lblFoot = New-Object System.Windows.Forms.Label
$lblFoot.Text = "Bản quyền thuộc beardev  ·  Lưu ý Win 2012 R2: hãy đảm bảo đã bật Windows Update (KB2919355) trước khi cài .NET 8."
$lblFoot.ForeColor = [System.Drawing.Color]::FromArgb(148, 163, 184)
$lblFoot.Location = New-Object System.Drawing.Point(20, 496)
$lblFoot.Size = New-Object System.Drawing.Size(665, 22)
$form.Controls.Add($lblFoot)

function Append-Log($msg) {
    $ts = (Get-Date).ToString("HH:mm:ss")
    $txtLog.AppendText("[$ts] $msg`r`n")
    [System.Windows.Forms.Application]::DoEvents()
}

function Refresh-Status {
    $hasAsp = Test-Dotnet8Runtime "Microsoft.AspNetCore.App"
    $hasDesk = Test-Dotnet8Runtime "Microsoft.WindowsDesktop.App"
    $sysWv2 = Test-SystemWebView2
    $fixWv2 = Find-FixedWebView2Exe
    $wv2Text = if ($fixWv2) { "OK (Fixed v109 Win2012 tại TuTien2D.Panel\webview2-fixed)" } elseif ($sysWv2) { "OK (Hệ thống v$sysWv2)" } else { "CHƯA CÀI" }
    $statusBox.Text = "ASP.NET Core 8.0: " + ($(if ($hasAsp) { "ĐÃ CÀI" } else { "CHƯA CÀI" })) +
                      "    |    .NET Desktop 8.0: " + ($(if ($hasDesk) { "ĐÃ CÀI" } else { "CHƯA CÀI" })) + "`r`n" +
                      "WebView2 Runtime: $wv2Text"
    [System.Windows.Forms.Application]::DoEvents()
}

function Set-ButtonsEnabled($en) {
    $btnAll.Enabled = $en; $btnDotnet.Enabled = $en; $btnWv2.Enabled = $en; $btnFw.Enabled = $en
    [System.Windows.Forms.Application]::DoEvents()
}

function Download-File($url, $dest) {
    Append-Log "Đang tải: $url"
    $wc = New-Object System.Net.WebClient
    $wc.DownloadFile($url, $dest)
    $mb = [math]::Round((Get-Item $dest).Length / 1MB, 1)
    Append-Log "Tải xong ($mb MB): $(Split-Path -Leaf $dest)"
}

function Install-Dotnet8 {
    $urls = Get-Dotnet8Urls
    if (!(Test-Dotnet8Runtime "Microsoft.AspNetCore.App")) {
        $f1 = Join-Path $TempDir "aspnetcore-runtime-8-win-x64.exe"
        Download-File $urls.Asp $f1
        Append-Log "Đang cài ASP.NET Core 8.0 Runtime (x64)..."
        $p = Start-Process -FilePath $f1 -ArgumentList "/install", "/passive", "/norestart" -Wait -PassThru
        Append-Log "ASP.NET Core 8.0 hoàn tất (ExitCode=$($p.ExitCode))."
    } else {
        Append-Log "ASP.NET Core 8.0 Runtime đã có sẵn — bỏ qua."
    }

    if (!(Test-Dotnet8Runtime "Microsoft.WindowsDesktop.App")) {
        $f2 = Join-Path $TempDir "windowsdesktop-runtime-8-win-x64.exe"
        Download-File $urls.Desktop $f2
        Append-Log "Đang cài .NET Desktop 8.0 Runtime (x64)..."
        $p = Start-Process -FilePath $f2 -ArgumentList "/install", "/passive", "/norestart" -Wait -PassThru
        Append-Log ".NET Desktop 8.0 hoàn tất (ExitCode=$($p.ExitCode))."
    } else {
        Append-Log ".NET Desktop 8.0 Runtime đã có sẵn — bỏ qua."
    }
}

function Install-WebView2 {
    if ($IsWin2012OrOlder) {
        if (Find-FixedWebView2Exe) {
            Append-Log "WebView2 Fixed v109 cho Win 2012 đã có sẵn — bỏ qua."
            return
        }
        Append-Log "Phát hiện Windows Server 2012 / 2012 R2 — bản Evergreen mới không hỗ trợ Win 2012."
        Append-Log "Đang tải WebView2 Runtime v109.0.1518.78 (x64) bản cuối cùng hỗ trợ Win 2012 (~198 MB)..."
        $nupkg = Join-Path $TempDir "webview2.runtime.x64.109.0.1518.78.zip"
        Download-File "https://api.nuget.org/v3-flatcontainer/webview2.runtime.x64/109.0.1518.78/webview2.runtime.x64.109.0.1518.78.nupkg" $nupkg
        Append-Log "Đang giải nén vào TuTien2D.Panel\webview2-fixed ..."
        if (Test-Path $FixedWv2Dir) { Remove-Item $FixedWv2Dir -Recurse -Force }
        New-Item -ItemType Directory -Path $FixedWv2Dir -Force | Out-Null
        [System.IO.Compression.ZipFile]::ExtractToDirectory($nupkg, $FixedWv2Dir)
        $exeDir = Find-FixedWebView2Exe
        if ($exeDir) {
            Append-Log "Cài xong WebView2 v109 cho Win 2012 tại: $exeDir"
        } else {
            Append-Log "[WARN] Giải nén xong nhưng chưa thấy msedgewebview2.exe — hãy kiểm tra thư mục webview2-fixed."
        }
    } else {
        if (Test-SystemWebView2) {
            Append-Log "Microsoft Edge WebView2 Runtime đã có sẵn trên hệ thống — bỏ qua."
            return
        }
        $f = Join-Path $TempDir "MicrosoftEdgeWebview2Setup.exe"
        Download-File "https://go.microsoft.com/fwlink/p/?LinkId=2124703" $f
        Append-Log "Đang cài Microsoft Edge WebView2 Runtime Evergreen..."
        $p = Start-Process -FilePath $f -ArgumentList "/silent", "/install" -Wait -PassThru
        Append-Log "WebView2 Runtime hoàn tất (ExitCode=$($p.ExitCode))."
    }
}

function Open-FirewallPort {
    Append-Log "Đang mở cổng Firewall TCP 41740 cho TuTien2D_Server..."
    $p = Start-Process -FilePath "netsh" -ArgumentList 'advfirewall firewall add rule name="TuTien2D_Server_41740" dir=in action=allow protocol=TCP localport=41740' -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -eq 0) { Append-Log "Đã mở cổng TCP 41740 thành công!" }
    else { Append-Log "[WARN] Không mở được Firewall (cần chạy quyền Administrator). ExitCode=$($p.ExitCode)" }
}

$btnDotnet.Add_Click({
    Set-ButtonsEnabled $false
    try { Install-Dotnet8 } catch { Append-Log "[LỖI] $($_.Exception.Message)" }
    Refresh-Status
    Set-ButtonsEnabled $true
})

$btnWv2.Add_Click({
    Set-ButtonsEnabled $false
    try { Install-WebView2 } catch { Append-Log "[LỖI] $($_.Exception.Message)" }
    Refresh-Status
    Set-ButtonsEnabled $true
})

$btnFw.Add_Click({
    Set-ButtonsEnabled $false
    try { Open-FirewallPort } catch { Append-Log "[LỖI] $($_.Exception.Message)" }
    Set-ButtonsEnabled $true
})

$btnAll.Add_Click({
    Set-ButtonsEnabled $false
    try {
        Install-Dotnet8
        Install-WebView2
        Open-FirewallPort
        Append-Log "=== HOÀN TẤT! Bạn có thể chạy run-server.bat ngay bây giờ! ==="
    } catch {
        Append-Log "[LỖI] $($_.Exception.Message)"
    }
    Refresh-Status
    Set-ButtonsEnabled $true
})

$btnWebWv2.Add_Click({ Start-Process "https://developer.microsoft.com/en-us/microsoft-edge/webview2/" })
$btnWebNet.Add_Click({ Start-Process "https://dotnet.microsoft.com/en-us/download/dotnet/8.0" })

Refresh-Status
Append-Log "Sẵn sàng. Bấm nút xanh phía trên để tự động tải và cài toàn bộ môi trường VPS."
[void]$form.ShowDialog()
