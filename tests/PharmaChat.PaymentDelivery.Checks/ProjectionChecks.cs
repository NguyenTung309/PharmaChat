using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PharmaChat.Api.Services;

internal static partial class PaymentChecks
{
    private sealed class Queries : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken ct = default)
        { Commands.Add(command.CommandText); return ValueTask.FromResult(result); }
    }
    private static async Task ProjectionChecks(Guid conversation)
    {
        var queries = new Queries(); await using var db = Db(interceptor: queries);
        var detail = await new ChatService(db).GetConversationDetailAsync(conversation);
        Check(detail!.Messages.Single(m => m.ContentType == "image").Image is not null, "Typed image projection");
        Check(!queries.Commands.Any(sql => sql.Contains("payment_image_assets") && sql.Contains("[png]")), "Inbox snapshots must not read PNG bytes");
    }
}
