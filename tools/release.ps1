# wezoom 출시 파일 만들기: 빌드 → wezoom.exe 서명 → 서명한 exe를 품은 설치 파일 빌드 → 설치 파일 서명 → 서명 확인
# 결과: dist\wezoom-<버전>-windows-setup.exe, dist\wezoom-<버전>-windows-portable.exe (글꼴까지 exe 하나에 들어 있다)
# 서명은 Azure Artifact Signing(WENIV Corp.). 인증 값이 든 파일의 경로를 환경 변수 WENIV_SIGN_FILE로 준다. 이 스크립트 안에서만 읽고 출력하지 않는다.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$credFile = $env:WENIV_SIGN_FILE
if (-not $credFile) { throw 'WENIV_SIGN_FILE에 서명 인증 파일 경로를 넣어 주세요.' }
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

$m = Select-String -Path (Join-Path $root 'src\Core.cs') -Pattern 'public const string Version = "([0-9.]+)"'
$version = $m.Matches[0].Groups[1].Value
Write-Host "wezoom $version"

# 서명 도구가 공백·한글 경로를 잘못 다루지 않게 영문 임시 폴더에서 작업한다
$work = Join-Path $env:TEMP 'wezoom-release'
if (Test-Path $work) { Get-ChildItem $work | Remove-Item -Recurse -Force }
New-Item -ItemType Directory -Force $work | Out-Null

function Build-Exe([string]$out, [string[]]$sources, [string[]]$extra) {
    $a = @('/nologo', '/target:winexe', '/optimize+', '/unsafe', '/platform:anycpu', "/out:$out",
        "/win32icon:$root\assets\wezoom.ico", "/resource:$root\assets\wezoom.ico,wezoom.ico",
        '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll',
        '/reference:System.Windows.Forms.dll', '/reference:Microsoft.VisualBasic.dll') + $extra + $sources
    & $csc @a
    if ($LASTEXITCODE -ne 0) { throw "build failed: $out" }
}

function Sign-File([string]$file) {
    $names = 'AZURE_TENANT_ID', 'AZURE_CLIENT_ID', 'AZURE_CLIENT_SECRET'
    foreach ($line in Get-Content $credFile -Encoding UTF8) {
        $f = $line -split "`t"
        if ($f.Count -eq 2 -and $names -contains $f[0].Trim()) {
            [Environment]::SetEnvironmentVariable($f[0].Trim(), $f[1].Trim(), 'Process')
        }
    }
    try {
        foreach ($n in $names) { if (-not [Environment]::GetEnvironmentVariable($n, 'Process')) { throw "missing $n in credential file" } }
        Import-Module TrustedSigning
        Invoke-TrustedSigning -Endpoint 'https://krc.codesigning.azure.net/' -CodeSigningAccountName 'wenivsign' `
            -CertificateProfileName 'weniv-public' -Files $file -FileDigest SHA256 `
            -TimestampRfc3161 'http://timestamp.acs.microsoft.com' -TimestampDigest SHA256 `
            -ExcludeManagedIdentityCredential -ExcludeSharedTokenCacheCredential -ExcludeVisualStudioCredential `
            -ExcludeVisualStudioCodeCredential -ExcludeAzureCliCredential -ExcludeAzurePowerShellCredential `
            -ExcludeAzureDeveloperCliCredential -ExcludeInteractiveBrowserCredential -ExcludeWorkloadIdentityCredential | Out-Null
    } finally {
        foreach ($n in $names) { [Environment]::SetEnvironmentVariable($n, $null, 'Process') }
    }
    $sig = Get-AuthenticodeSignature $file
    if ($sig.Status -ne 'Valid') { throw "signature not valid: $file ($($sig.Status))" }
    Write-Host ("  서명 확인: {0}  ({1})" -f (Split-Path $file -Leaf), $sig.SignerCertificate.Subject)
}

# 1) wezoom.exe (글꼴·고지문을 리소스로 넣는다)
$res = @("/resource:$root\THIRD-PARTY-NOTICES.txt,notices.txt")
foreach ($f in Get-ChildItem "$root\fonts\*.ttf") { $res += "/resource:$($f.FullName),font.$($f.Name)" }
$src = 'Core', 'Overlay', 'Tools', 'SettingsForm', 'Program', 'SelfTest', 'Install', 'Json', 'Api', 'Mcp', 'Connect' | ForEach-Object { "$root\src\$_.cs" }
$app = Join-Path $work 'wezoom.exe'
Build-Exe $app $src $res

# 출시 전 자체 시험(창을 띄우지 않는다)
$st = Join-Path $work 'selftest'
$p = Start-Process -FilePath $app -ArgumentList '-selftest', $st -Wait -PassThru
if ($p.ExitCode -ne 0) { Get-Content "$st\result.txt" -Encoding UTF8; throw 'selftest failed' }
Write-Host '  자체 시험 통과'
Sign-File $app

# 2) 설치 파일 (서명한 wezoom.exe를 품는다)
$info = Join-Path $work 'SetupInfo.cs'
@"
using System.Reflection;
[assembly: AssemblyTitle("wezoom 설치")]
[assembly: AssemblyDescription("wezoom 설치 파일")]
[assembly: AssemblyCompany("WENIV Corp.")]
[assembly: AssemblyProduct("wezoom")]
[assembly: AssemblyCopyright("Copyright (c) 2026 WENIV Corp.")]
[assembly: AssemblyVersion("$version.0")]
[assembly: AssemblyFileVersion("$version.0")]
[assembly: AssemblyInformationalVersion("$version")]
namespace WeZoom { public static class SetupInfo { public const string Version = "$version"; } }
"@ | Set-Content -Path $info -Encoding UTF8
$setup = Join-Path $work "wezoom-$version-windows-setup.exe"
Build-Exe $setup @("$root\src\Setup.cs", "$root\src\Install.cs", $info) @("/resource:$app,wezoom.exe", '/main:WeZoom.SetupProgram')
Sign-File $setup

# 3) 결과 옮기기
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
Copy-Item $setup $dist -Force
Copy-Item $app (Join-Path $dist "wezoom-$version-windows-portable.exe") -Force
Copy-Item $app (Join-Path $root 'wezoom.exe') -Force
Get-ChildItem $work | Remove-Item -Recurse -Force
Get-ChildItem $dist "wezoom-$version-*" | ForEach-Object { Write-Host ("완료: {0}  ({1:0} KB)" -f $_.Name, ($_.Length / 1KB)) }
