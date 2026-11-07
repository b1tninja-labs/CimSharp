using System.Runtime.CompilerServices;
using NativeCim;

// Proves the MI entry point and function-table call work, including under NativeAOT.
Console.WriteLine($"NativeAOT: {!RuntimeFeature.IsDynamicCodeSupported}");

using var app = MiApplication.Initialize("nativecim/smoke/0.0.1");
Console.WriteLine($"MI_Application_InitializeV1: OK (open={app.IsOpen})");

var closeResult = app.Close();
Console.WriteLine($"MI_Application_Close: {closeResult}");

return closeResult == NativeCim.Interop.MiResult.Ok ? 0 : 1;
