using NativeCim.Interop;
using Xunit;

namespace NativeCim.Tests;

/// <summary>
/// Slot offsets and sizes of the Interop structs against mi.h (Windows SDK 10.0.26100.0), x64: every function
/// table entry is pointer-sized, so slot n is at 8 * n. The slot numbers are counted from the header's tables
/// (_MI_InstanceFT line 3107, _MI_ApplicationFT 6042, _MI_SessionFT 6146, _MI_OperationFT 6301).
/// </summary>
public class MiLayoutTests
{
    private static unsafe int Offset(void* start, void* field) => (int)((byte*)field - (byte*)start);

    [Fact]
    public unsafe void InstanceFT_SlotsFollowTheHeaderOrder()
    {
        MI_InstanceFT t = default;
        // Clone, Destruct, Delete, IsA, GetClassName, SetNameSpace, GetNameSpace, GetElementCount, AddElement,
        // SetElement, SetElementAt, GetElement, GetElementAt.
        Assert.Equal(0 * 8, Offset(&t, &t.Clone));
        Assert.Equal(1 * 8, Offset(&t, &t.Destruct));
        Assert.Equal(2 * 8, Offset(&t, &t.Delete));
        Assert.Equal(3 * 8, Offset(&t, &t.IsA));
        Assert.Equal(4 * 8, Offset(&t, &t.GetClassName));
        Assert.Equal(5 * 8, Offset(&t, &t.SetNameSpace));
        Assert.Equal(6 * 8, Offset(&t, &t.GetNameSpace));
        Assert.Equal(7 * 8, Offset(&t, &t.GetElementCount));
        Assert.Equal(8 * 8, Offset(&t, &t.AddElement));
        Assert.Equal(9 * 8, Offset(&t, &t.SetElement));
        Assert.Equal(10 * 8, Offset(&t, &t.SetElementAt));
        Assert.Equal(11 * 8, Offset(&t, &t.GetElement));
        Assert.Equal(12 * 8, Offset(&t, &t.GetElementAt));
        Assert.Equal(13 * 8, sizeof(MI_InstanceFT));
    }

    [Fact]
    public unsafe void Instance_FieldsFollowTheHeader()
    {
        // struct _MI_Instance { ft; classDecl; serverName; nameSpace; ptrdiff_t reserved[4]; } (line 3227).
        MI_Instance i = default;
        Assert.Equal(0, Offset(&i, &i.Ft));
        Assert.Equal(8, Offset(&i, &i.ClassDecl));
        Assert.Equal(16, Offset(&i, &i.ServerName));
        Assert.Equal(24, Offset(&i, &i.NameSpace));
        Assert.Equal(32, Offset(&i, &i.Reserved0));
        Assert.Equal(56, Offset(&i, &i.Reserved3));
        Assert.Equal(64, sizeof(MI_Instance));
    }

    [Fact]
    public unsafe void ApplicationFT_SlotsFollowTheHeaderOrder()
    {
        MI_ApplicationFT t = default;
        // Close, NewSession, NewHostedProvider, NewInstance, NewDestinationOptions, NewOperationOptions,
        // NewSubscriptionDeliveryOptions, NewSerializer.
        Assert.Equal(0 * 8, Offset(&t, &t.Close));
        Assert.Equal(1 * 8, Offset(&t, &t.NewSession));
        Assert.Equal(3 * 8, Offset(&t, &t.NewInstance));
        Assert.Equal(7 * 8, Offset(&t, &t.NewSerializer));
    }

    [Fact]
    public unsafe void SessionFT_SlotsFollowTheHeaderOrder()
    {
        MI_SessionFT t = default;
        // Close, GetApplication, GetInstance, ModifyInstance, CreateInstance, DeleteInstance, Invoke,
        // EnumerateInstances, QueryInstances, AssociatorInstances, ReferenceInstances, Subscribe.
        Assert.Equal(0 * 8, Offset(&t, &t.Close));
        Assert.Equal(6 * 8, Offset(&t, &t.Invoke));
        Assert.Equal(8 * 8, Offset(&t, &t.QueryInstances));
        Assert.Equal(11 * 8, Offset(&t, &t.Subscribe));
    }

    [Fact]
    public unsafe void OperationFT_SlotsFollowTheHeaderOrder()
    {
        MI_OperationFT t = default;
        // Close, Cancel, GetSession, GetInstance.
        Assert.Equal(0 * 8, Offset(&t, &t.Close));
        Assert.Equal(1 * 8, Offset(&t, &t.Cancel));
        Assert.Equal(3 * 8, Offset(&t, &t.GetInstance));
    }

