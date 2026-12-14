using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NativeCim.Interop;
using Xunit;

namespace NativeCim.Tests;

public class MiApplicationTests
{
    private static unsafe MI_ApplicationFT* s_realTable;
    private static int s_closeCalls;
    private static unsafe MI_Instance* s_sessionError;
    private static MiResult s_sessionResult;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe MiResult CountingClose(MI_Application* application)
    {
        s_closeCalls++;
        application->Ft = s_realTable;
        return s_realTable->Close(application);
    }

    // Stands in for NewSession: returns the chosen result and error instance, and leaves the session without a table.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe MiResult FailingNewSession(
        MI_Application* application, char* protocol, char* destination, void* options, void* callbacks,
        MI_Instance** extendedError, MI_Session* session)
    {
        *extendedError = s_sessionError;
        return s_sessionResult;
    }

    // The real Mi.dll opens every local session, so the failure is put in a copy of the function table. Nothing
    // reaches Mi.dll through the copy, and the real table is back before anything else uses the handle.
    private static unsafe MiException NewSessionFailure(MiApplication app, MiResult result, MI_Instance* error)
    {
        var field = typeof(MiApplication).GetField("_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var handle = (MI_Application*)Pointer.Unbox(field.GetValue(app)!);
        var real = handle->Ft;
        var failing = *real;
        failing.NewSession = &FailingNewSession;
        s_sessionResult = result;
        s_sessionError = error;
        handle->Ft = &failing;
        try
        {
            return Assert.Throws<MiException>(() => app.NewLocalSession());
        }
        finally
        {
            handle->Ft = real;
        }
    }

    [Fact]
    public unsafe void NewLocalSession_Failure_ThrowsWithTheResultAndExtendedError()
    {
        using var app = MiApplication.Initialize();
        using var template = app.NewInstance("Test_Error");
        template.AddString("Message", "refused");
        MI_Instance* error = null; // a clone, because NewLocalSession takes ownership and deletes it
        Assert.Equal(MiResult.Ok, template.Handle->Ft->Clone(template.Handle, &error));

        var failed = NewSessionFailure(app, MiResult.AccessDenied, error);

        Assert.Equal(MiResult.AccessDenied, failed.Result);
        Assert.Contains("MI_Application_NewSession", failed.Message);
        Assert.Equal("Test_Error", failed.ExtendedError?.ClassName);
        Assert.Equal("refused", failed.ExtendedError!["Message"]);

        // Ok with no session table is a failure too, and must not be reported as Ok.
        var empty = NewSessionFailure(app, MiResult.Ok, null);

        Assert.Equal(MiResult.Failed, empty.Result);
        Assert.Null(empty.ExtendedError);

        using var session = app.NewLocalSession(); // the application still works
    }

    [Fact]
    public unsafe void StructLayout_MatchesMiH()
    {
        // struct _MI_Application { MI_Uint64; ptrdiff_t; const MI_ApplicationFT*; } on x64.
        Assert.Equal(24, sizeof(MI_Application));
        Assert.Equal(16, (int)Marshal.OffsetOf<MI_Application>(nameof(MI_Application.Ft)));
    }

    [Fact]
    public unsafe void InitializeAndClose_Succeed()
    {
        // Calls the real Mi.dll. Read-only: no session is opened.
        using var app = MiApplication.Initialize("nativecim/tests/0.0.1");
        Assert.True(app.IsOpen);

        // A successful result alone does not show that MI_Application_Close ran, so put a counting entry in a copy
        // of the function table. It restores the real table before forwarding, so Mi.dll never sees the copy.
        var field = typeof(MiApplication).GetField("_handle", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var handle = (MI_Application*)Pointer.Unbox(field.GetValue(app)!);
        s_realTable = handle->Ft;
        s_closeCalls = 0;
        var counting = *s_realTable;
        counting.Close = &CountingClose;
        handle->Ft = &counting;

        Assert.Equal(MiResult.Ok, app.Close());
        Assert.Equal(1, s_closeCalls);
        Assert.False(app.IsOpen);

        // Closing again is Ok and calls nothing.
        Assert.Equal(MiResult.Ok, app.Close());
        Assert.Equal(1, s_closeCalls);
    }

    [Fact]
    public void Close_IsIdempotent()
    {
        var app = MiApplication.Initialize();
        Assert.Equal(MiResult.Ok, app.Close());
        Assert.Equal(MiResult.Ok, app.Close());
    }
}
