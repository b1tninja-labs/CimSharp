using System.Runtime.InteropServices;
using NativeCim.Interop;
using Xunit;

namespace NativeCim.Tests;

public class MiApplicationTests
{
    [Fact]
    public unsafe void StructLayout_MatchesMiH()
    {
        // struct _MI_Application { MI_Uint64; ptrdiff_t; const MI_ApplicationFT*; } on x64.
        Assert.Equal(24, sizeof(MI_Application));
        Assert.Equal(16, (int)Marshal.OffsetOf<MI_Application>(nameof(MI_Application.Ft)));
    }

    [Fact]
    public void InitializeAndClose_Succeed()
    {
        // Calls the real Mi.dll. Read-only: no session is opened.
        using var app = MiApplication.Initialize("nativecim/tests/0.0.1");
        Assert.True(app.IsOpen);
        Assert.Equal(MiResult.Ok, app.Close());
        Assert.False(app.IsOpen);
    }

    [Fact]
    public void Close_IsIdempotent()
    {
        var app = MiApplication.Initialize();
        Assert.Equal(MiResult.Ok, app.Close());
        Assert.Equal(MiResult.Ok, app.Close());
    }
}
