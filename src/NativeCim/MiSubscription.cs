using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NativeCim.Interop;

namespace NativeCim;

/// <summary>Limits for <see cref="MiSession.Subscribe"/>.</summary>
public sealed class MiSubscribeOptions
{
    /// <summary>
    /// Most indications that may wait for the handler. When the handler is slower than the provider and this
    /// many are queued, newer indications are dropped (never the native thread blocked) and counted in
    /// <see cref="MiSubscription.DroppedCount"/>. Default 1024.
    /// </summary>
    public int QueueCapacity { get; init; } = 1024;

    /// <summary>
    /// How long <see cref="MiSubscription.Dispose"/> waits for the final callback after cancelling. If it
    /// does not arrive in time the native context is left in place rather than freed under a live callback, and is
    /// freed when the callback does arrive. Until then, closing the session blocks.
    /// Default 30 seconds. <see cref="Timeout.InfiniteTimeSpan"/> waits without limit; other negative values and
    /// values above <see cref="int.MaxValue"/> milliseconds are rejected by <see cref="MiSession.Subscribe"/>.
    /// </summary>
    public TimeSpan CancelTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// The managed half of a subscription: a bounded queue, a dispatcher thread that runs the handler, and the
/// cancel-then-wait-then-free shutdown order. It knows nothing about native handles; the native side feeds
/// it through <see cref="Deliver"/> and <see cref="Complete"/> and supplies the cancel and release actions,
/// so the lifetime logic can be tested without MI.
/// </summary>
internal sealed class SubscriptionCore : IDisposable
{
    private readonly Action<CimInstance> _handler;
    private readonly Action<Exception>? _onError;
    private readonly int _capacity;
    private readonly TimeSpan _cancelTimeout;
    private readonly Action _cancel;
    private readonly Action _release;
    private readonly Queue<CimInstance> _queue = new();
    private readonly object _gate = new();
    private readonly ManualResetEventSlim _finalSeen = new(false);
    private readonly ManualResetEventSlim _disposed = new(false);
    private readonly TaskCompletionSource<MiResult> _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _dispatcher;
    private bool _final;
    private MiResult _finalResult;
    private string? _finalMessage;
    private CimInstance? _finalExtendedError;
    private bool _stop;
    private bool _abandoned;
    private int _disposeStarted;
    private long _dropped;
    private long _delivered;
    private long _handlerFaults;

    public SubscriptionCore(
        Action<CimInstance> handler,
        Action<Exception>? onError,
        int capacity,
        TimeSpan cancelTimeout,
        Action cancel,
        Action release)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        // Dispose passes this to a wait that rejects other values, and by then it is too late to throw.
        if (cancelTimeout != Timeout.InfiniteTimeSpan)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(cancelTimeout, TimeSpan.Zero);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(cancelTimeout, TimeSpan.FromMilliseconds(int.MaxValue));
        }

