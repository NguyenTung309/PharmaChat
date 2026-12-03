using System.Threading.Channels;

namespace PharmaChat.Api.Services.Jobs;

public sealed class JobWakeSignal(IConfiguration? configuration = null)
{
    private readonly Dictionary<string, Channel<bool>> _lanes = new[] { "agent_turn", "meta_send", "other", "realtime", "ai_usage" }
        .ToDictionary(x => x, _ => Channel.CreateBounded<bool>(new BoundedChannelOptions(32) { FullMode = BoundedChannelFullMode.DropWrite }));

    public void Pulse()
    {
        foreach (var (name, lane) in _lanes)
        {
            var count = name switch
            {
                "agent_turn" => Math.Clamp(configuration?.GetValue<int?>("Jobs:AgentConcurrency") ?? 2, 1, 16),
                "meta_send" => Math.Clamp(configuration?.GetValue<int?>("Jobs:SendConcurrency") ?? 2, 1, 16),
                _ => 1
            };
            for (var i = 0; i < count; i++) lane.Writer.TryWrite(true);
        }
    }
    public async Task WaitAsync(string lane, CancellationToken ct)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromSeconds(1));
        try { await _lanes[lane].Reader.ReadAsync(wait.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
    }
}
