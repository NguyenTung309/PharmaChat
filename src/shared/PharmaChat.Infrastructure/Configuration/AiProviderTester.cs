using System.ClientModel;
using System.ClientModel.Primitives;
using OpenAI;
using OpenAI.Chat;
using PharmaChat.Domain.Agents;
using PharmaChat.Infrastructure.Rag;
using PharmaChat.Infrastructure.Usage;
using Microsoft.Data.SqlClient;

namespace PharmaChat.Infrastructure.Configuration;

public sealed record ProviderTestResult(Guid AttemptId,string Host,string Target,string ProfileId,string ConfigRevision);
public interface IAiProviderTester
{
    Task<ProviderTestResult> TestAsync(Guid tenant,string target,string profileId,CancellationToken ct=default);
}
public sealed class AiProviderTester(AiRuntimeConfiguration runtime,IEmbeddingProvider embedding,IAiUsageRecorder recorder,
    string connectionString,string host) : IAiProviderTester
{
    public async Task<ProviderTestResult> TestAsync(Guid tenant,string target,string profileId,CancellationToken ct=default)
    {
        if(tenant==Guid.Empty || target is not ("llm" or "embedding")) throw new ArgumentException("Invalid provider test.");
        var context=new AiUsageContext(tenant,Guid.NewGuid(),"provider_test"); Guid attempt; string revision;
        if(target=="embedding")
        {
            if(!runtime.EmbeddingProfiles.TryGetValue(profileId,out var p) || !p.IsReady) throw new InvalidOperationException("Candidate profile unavailable.");
            revision=EmbeddingIdentity.Fingerprint(p);
            var result=await embedding.EmbedAsync(new("Provider capability check",context,EmbeddingIdentity.Probe(profileId,p)),ct);
            attempt=result.AttemptId ?? throw new InvalidOperationException("Provider test must reach provider.");
        }
        else
        {
            var p=runtime.Llm; if(!p.IsReady) throw new InvalidOperationException("LLM configuration incomplete.");
            attempt=Guid.NewGuid(); revision=runtime.ConfigRevision; profileId="llm";
            var options=new OpenAIClientOptions { RetryPolicy=new ClientRetryPolicy(0) };
            if(!string.IsNullOrEmpty(p.BaseUrl)) options.Endpoint=new Uri(p.BaseUrl);
            var client=new OpenAIClient(new ApiKeyCredential(p.ApiKey),options).GetChatClient(p.Model);
            var maximum=decimal.Ceiling((p.MaxInputTokens*p.InputCostPerToken!.Value+Math.Min(16,p.MaxOutputTokens)*p.OutputCostPerToken!.Value)*100_000_000m)/100_000_000m;
            var start=new AiUsageStart(context,attempt,1,"llm",p.Provider,p.Model,host,runtime.ConfigRevision,runtime.PricingRevision,
                p.InputCostPerToken,p.OutputCostPerToken,p.CachedInputCostPerToken,attempt.ToString("N"),maximum);
            await AiUsageCall.RunAsync(recorder,start,async token =>
            {
                var response=await client.CompleteChatAsync([new UserChatMessage("Reply OK")],new ChatCompletionOptions { MaxOutputTokenCount=Math.Min(16,p.MaxOutputTokens) },token);
                return (true,AiUsageCall.Price(start,response.Value.Usage?.InputTokenCount,response.Value.Usage?.OutputTokenCount,
                    response.Value.Usage?.InputTokenDetails?.CachedTokenCount,response.Value.Id));
            },ct);
        }
        // Capability evidence follows the completed actual call, never configuration alone.
        await using var c=new SqlConnection(connectionString); await c.OpenAsync(ct);
        await using var cmd=SqlEmbeddingGenerationStore.Command(c,null,"""
            INSERT INTO ai_provider_tests(tenant_id,attempt_id,runtime_host,target,profile_id,config_revision)
            VALUES(@tenant,@attempt,@host,@target,@profile,@revision)
            """,("@tenant",tenant),("@attempt",attempt),("@host",host),("@target",target),("@profile",profileId),("@revision",revision));
        await cmd.ExecuteNonQueryAsync(ct);
        return new(attempt,host,target,profileId,revision);
    }
}
