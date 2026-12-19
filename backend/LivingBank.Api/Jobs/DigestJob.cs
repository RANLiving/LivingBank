using LivingBank.Api.Services;
using Quartz;

namespace LivingBank.Api.Jobs;

/// <summary>Corre de hora a hora: avisos de consentimento e resumo semanal (ver DigestService).</summary>
[DisallowConcurrentExecution]
public class DigestJob(IDigestService digest, ILogger<DigestJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        try
        {
            await digest.RunAsync(DateTimeOffset.UtcNow, context.CancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha no job de resumos");
        }
    }
}