    [Fact]
    public unsafe void SerializerAndClientFT_SlotsFollowTheHeaderOrder()
    {
        // _MI_SerializerFT: Close, SerializeClass, SerializeInstance (line 5926).
        MI_SerializerFT s = default;
        Assert.Equal(0 * 8, Offset(&s, &s.Close));
        Assert.Equal(2 * 8, Offset(&s, &s.SerializeInstance));

        // _MI_ClientFT_V1: applicationFT, sessionFT, operationFT, hostedProviderFT, serializerFT (line 6667).
        MI_ClientFT_V1 c = default;
        Assert.Equal(4 * 8, Offset(&c, &c.SerializerFT));

        // _MI_Serializer has two reserved fields and no ft (line 5914).
        Assert.Equal(16, sizeof(MI_Serializer));
    }

    [Fact]
    public unsafe void HandleStructs_AreReserved1Reserved2AndFt()
    {
        // Session, Operation and Application share { MI_Uint64; ptrdiff_t; const FT* } (lines 6557, 6575, 6592).
        MI_Session s = default;
        MI_Operation o = default;
        Assert.Equal(24, sizeof(MI_Session));
        Assert.Equal(16, Offset(&s, &s.Ft));
        Assert.Equal(24, sizeof(MI_Operation));
        Assert.Equal(16, Offset(&o, &o.Ft));
    }

    [Fact]
    public unsafe void OperationCallbacks_NineSlotsWithIndicationSeventh()
    {
        // callbackContext, promptUser, writeError, writeMessage, writeProgress, instanceResult, indicationResult,
        // classResult, streamedParameterResult (line 5575).
        MI_OperationCallbacks c = default;
        Assert.Equal(0, Offset(&c, &c.CallbackContext));
        Assert.Equal(5 * 8, Offset(&c, &c.InstanceResult));
        Assert.Equal(6 * 8, Offset(&c, &c.IndicationResult));
        Assert.Equal(8 * 8, Offset(&c, &c.StreamedParameterResult));
        Assert.Equal(9 * 8, sizeof(MI_OperationCallbacks));
    }

    [Fact]
    public unsafe void Value_ArrayIsDataPointerThenUInt32Size()
    {
        // union _MI_Value: every array member is { T* data; MI_Uint32 size; } (line 1053); MI_Datetime is 36 bytes.
        MI_Value v = default;
        Assert.Equal(0, Offset(&v, &v.ArrayData));
        Assert.Equal(8, Offset(&v, &v.ArraySize));
        Assert.True(sizeof(MI_Value) >= 40, "the real union is 40 bytes on x64 (36-byte datetime, 8-aligned)");
        Assert.Equal(36, sizeof(MI_Datetime));
    }

    [Fact]
    public void AddStringArray_NullElement_IsRejectedBeforeMiSeesIt()
    {
        // A null element became a null MI_Char* inside the array handed to MI_Instance_AddElement. MI accepted it and
        // MiApplication.SerializeInstance (ToCimXml) then crashed the process with an access violation (0xC0000005).
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();

        var thrown = Record.Exception(() => parameters.AddStringArray("Items", ["a", null!, "c"]));

        Assert.IsType<ArgumentNullException>(thrown);
        Assert.Empty(parameters.Snapshot().Properties);
    }

    [Fact]
    public void SecondConcurrentDispose_WaitsUntilTheHandlerHasStopped()
    {
        // The doc of Dispose: "After it returns the handler is not running". That holds for every caller.
        var inHandler = new ManualResetEventSlim();
        var releaseHandler = new ManualResetEventSlim();
        var cancelled = new ManualResetEventSlim();
        SubscriptionCore? core = null;
        core = new SubscriptionCore(
            _ =>
            {
                inHandler.Set();
                releaseHandler.Wait();
            },
            null,
            4,
            TimeSpan.FromSeconds(10),
            () =>
            {
                cancelled.Set();
                core!.Complete(MiResult.Ok, null);
            },
            () => { });
        core.Deliver(new CimInstance("Evt", new Dictionary<string, object?>()));
        Assert.True(inHandler.Wait(5000));

        var first = new Thread(core.Dispose) { IsBackground = true };
        first.Start();
        Assert.True(cancelled.Wait(5000)); // the first Dispose is under way and waits for the handler
        var second = new Thread(core.Dispose) { IsBackground = true };
        second.Start();

        var returnedEarly = second.Join(500);
        releaseHandler.Set();
        Assert.True(first.Join(5000));
        Assert.True(second.Join(5000));
        Assert.False(returnedEarly, "the second Dispose returned while the handler was still running");
    }
}
