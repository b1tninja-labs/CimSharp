using System.Runtime.ExceptionServices;
using Xunit;

namespace NativeCim.Tests;

/// <summary>For calls that a regression would block for ever: the test then fails by assertion instead of hanging.</summary>
internal static class Bounded
{
    /// <summary>True if the action returned within the limit. If not, its background thread is abandoned.</summary>
    public static bool Returns(Action action, TimeSpan limit)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        })
        { IsBackground = true };
        thread.Start();
        var returned = thread.Join(limit);
        if (returned)
        {
            failure?.Throw();
        }

        return returned;
    }

    /// <summary>Disposes, and fails the test if that has not returned after 15 seconds.</summary>
    public static void Dispose(IDisposable target) =>
        Assert.True(Returns(target.Dispose, TimeSpan.FromSeconds(15)), $"{target.GetType().Name}.Dispose did not return");
}
