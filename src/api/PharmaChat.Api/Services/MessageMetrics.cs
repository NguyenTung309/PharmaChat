using System.Diagnostics.Metrics;

namespace PharmaChat.Api.Services;

public static class MessageMetrics
{
    private static readonly Meter Meter = new("PharmaChat.Messages");
    public static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("pharmachat.message.duration", "ms");
}
