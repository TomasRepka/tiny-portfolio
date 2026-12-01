using Microsoft.Extensions.Options;

namespace PdfMerger.Web.Services;

public sealed class TemporaryFileCleanupService(
    TemporaryFileService files, IOptions<PdfMergerOptions> options,
    ILogger<TemporaryFileCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromTicks(Math.Clamp(options.Value.TemporaryFileLifetime.Ticks / 2,
            TimeSpan.FromSeconds(1).Ticks, TimeSpan.FromMinutes(5).Ticks));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await files.CleanupAsync(DateTimeOffset.UtcNow, logger, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning("Temporary file cleanup failed: {Type}, HRESULT {HResult}.", ex.GetType().FullName, ex.HResult);
            }
            try { await Task.Delay(interval, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
