param(
 [string]$CertificateThumbprint,
 [string]$SignToolPath,
 [string]$TimestampUrl = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
if ($CertificateThumbprint) {
 if ($CertificateThumbprint -notmatch '^[A-Fa-f0-9]{40}$') { throw 'Expected a certificate SHA-1 thumbprint (40 hex characters).' }
 if (-not $SignToolPath -or -not (Test-Path -LiteralPath $SignToolPath -PathType Leaf)) { throw 'Provide -SignToolPath pointing to signtool.exe from the Windows SDK.' }
 $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$CertificateThumbprint" -ErrorAction Stop
 if (-not $cert.HasPrivateKey -or $cert.NotAfter -le (Get-Date) -or $cert.NotBefore -gt (Get-Date)) { throw 'A valid code-signing certificate with its private key is required.' }
 if (-not ($cert.EnhancedKeyUsageList | Where-Object { $_.ObjectId.Value -eq '1.3.6.1.5.5.7.3.3' })) { throw 'Certificate does not have the Code Signing EKU.' }
}
function Sign-ReleaseFile([string]$Path) {
 if (-not $CertificateThumbprint) { return }
 & $SignToolPath sign /sha1 $CertificateThumbprint /s My /fd SHA256 /tr $TimestampUrl /td SHA256 $Path
 if ($LASTEXITCODE -ne 0) { throw "Signing failed: $Path" }
 & $SignToolPath verify /pa /all /v $Path
 if ($LASTEXITCODE -ne 0) { throw "Signature verification failed: $Path" }
 $signature = Get-AuthenticodeSignature -LiteralPath $Path
 if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $CertificateThumbprint -or -not $signature.TimeStamperCertificate) {
  throw "Expected a trusted, timestamped signature from the selected publisher: $Path"
 }
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$version = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'VERSION') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "VERSION must look like 0.5.2, found '$version'" }
$distRoot = Join-Path $PSScriptRoot 'dist'
$obj = Join-Path $PSScriptRoot 'obj'
foreach ($old in @('release','developer')) { $path = Join-Path $distRoot $old; if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force } }
New-Item -ItemType Directory -Force $distRoot, $obj | Out-Null
# One version number for the app, installer, update check and Windows file properties.
Set-Content -LiteralPath (Join-Path $obj 'VersionInfo.cs') -Encoding UTF8 -Value @"
[assembly: System.Reflection.AssemblyVersion("$version.0")]
[assembly: System.Reflection.AssemblyFileVersion("$version.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("$version")]
namespace FSMigrator { public static class BuildInfo { public const string Version = "$version"; } }
"@
(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src\app.manifest') -Raw).Replace('version="0.0.0.0"', "version=""$version.0""") | Set-Content -LiteralPath (Join-Path $obj 'app.manifest') -Encoding UTF8
Push-Location $PSScriptRoot
try {
 function Compile([string]$What) { if ($LASTEXITCODE -ne 0) { throw "$What failed" } }
 function Test([string]$Exe) { & $Exe; if ($LASTEXITCODE -ne 0) { throw "Tests failed: $Exe" } }
 $catalog = '/resource:src\Catalog2024.xml,Catalog2024.xml'
 $refs = @('/r:System.dll','/r:System.Core.dll','/r:System.Xml.dll','/r:System.Xml.Linq.dll','/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll',"/r:$framework\WPF\WindowsBase.dll","/r:$framework\WPF\PresentationCore.dll","/r:$framework\WPF\PresentationFramework.dll",'/r:System.Xaml.dll')
 & $compiler /nologo /target:winexe /win32manifest:obj\app.manifest /win32icon:src\FlightBridge.ico /optimize+ /out:dist\FlightBridge.exe @refs /resource:src\FlightBridge.png,FlightBridge.png $catalog obj\VersionInfo.cs src\AssemblyInfo.cs src\Core.cs src\Library.cs src\ActionCatalog.cs src\AutoMigration.cs src\MigrationTransaction.cs src\PlanApproval.cs src\Updater.cs src\AppLocalization.cs src\AutomaticApp.cs src\App.cs
 Compile 'App build'
 & $compiler /nologo /target:exe /out:dist\CoreTests.exe /r:System.Core.dll /r:System.Xml.Linq.dll $catalog src\Core.cs src\ActionCatalog.cs src\Library.cs tests\CoreTests.cs
 Compile 'Core test build'; Test '.\dist\CoreTests.exe'
 & $compiler /nologo /target:exe /out:dist\AutoMigrationTests.exe /r:System.Core.dll /r:System.Xml.Linq.dll $catalog obj\VersionInfo.cs src\Core.cs src\ActionCatalog.cs src\AutoMigration.cs src\MigrationTransaction.cs tests\AutoMigrationTests.cs
 Compile 'Automatic migration test build'; Test '.\dist\AutoMigrationTests.exe'
 & $compiler /nologo /target:exe /out:dist\FixesTests.exe /r:System.Core.dll /r:System.Xml.Linq.dll /r:System.Web.Extensions.dll $catalog obj\VersionInfo.cs src\Core.cs src\ActionCatalog.cs src\AutoMigration.cs src\MigrationTransaction.cs src\Updater.cs src\PlanApproval.cs tests\FixesTests.cs
 Compile '0.5.2 fixes test build'; Test '.\dist\FixesTests.exe'
 & $compiler /nologo /target:exe /out:dist\AppLocalizationTests.exe /r:System.Core.dll src\AppLocalization.cs tests\AppLocalizationTests.cs
 Compile 'App localization test build'; Test '.\dist\AppLocalizationTests.exe'
 & $compiler /nologo /target:exe /out:dist\FlightBridge-Diagnostics.exe /r:System.Core.dll /r:System.Xml.Linq.dll $catalog obj\VersionInfo.cs src\Core.cs src\ActionCatalog.cs src\AutoMigration.cs scripts\Diagnostic.cs
 Compile 'Diagnostics build'
 Sign-ReleaseFile '.\dist\FlightBridge.exe'
 & $compiler /nologo /target:winexe /win32manifest:obj\app.manifest /win32icon:src\FlightBridge.ico /optimize+ /out:dist\FlightBridge-Setup.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll /r:System.Xml.Linq.dll /r:System.Core.dll /resource:dist\FlightBridge.exe,FlightBridge.exe /resource:README.md,README.md /resource:src\SetupLanguages.xml,SetupLanguages.xml obj\VersionInfo.cs src\AssemblyInfo.cs src\SetupLocalization.cs src\AppLocalization.cs src\DeviceCheck.cs src\Setup.cs
 Compile 'Installer build'
 Sign-ReleaseFile '.\dist\FlightBridge-Setup.exe'
 & $compiler /nologo /target:exe /out:dist\DeviceCheckTests.exe /r:System.Management.dll /r:System.Xml.Linq.dll /r:System.Core.dll /resource:src\SetupLanguages.xml,SetupLanguages.xml src\SetupLocalization.cs src\DeviceCheck.cs tests\DeviceCheckTests.cs
 Compile 'Device test build'; Test '.\dist\DeviceCheckTests.exe'
 & .\tests\InstallerTests.ps1
} finally { Pop-Location }

# Release folder with stable file names: the in-app updater looks for FlightBridge-Setup.exe and SHA256.txt.
$release = Join-Path $distRoot 'release'
$developer = Join-Path $distRoot 'developer'
New-Item -ItemType Directory -Force -Path $release, $developer | Out-Null
Copy-Item -LiteralPath (Join-Path $distRoot 'FlightBridge-Setup.exe') -Destination $release
Copy-Item -LiteralPath (Join-Path $distRoot 'FlightBridge.exe') -Destination $release
$portable = Join-Path $obj 'portable'
if (Test-Path -LiteralPath $portable) { Remove-Item -LiteralPath $portable -Recurse -Force }
New-Item -ItemType Directory -Force $portable | Out-Null
Copy-Item -LiteralPath (Join-Path $distRoot 'FlightBridge.exe'), (Join-Path $PSScriptRoot 'README.md') -Destination $portable
Compress-Archive -Path (Join-Path $portable '*') -DestinationPath (Join-Path $release 'FlightBridge-portable.zip') -Force
Get-FileHash -LiteralPath (Join-Path $release 'FlightBridge-Setup.exe'), (Join-Path $release 'FlightBridge.exe'), (Join-Path $release 'FlightBridge-portable.zip') -Algorithm SHA256 |
 ForEach-Object { '{0}  {1}' -f $_.Hash, (Split-Path $_.Path -Leaf) } | Set-Content -LiteralPath (Join-Path $release 'SHA256.txt') -Encoding ASCII
foreach ($name in @('CoreTests.exe','AutoMigrationTests.exe','FixesTests.exe','AppLocalizationTests.exe','DeviceCheckTests.exe','FlightBridge-Diagnostics.exe')) {
 $source = Join-Path $distRoot $name; if (Test-Path -LiteralPath $source) { Move-Item -LiteralPath $source -Destination (Join-Path $developer $name) -Force }
}
Get-Content -LiteralPath (Join-Path $release 'SHA256.txt')
Write-Output "Flight Bridge $version built: dist\release"
