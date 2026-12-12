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

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static unsafe MiResult CountingClose(MI_Application* application)
    {
        s_closeCalls++;
        application->Ft = s_realTable;
        return s_realTable->Close(application);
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
