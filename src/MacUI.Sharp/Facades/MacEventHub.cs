using System.Threading;

namespace MacUI.Sharp.Facades;

/// <summary>
/// Lightweight AntdUI <c>EventHub</c>-inspired strongly typed publish/subscribe message bus
/// for decoupled communication between pages, panels, toolbar commands, and background services.
/// Thread-safe and snapshot-safe so handlers may freely subscribe or unsubscribe during <see cref="Publish{TMessage}"/>.
/// </summary>
public static class MacEventHub
{
    private static readonly object Sync = new();
    private static readonly Dictionary<Type, List<Subscription>> Channels = new();

    /// <summary>
    /// Subscribes <paramref name="handler"/> to messages of type <typeparamref name="TMessage"/>.
    /// Dispose the returned handle to unsubscribe.
    /// </summary>
    public static IDisposable Subscribe<TMessage>(Action<TMessage> handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        return AddSubscription(typeof(TMessage), handler, once: false);
    }

    /// <summary>
    /// Subscribes <paramref name="handler"/> to receive at most one message of type <typeparamref name="TMessage"/>,
    /// automatically unsubscribing before invocation. Dispose the returned handle to cancel early.
    /// </summary>
    public static IDisposable SubscribeOnce<TMessage>(Action<TMessage> handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        return AddSubscription(typeof(TMessage), handler, once: true);
    }

    /// <summary>
    /// Publishes <paramref name="message"/> synchronously to all active subscribers of <typeparamref name="TMessage"/>.
    /// Uses a snapshot taken under lock so handlers can safely subscribe or unsubscribe mid-dispatch.
    /// </summary>
    public static void Publish<TMessage>(TMessage message)
    {
        Subscription[]? snapshot = null;
        Type messageType = typeof(TMessage);

        lock (Sync)
        {
            if (!Channels.TryGetValue(messageType, out List<Subscription>? list) || list.Count == 0)
                return;

            snapshot = list.ToArray();

            // Remove one-shot subscribers atomically before releasing the lock so re-entrant publishes never double-fire them
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Once)
                    list.RemoveAt(i);
            }

            if (list.Count == 0)
                Channels.Remove(messageType);
        }

        for (int i = 0; i < snapshot.Length; i++)
        {
            Subscription sub = snapshot[i];
            if (sub.IsDisposed)
                continue;

            if (sub.Once && !sub.TryMarkFired())
                continue;

            ((Action<TMessage>)sub.Handler)(message);
        }
    }

    /// <summary>
    /// Returns the number of currently active subscribers for <typeparamref name="TMessage"/>.
    /// </summary>
    public static int SubscriberCount<TMessage>()
    {
        lock (Sync)
        {
            return Channels.TryGetValue(typeof(TMessage), out List<Subscription>? list)
                ? list.Count
                : 0;
        }
    }

    /// <summary>
    /// Removes all active subscribers for <typeparamref name="TMessage"/>.
    /// </summary>
    public static void Clear<TMessage>()
    {
        lock (Sync)
        {
            Type key = typeof(TMessage);
            if (Channels.TryGetValue(key, out List<Subscription>? list))
            {
                for (int i = 0; i < list.Count; i++)
                    list[i].MarkDisposed();

                Channels.Remove(key);
            }
        }
    }

    /// <summary>
    /// Removes all active subscribers across all message types.
    /// </summary>
    public static void Clear()
    {
        lock (Sync)
        {
            foreach (List<Subscription> list in Channels.Values)
            {
                for (int i = 0; i < list.Count; i++)
                    list[i].MarkDisposed();
            }

            Channels.Clear();
        }
    }

    private static IDisposable AddSubscription(Type messageType, Delegate handler, bool once)
    {
        var sub = new Subscription(messageType, handler, once);
        lock (Sync)
        {
            if (!Channels.TryGetValue(messageType, out List<Subscription>? list))
            {
                list = new List<Subscription>();
                Channels[messageType] = list;
            }

            list.Add(sub);
        }

        return sub;
    }

    private static void RemoveSubscription(Subscription sub)
    {
        lock (Sync)
        {
            if (!Channels.TryGetValue(sub.MessageType, out List<Subscription>? list))
                return;

            list.Remove(sub);
            if (list.Count == 0)
                Channels.Remove(sub.MessageType);
        }
    }

    private sealed class Subscription : IDisposable
    {
        private int _disposed;
        private int _fired;

        public Subscription(Type messageType, Delegate handler, bool once)
        {
            MessageType = messageType;
            Handler = handler;
            Once = once;
        }

        public Type MessageType { get; }
        public Delegate Handler { get; }
        public bool Once { get; }
        public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

        public bool TryMarkFired() => Interlocked.Exchange(ref _fired, 1) == 0;

        public void MarkDisposed() => Interlocked.Exchange(ref _disposed, 1);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                RemoveSubscription(this);
        }
    }
}
