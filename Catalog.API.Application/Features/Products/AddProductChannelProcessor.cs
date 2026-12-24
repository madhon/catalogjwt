namespace Catalog.API.Application.Features.Products;

using System.Threading.Channels;
using Catalog.API.Application.Abstractions;
using Catalog.API.Application.Features.ListProducts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZiggyCreatures.Caching.Fusion;

public sealed partial class AddProductChannelProcessor : BackgroundService
{
    private readonly Channel<Product> channel;
    private readonly IServiceProvider services;
    private readonly IFusionCache fusionCache;
    private readonly ILogger<AddProductChannelProcessor> logger;
    private readonly int maxBatchSize;
    private readonly List<Product> batch;

    public AddProductChannelProcessor(
        Channel<Product> channel,
        IServiceProvider services,
        IFusionCache fusionCache,
        IOptions<AddProductChannelOptions> options,
        ILogger<AddProductChannelProcessor> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        this.channel = channel;
        this.services = services;
        this.fusionCache = fusionCache;
        this.logger = logger;
        maxBatchSize = Math.Max(1, options.Value.MaxBatchSize);
        batch = new List<Product>(maxBatchSize);
    }


    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        channel.Writer.TryComplete();
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await DrainChannelAsync(cancellationToken).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await channel.Reader.WaitToReadAsync(stoppingToken).ConfigureAwait(false))
                {
                    break;
                }

                batch.Clear();
                batch.Add(await channel.Reader.ReadAsync(stoppingToken).ConfigureAwait(false));

                while (batch.Count < maxBatchSize && channel.Reader.TryRead(out var item))
                {
                    batch.Add(item);
                }

                await PersistBatchWithIsolationAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogProcessingFailed(logger, ex);
            }
        }
    }

    private async Task PersistBatchWithIsolationAsync(CancellationToken cancellationToken)
    {
        try
        {
            await PersistItemsAsync(batch, cancellationToken).ConfigureAwait(false);
            await InvalidateCacheAsync(cancellationToken).ConfigureAwait(false);
            return;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogBatchFailedFallback(logger, batch.Count, ex);
        }

        // Fallback: isolate poison record(s) so valid items in the batch still succeed
        var persistedAny = false;
        foreach (var item in batch)
        {
            try
            {
                await PersistItemsAsync([item], cancellationToken).ConfigureAwait(false);
                persistedAny = true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Dead-letter / drop poison item instead of terminating the host
                LogItemDropped(logger, item.Name, item.BrandId.Value, ex);
            }
        }

        if (persistedAny)
        {
            await InvalidateCacheAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task PersistItemsAsync(IReadOnlyList<Product> items, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var catalogContext = scope.ServiceProvider.GetRequiredService<ICatalogDbContext>();

        catalogContext.Products.AddRange(items);
        await catalogContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task InvalidateCacheAsync(CancellationToken cancellationToken)
    {
        await fusionCache.RemoveByTagAsync(
            ListProductsRequest.ProductsAllCacheTag,
            token: cancellationToken).ConfigureAwait(false);
    }

    private async Task DrainChannelAsync(CancellationToken cancellationToken)
    {
        batch.Clear();

        while (channel.Reader.TryRead(out var item))
        {
            batch.Add(item);
            if (batch.Count >= maxBatchSize)
            {
                await PersistBatchWithIsolationAsync(cancellationToken).ConfigureAwait(false);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await PersistBatchWithIsolationAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Product channel processor failed")]
    private static partial void LogProcessingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Batch of {BatchCount} product(s) failed; retrying individually")]
    private static partial void LogBatchFailedFallback(ILogger logger, int batchCount, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dropping invalid product '{ProductName}' (BrandId={BrandId}) after persistence failure")]
    private static partial void LogItemDropped(ILogger logger, string productName, int brandId, Exception exception);
}
