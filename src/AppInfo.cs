using System;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;

[assembly: AssemblyTitle(AppInfo.Name)]
[assembly: AssemblyProduct(AppInfo.Name)]
[assembly: AssemblyCompany("PyNoki")]
[assembly: AssemblyVersion(AppInfo.Version + ".0")]
[assembly: AssemblyFileVersion(AppInfo.Version + ".0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

internal static class AppInfo
{
    internal const string Name = "Poe2 Overlay";
    internal const string Version = "1.10.0";
    internal const string Repository = "https://github.com/PyNoki/Poe2-Overlay";
    internal const string UserAgent = "Poe2Overlay/" + Version + " (Windows; contact: " + Repository + ")";
    internal static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Poe2Overlay");
    internal static readonly string SettingsPath = Path.Combine(DataDirectory, "settings.xml");
}
