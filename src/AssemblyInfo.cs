using System.Reflection;
using System.Runtime.Versioning;

[assembly: AssemblyTitle("iRbackup")]
[assembly: AssemblyProduct("iRbackup")]
[assembly: AssemblyVersion(IRacingBackup.AppInfo.Version)]
[assembly: AssemblyFileVersion(IRacingBackup.AppInfo.Version)]
// Ohne diese Angabe behandelt .NET lange Pfade und \\?\ nach alten Regeln.
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
