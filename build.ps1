# Führt die Tests aus und erzeugt danach dist\iRbackup.exe.
# Braucht nur Windows 11: Der Compiler gehört zum enthaltenen .NET Framework.
param([switch]$TestsOnly)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.IO.Compression.dll',
    'System.IO.Compression.FileSystem.dll', 'System.Web.Extensions.dll', 'System.Security.dll' | ForEach-Object { "/r:$_" }
$common = @('/nologo', '/utf8output', '/codepage:65001', '/warn:4', '/warnaserror+', '/optimize+', '/platform:anycpu') + $refs
New-Item -ItemType Directory -Force "$root\obj", "$root\dist" | Out-Null

$core = 'AssemblyInfo', 'Language', 'Model', 'Catalog', 'FileSystem', 'InstalledApps', 'LiveryFilter', 'Vault', 'BackupEngine', 'RestoreEngine', 'AppSettings', 'Inspector', 'SoftwareList', 'ProfileExport' | ForEach-Object { "$root\src\$_.cs" }
& $csc @common /target:exe "/out:$root\obj\Tests.exe" @core "$root\tests\Tests.cs"
if ($LASTEXITCODE) { throw 'Tests lassen sich nicht übersetzen.' }
& "$root\obj\Tests.exe"
if ($LASTEXITCODE) { throw 'Tests fehlgeschlagen, es wurde keine EXE erzeugt.' }
if ($TestsOnly) { return }

$ui = 'Dialogs', 'MainForm', 'Program' | ForEach-Object { "$root\src\$_.cs" }
& $csc @common /target:winexe "/win32manifest:$root\src\app.manifest" "/win32icon:$root\src\app.ico" "/out:$root\dist\iRbackup.exe" @core @ui
if ($LASTEXITCODE) { throw 'Die EXE lässt sich nicht übersetzen.' }
$exe = Get-Item "$root\dist\iRbackup.exe"
'{0}  {1:N0} KB  SHA256 {2}' -f $exe.FullName, ($exe.Length / 1KB), (Get-FileHash $exe.FullName).Hash
