using System.Runtime.CompilerServices;
using NativeCim;
using NativeCim.Interop;

// Proves the MI entry point, function-table calls and WQL queries work, including under NativeAOT.
// Read-only.
Console.WriteLine($"NativeAOT: {!RuntimeFeature.IsDynamicCodeSupported}");

using var app = MiApplication.Initialize("nativecim/smoke/0.0.1");
using var session = app.NewLocalSession();

var os = session.QueryInstances("root/cimv2", "SELECT Caption, Version FROM Win32_OperatingSystem")[0];
Console.WriteLine($"Win32_OperatingSystem: {os["Caption"]} {os["Version"]}");

try
{
    var systems = session.QueryInstances(
        "root/virtualization/v2",
        "SELECT Name, ElementName, EnabledState, Caption FROM Msvm_ComputerSystem");
    Console.WriteLine($"Msvm_ComputerSystem: {systems.Count} instance(s)");
    foreach (var cs in systems)
    {
        Console.WriteLine($"  {cs["ElementName"]}  enabledState={cs["EnabledState"]}  caption={cs["Caption"]}");
    }
}
catch (MiException ex) when (ex.Result is MiResult.AccessDenied or MiResult.InvalidNamespace or MiResult.NotFound)
{
    Console.WriteLine($"Msvm_ComputerSystem: not accessible ({ex.Message})");
}

session.Close();
var closeResult = app.Close();
Console.WriteLine($"MI_Application_Close: {closeResult}");
return closeResult == MiResult.Ok ? 0 : 1;