        _handler = handler;
        _onError = onError;
        _capacity = capacity;
        _cancelTimeout = cancelTimeout;
        _cancel = cancel;
        _release = release;
        _dispatcher = new Thread(Dispatch) { IsBackground = true, Name = "NativeCim.MiSubscription" };
        _dispatcher.Start();
    }

    public long DroppedCount => Interlocked.Read(ref _dropped);

    public long DeliveredCount => Interlocked.Read(ref _delivered);

    public long HandlerFaultCount => Interlocked.Read(ref _handlerFaults);

    public Task<MiResult> Completed => _completed.Task;

    /// <summary>True when Dispose gave up waiting for the final callback; a late one still releases the context.</summary>
    public bool Leaked { get; private set; }

    public bool IsDispatcherThread => Thread.CurrentThread == _dispatcher;

    /// <summary>Called from the native thread with an already-copied snapshot. Never blocks, never throws.</summary>
    public void Deliver(CimInstance instance)
    {
        lock (_gate)
        {
            if (_stop || _final)
            {
                return;
            }

            if (_queue.Count >= _capacity)
            {
                Interlocked.Increment(ref _dropped);
                return;
            }

            _queue.Enqueue(instance);
            Monitor.Pulse(_gate);
        }
    }

    /// <summary>
    /// Called from the native thread for the final callback (moreResults == false). Must be the last
    /// thing the callback does with managed state that Dispose may free.
    /// </summary>
    public void Complete(MiResult result, string? message, CimInstance? extendedError = null)
    {
        var releaseLate = false;
        lock (_gate)
        {
            if (!_final)
            {
                _final = true;
                _finalResult = result;
                _finalMessage = message;
                _finalExtendedError = extendedError;
                releaseLate = _abandoned;
                Monitor.Pulse(_gate);
            }
        }

        _finalSeen.Set();

        if (releaseLate)
        {
            // Dispose stopped waiting, so the release is ours. An operation left open blocks MI_Session_Close for
            // ever. Not on this thread: it is MI's, still inside the operation's callback.
            ThreadPool.QueueUserWorkItem(static core => ((SubscriptionCore)core!).Release(), this);
        }
    }

    private void Release()
    {
        try
        {
            _release();
        }
        catch
        {
            // Releasing is best effort.
        }
    }

    private void Dispatch()
    {
        while (true)
        {
            CimInstance? item = null;
            bool finish = false;
            MiResult result = default;
            string? message = null;
            CimInstance? extendedError = null;
            lock (_gate)
            {
                while (_queue.Count == 0 && !_final && !_stop)
                {
                    Monitor.Wait(_gate);
                }

                if (_stop)
                {
                    break;
                }

                if (_queue.Count > 0)
                {
                    item = _queue.Dequeue();
                }
                else
                {
                    finish = true;
                    result = _finalResult;
                    message = _finalMessage;
                    extendedError = _finalExtendedError;
                }
            }

            if (item is not null)
            {
                try
                {
                    _handler(item);
                    Interlocked.Increment(ref _delivered);
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref _handlerFaults);
                    RaiseError(ex);
                }

                continue;
            }

            if (finish)
            {
                if (result != MiResult.Ok && Volatile.Read(ref _disposeStarted) == 0)
                {
                    RaiseError(new MiException(result, $"Subscription ended: {message ?? "no message"}", extendedError));
                }

                _completed.TrySetResult(result);
                return;
            }
        }

        _completed.TrySetResult(MiResult.Ok);
    }

    private void RaiseError(Exception ex)
    {
        try
        {
            _onError?.Invoke(ex);
        }
        catch
        {
            // The error callback is the last resort; nothing further can be done with its failure.
        }
    }

    /// <summary>
    /// Cancels, waits for the final callback, only then releases native state, and stops the dispatcher.
    /// After it returns the handler is not running and will not run again (unless called from the handler
    /// itself, where the in-flight call finishes first). A concurrent second call waits for the first.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
        {
            // A concurrent caller waits for the first one, so the handler has stopped when any Dispose returns.
            // The handler itself cannot wait: the first Dispose is joining its thread.
            if (!IsDispatcherThread)
            {
                _disposed.Wait();
            }

            return;
        }

        try
        {
            DisposeCore();
        }
        finally
        {
            _disposed.Set();
        }
    }

    private void DisposeCore()
    {
        // Stop handing out work first so nothing new reaches the handler while shutting down.
        lock (_gate)
        {
            _stop = true;
            _queue.Clear();
            Monitor.PulseAll(_gate);
        }

        try
        {
            _cancel();
        }
        catch
        {
            // Cancel can fail if the operation already completed; the wait below decides what is safe.
        }

        _finalSeen.Wait(_cancelTimeout);
        bool final;
        lock (_gate)
        {
            // Exactly one side releases: this thread if the final callback is in, otherwise Complete.
            final = _final;
            _abandoned = !final;
        }

        if (final)
        {
            Release();
        }
        else
        {
            Leaked = true;
        }

        if (!IsDispatcherThread)
        {
            _dispatcher.Join();
        }

        _completed.TrySetResult(MiResult.Ok);
    }
}

/// <summary>
/// A live indication subscription. Dispose cancels it, waits for the provider's final callback, and only
/// then frees the native context. Indications run on a dedicated managed thread, one at a time, in order.
/// </summary>
public sealed unsafe class MiSubscription : IDisposable
{
    private readonly MiSession _session;
    private SubscriptionCore? _core;
    private MI_Operation* _operation;
    private MI_OperationCallbacks* _callbacks;
    private GCHandle _context;

    internal MiSubscription(MiSession session)
    {
        _session = session;
    }

