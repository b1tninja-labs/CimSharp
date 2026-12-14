using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NativeCim.Interop;
using Xunit;
using Xunit.Abstractions;

namespace NativeCim.Tests;

/// <summary>MI_Result names, and the extended error that the real Mi.dll attaches to a failure. Read-only.</summary>
public class MiResultTests(ITestOutputHelper output)
{
    // MI_Result as mi.h of Windows SDK 10.0.26100.0 defines it (line 379), pinned so the test needs no SDK.
    private static readonly (uint Value, string Name)[] HeaderCodes =
    [
        (0, "Ok"), (1, "Failed"), (2, "AccessDenied"), (3, "InvalidNamespace"), (4, "InvalidParameter"),
        (5, "InvalidClass"), (6, "NotFound"), (7, "NotSupported"), (8, "ClassHasChildren"),
        (9, "ClassHasInstances"), (10, "InvalidSuperclass"), (11, "AlreadyExists"), (12, "NoSuchProperty"),
        (13, "TypeMismatch"), (14, "QueryLanguageNotSupported"), (15, "InvalidQuery"), (16, "MethodNotAvailable"),
        (17, "MethodNotFound"), (20, "NamespaceNotEmpty"), (21, "InvalidEnumerationContext"),
        (22, "InvalidOperationTimeout"), (23, "PullHasBeenAbandoned"), (24, "PullCannotBeAbandoned"),
        (25, "FilteredEnumerationNotSupported"), (26, "ContinuationOnErrorNotSupported"),
        (27, "ServerLimitsExceeded"), (28, "ServerIsShuttingDown"),
    ];

    [Fact]
    public void EveryHeaderResultCodeIsNamed()
    {
        Assert.Equal(HeaderCodes, Enum.GetValues<MiResult>().Select(r => ((uint)r, r.ToString())));

        foreach (var (value, name) in HeaderCodes)
        {
            var ex = new MiException((MiResult)value, "x");
            Assert.Equal($"x (MI_Result {value} {name})", ex.Message);
            Assert.Null(ex.ExtendedError);
        }

        // The other half of the row: the instance MI returns with a failure is on the exception, on each path.
        QueryFailure_CarriesTheExtendedErrorFromMiDll();
        InvokeFailure_CarriesTheExtendedErrorFromMiDll();
        SubscribeFailure_CarriesTheExtendedErrorFromMiDll();
        FailedGetInstanceCall_ThrowsWithItsCodeAndCompletionDetails();
    }

    [Fact]
    public unsafe void FailedGetInstanceCall_ThrowsWithItsCodeAndCompletionDetails()
    {
        // MI_Operation_GetInstance itself failing, not an operation that ends in an error. The real Mi.dll
        // cannot be made to do that on demand, so the operation is a hand-built one with its own function table.
        using var app = MiApplication.Initialize();
        using var details = app.NewInstance("NativeCim_FakeError");
        details.AddString("Message", "from completionDetails");
        MI_OperationFT table = default;
        table.GetInstance = &FailingGetInstance;
        MI_Operation operation = default;
        operation.Reserved1 = (ulong)(nint)details.Handle;
        operation.Ft = &table;
        var drain = typeof(MiSession).GetMethod("Drain", BindingFlags.NonPublic | BindingFlags.Static)!;
        Action<nint> onInstance = _ => Assert.Fail("a failed call delivers no instance");

        object?[] arguments = [Pointer.Box(&operation, typeof(MI_Operation*)), "Fake query", onInstance];

        var thrown = Assert.Throws<TargetInvocationException>(() => drain.Invoke(null, arguments));

        var ex = Assert.IsType<MiException>(thrown.InnerException);
        Assert.Equal(MiResult.ServerIsShuttingDown, ex.Result);
        Assert.StartsWith("Fake query: MI_Operation_GetInstance failed", ex.Message);
        Assert.Equal("from completionDetails", ex.ExtendedError?["Message"]);
    }

    // Reports "no more results, all fine" in the out parameters, so only the call's own result says it failed.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe MiResult FailingGetInstance(
        MI_Operation* operation, MI_Instance** instance, byte* moreResults, MiResult* result, char** errorMessage, MI_Instance** completionDetails)
    {
        *instance = null;
        *moreResults = 0;
        *result = MiResult.Ok;
        *errorMessage = null;
        *completionDetails = (MI_Instance*)(nint)operation->Reserved1;
        return MiResult.ServerIsShuttingDown;
    }

    [Fact]
    public void QueryFailure_CarriesTheExtendedErrorFromMiDll()
    {
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        var ex = Assert.Throws<MiException>(() => session.QueryInstances("root/cimv2", "SELECT * FROM NoSuchClass_NativeCim"));

        AssertExtendedError(ex);
    }

    [Fact]
    public void InvokeFailure_CarriesTheExtendedErrorFromMiDll()
    {
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        var ex = Assert.Throws<MiException>(() => session.InvokeStatic("root/default", "StdRegProv", "NoSuchMethod_NativeCim", null));

        AssertExtendedError(ex);
    }

    [Fact]
    public void SubscribeFailure_CarriesTheExtendedErrorFromMiDll()
    {
        // No "using": see the remarks on MiSubscribeTests.
        var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        var errors = new System.Collections.Concurrent.BlockingCollection<Exception>();

        var subscription = session.Subscribe("root/cimv2", "WQL", "SELECT * FROM NoSuchClass_NativeCim", _ => { }, errors.Add);

        Assert.True(errors.TryTake(out var error, TimeSpan.FromSeconds(30)), "the subscription did not report an error");
        AssertExtendedError(Assert.IsType<MiException>(error));
        Bounded.Dispose(subscription);
        Bounded.Dispose(session);
        Bounded.Dispose(app);
    }

    [Fact]
    public unsafe void OwnedExtendedError_IsCopiedBeforeItIsDeleted()
    {
        // What the MI_Application_InitializeV1 and NewSession failure paths do with their extendedError. Neither
        // can be made to return one through the public API, so a client-side instance stands in.
        using var app = MiApplication.Initialize();
        var owned = app.NewInstance("NativeCim_FakeError");
        owned.AddString("Message", "kept after delete");

        var copy = MiInterop.TakeInstance(owned.Handle); // deletes the native instance: do not dispose it again

        Assert.Equal("NativeCim_FakeError", copy!.ClassName);
        Assert.Equal("kept after delete", copy["Message"]);
        Assert.Null(MiInterop.TakeInstance(null));
    }

    // Not a skip when it is missing: these failures carry one, and a skip would hide dropping it.
    // The copy must still be readable after the operation, and its native instance, are gone.
    private void AssertExtendedError(MiException ex)
    {
        output.WriteLine(ex.Message);
        var error = Assert.IsType<CimInstance>(ex.ExtendedError);
        Assert.NotEmpty(error.ClassName);
        Assert.NotEmpty(error.Properties);
        output.WriteLine($"{error.ClassName}: {string.Join("; ", error.Properties.Where(p => p.Value is not null).Select(p => $"{p.Key}={p.Value}"))}");
    }
}
