using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Infrastructure.Configuration;
using PharmaChat.Infrastructure.Rag;

namespace PharmaChat.Api.Services;

public static class AiDeveloperCommands
{
    public static bool IsCommand(string[] args)=>args.FirstOrDefault() is "ai-provider-test" or "ai-reindex";
    public static async Task<int> RunAsync(IServiceProvider services,string[] args,CancellationToken ct=default)
    {
        try
        {
            var options=new Dictionary<string,string>(StringComparer.Ordinal);
            for(var i=1;i<args.Length;i+=2)
                if(i+1>=args.Length || !args[i].StartsWith("--") || !options.TryAdd(args[i],args[i+1])) throw new ArgumentException();
            var allowed=args[0]=="ai-reindex" ? new[]{"--tenant-id","--candidate-profile","--retry-failed"} : new[]{"--tenant-id","--target","--host","--candidate-profile"};
            if(options.Keys.Any(k=>!allowed.Contains(k)) || !Guid.TryParse(options.GetValueOrDefault("--tenant-id"),out var tenant) || tenant==Guid.Empty) throw new ArgumentException();
            await using var scope=services.CreateAsyncScope(); var sp=scope.ServiceProvider;
            sp.GetRequiredService<TenantAccessor>().Set(tenant);
            var db=sp.GetRequiredService<AppDbContext>();
            if(!await db.Tenants.AnyAsync(t=>t.Id==tenant,ct)) throw new ArgumentException();
            var runtime=sp.GetRequiredService<AiRuntimeConfiguration>();
            var profile=options.GetValueOrDefault("--candidate-profile") ?? runtime.CandidateProfileId ?? "initial";
            if(args[0]=="ai-provider-test")
            {
                var target=options.GetValueOrDefault("--target") ?? "embedding";
                var host=options.GetValueOrDefault("--host") ?? "api";
                if(target is not ("llm" or "embedding") || host is not ("api" or "agent" or "both")) throw new ArgumentException();
                if(host is "api" or "both") Console.WriteLine(JsonSerializer.Serialize(await sp.GetRequiredService<IAiProviderTester>().TestAsync(tenant,target,profile,ct)));
                if(host is "agent" or "both") Console.WriteLine(JsonSerializer.Serialize(await sp.GetRequiredService<IAgentProviderGateway>().TestProviderAsync(tenant,target,profile,ct)));
            }
            else
            {
                if(!options.ContainsKey("--candidate-profile") || !runtime.EmbeddingProfiles.TryGetValue(profile,out var p) || !p.IsReady) throw new ArgumentException();
                var source=await sp.GetRequiredService<SqlEmbeddingGenerationStore>().CaptureAsync(tenant,ct);
                var revision=EmbeddingIdentity.Fingerprint(p);
                var payload=new EmbeddingReindexPayload(profile,revision,source.Active?.GenerationId,source.SourceHash);
                var key="reindex:"+EmbeddingIdentity.Hash($"{profile}:{revision}:{source.Active?.GenerationId}:{source.SourceHash}");
                if(options.TryGetValue("--retry-failed",out var failed))
                {
                    if(!Guid.TryParse(failed,out var id) || !await db.BackgroundJobs.AnyAsync(j=>j.Id==id && j.TenantId==tenant && j.Kind=="embedding_reindex" && j.Status=="failed",ct)) throw new ArgumentException();
                    key="reindex:"+EmbeddingIdentity.Hash(key+id);
                }
                var store=sp.GetRequiredService<SqlJobStore>(); var job=store.Enqueue(tenant,"embedding_reindex",key,JsonSerializer.Serialize(payload));
                try { await db.SaveChangesAsync(ct); }
                catch(DbUpdateException) { db.ChangeTracker.Clear(); job=await db.BackgroundJobs.SingleAsync(j=>j.TenantId==tenant && j.Kind=="embedding_reindex" && j.DedupeKey==key,ct); }
                sp.GetRequiredService<JobWakeSignal>().Pulse();
                Console.WriteLine(JsonSerializer.Serialize(new { jobId=job.Id,status=job.Status }));
            }
            return 0;
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { return 2; }
        catch(Exception) { Console.Error.WriteLine("AI command failed. Check arguments, SQL migrations, provider profiles and internal Agent connectivity. No credentials are included in this output."); return 1; }
    }
}