    /// <summary>Starts the native operation. Called once by <see cref="MiSession.Subscribe"/>.</summary>
    internal void Start(
        MI_Session* session,
        string namespaceName,
        string dialect,
        string query,
        Action<CimInstance> handler,
        Action<Exception>? onError,
        MiSubscribeOptions options)
    {
        // The core validates the options and may throw, so it comes before anything native is allocated.
        _core = new SubscriptionCore(handler, onError, options.QueueCapacity, options.CancelTimeout, CancelNative, ReleaseNative);
        _operation = (MI_Operation*)NativeMemory.AllocZeroed((nuint)sizeof(MI_Operation));
        _callbacks = (MI_OperationCallbacks*)NativeMemory.AllocZeroed((nuint)sizeof(MI_OperationCallbacks));
        _context = GCHandle.Alloc(_core);
        _callbacks->CallbackContext = (void*)GCHandle.ToIntPtr(_context);
        _callbacks->IndicationResult = &OnIndication;

        fixed (char* ns = namespaceName)
        fixed (char* dlg = dialect)
        fixed (char* q = query)
        {
            session->Ft->Subscribe(session, 0, null, ns, dlg, q, null, _callbacks, _operation);
        }

        if (_operation->Ft == null)
        {
            // Nothing was started, so no callback can ever arrive: free directly.
            var core = _core;
            _core = null;
            core.Complete(MiResult.Failed, "no operation returned");
            core.Dispose();
            throw new MiException(MiResult.Failed, $"Subscribe in {namespaceName}: no operation returned");
        }
    }

    /// <summary>Indications dropped because the handler fell behind (see <see cref="MiSubscribeOptions.QueueCapacity"/>).</summary>
    public long DroppedCount => _core?.DroppedCount ?? 0;

    /// <summary>Indications the handler has finished processing.</summary>
    public long DeliveredCount => _core?.DeliveredCount ?? 0;

    /// <summary>Handler calls that threw (each also reported to the error callback).</summary>
    public long HandlerFaultCount => _core?.HandlerFaultCount ?? 0;

    /// <summary>Completes with the provider's final result code when the subscription ends or is disposed.</summary>
    public Task<MiResult> Completed => _core?.Completed ?? Task.FromResult(MiResult.Ok);

    /// <summary>
    /// True if Dispose gave up waiting for the final callback and returned without freeing the native context.
    /// A callback that arrives later frees it.
    /// </summary>
    public bool Leaked => _core?.Leaked ?? false;

    private void CancelNative()
    {
        var operation = _operation;
        if (operation != null && operation->Ft != null)
        {
            operation->Ft->Cancel(operation, 0);
        }
    }

    // Runs only after the final callback was seen, so no native code can still use these.
    private void ReleaseNative()
    {
        var operation = _operation;
        _operation = null;
        if (operation != null)
        {
            if (operation->Ft != null)
            {
                operation->Ft->Close(operation);
            }

            NativeMemory.Free(operation);
        }

        if (_callbacks != null)
        {
            NativeMemory.Free(_callbacks);
            _callbacks = null;
        }

        if (_context.IsAllocated)
        {
            _context.Free();
        }
    }

    /// <summary>Cancels the subscription and waits for it to finish. Safe to call more than once.</summary>
    public void Dispose()
    {
        var core = _core;
        if (core is null)
        {
            return;
        }

        core.Dispose();
        _session.Forget(this);
    }

    /// <summary>
    /// The indication callback, reached from an MI worker thread. It copies the instance into a managed
    /// snapshot, acknowledges, and returns; it never lets an exception reach native code and never keeps
    /// the native pointers.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnIndication(
        MI_Operation* operation,
        void* context,
        MI_Instance* instance,
        char* bookmark,
        char* machineId,
        byte moreResults,
        MiResult resultCode,
        char* errorString,
        MI_Instance* errorDetails,
        delegate* unmanaged[Stdcall]<MI_Operation*, MiResult> acknowledge)
    {
        SubscriptionCore? core = null;
        try
        {
            core = GCHandle.FromIntPtr((nint)context).Target as SubscriptionCore;
            if (core is null)
            {
                return;
            }

            if (instance != null)
            {
                try
                {
                    core.Deliver(CimDecoder.Snapshot(instance));
                }
                catch
                {
                    // A snapshot that cannot be taken is skipped; the subscription carries on.
                }
            }

            var final = moreResults == 0;
            string? message = final ? MiInterop.ReadString(errorString) : null;
            var extendedError = final && resultCode != MiResult.Ok ? MiInterop.TrySnapshot(errorDetails) : null;

            // Instance, strings and details are valid only until the acknowledgement, so copy first (done above).
            if (acknowledge != null && operation != null)
            {
                acknowledge(operation);
            }

            if (final)
            {
                // Last touch of our state: after this Dispose may release the context.
                core.Complete(resultCode, message, extendedError);
            }
        }
        catch
        {
            // Never unwind into native code. If the final callback faulted before Complete, still unblock Dispose.
            if (moreResults == 0)
            {
                core?.Complete(resultCode, null);
            }
        }
    }
}
