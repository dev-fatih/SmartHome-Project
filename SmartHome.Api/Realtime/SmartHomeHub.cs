using System;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;

namespace SmartHome.Api.Realtime
{
    public sealed class SmartHomeSignalRHub : Hub
    {
    }

    public sealed class RealtimeBroadcaster
    {
        private readonly IHubContext<SmartHomeSignalRHub> _hubContext;
        private readonly ConcurrentDictionary<Guid, Channel<string>> _sseClients = new ConcurrentDictionary<Guid, Channel<string>>();

        public RealtimeBroadcaster(IHubContext<SmartHomeSignalRHub> hubContext)
        {
            _hubContext = hubContext;
        }

        public (Guid ClientId, ChannelReader<string> Reader) SubscribeSse()
        {
            Guid id = Guid.NewGuid();
            var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(32)
            {
                FullMode = BoundedChannelFullMode.DropOldest
            });
            _sseClients[id] = channel;
            return (id, channel.Reader);
        }

        public void UnsubscribeSse(Guid clientId)
        {
            if (_sseClients.TryRemove(clientId, out Channel<string>? channel))
            {
                channel.Writer.TryComplete();
            }
        }

        public async Task BroadcastStateChangedAsync(string reason, string? target = null, CancellationToken ct = default)
        {
            var payload = new
            {
                reason,
                target,
                timestampUtc = DateTime.UtcNow
            };

            string json = JsonSerializer.Serialize(payload);

            // 1. Push to all zero-dependency browser SSE clients
            foreach (var kvp in _sseClients)
            {
                kvp.Value.Writer.TryWrite(json);
            }

            // 2. Push to all ASP.NET Core SignalR clients
            await _hubContext.Clients.All.SendAsync("StateChanged", payload, ct);
        }
    }
}
