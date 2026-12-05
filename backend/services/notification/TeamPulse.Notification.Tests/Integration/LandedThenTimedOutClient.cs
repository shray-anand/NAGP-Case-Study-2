using System.Reflection;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// A DynamoDB client whose chosen <c>UpdateItem</c> calls reach the table and then report a timeout,
/// as a busy DynamoDB Local does when it answers after the store's timeout: the write landed, but
/// the caller sees <c>store_unavailable</c>. Every other call goes straight to the real client.
/// </summary>
public class LandedThenTimedOutClient : DispatchProxy
{
    #region Constants and fields

    /// <summary>The real client.</summary>
    private IAmazonDynamoDB _inner = null!;

    /// <summary>The 1-based numbers of the <c>UpdateItem</c> calls that land and then time out.</summary>
    private HashSet<int> _timedOut = [];

    /// <summary>How many <c>UpdateItem</c> calls have been made.</summary>
    private int _updates;

    #endregion

    #region Public methods

    /// <summary>Wraps a client so the given <c>UpdateItem</c> calls (1-based) land and then time out.</summary>
    /// <param name="inner">The real client.</param>
    /// <param name="timedOutUpdates">The numbers of the calls that time out after landing.</param>
    /// <returns>The wrapping client.</returns>
    public static IAmazonDynamoDB Create(IAmazonDynamoDB inner, params int[] timedOutUpdates)
    {
        var client = Create<IAmazonDynamoDB, LandedThenTimedOutClient>();
        var proxy = (LandedThenTimedOutClient)(object)client;
        proxy._inner = inner;
        proxy._timedOut = [.. timedOutUpdates];
        return client;
    }

    #endregion

    #region Protected methods

    /// <summary>Forwards the call, failing the chosen updates after they have reached the table.</summary>
    /// <param name="targetMethod">The interface method called.</param>
    /// <param name="args">Its arguments.</param>
    /// <returns>The real client's answer, or a task that fails with a timeout after the write landed.</returns>
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        var result = targetMethod.Invoke(_inner, args);
        if (targetMethod.Name == nameof(IAmazonDynamoDB.UpdateItemAsync)
            && result is Task<UpdateItemResponse> update
            && _timedOut.Contains(Interlocked.Increment(ref _updates)))
        {
            return LandThenTimeOutAsync(update);
        }

        return result;
    }

    #endregion

    #region Private methods

    /// <summary>Waits for the write to land, then reports a timeout.</summary>
    private static async Task<UpdateItemResponse> LandThenTimeOutAsync(Task<UpdateItemResponse> update)
    {
        await update;
        throw new TaskCanceledException("The write landed after the store's timeout.");
    }

    #endregion
}
