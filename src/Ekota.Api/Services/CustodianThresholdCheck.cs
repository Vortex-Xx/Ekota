using System.Net.Http.Json;
using System.Text.Json;

namespace Ekota.Api.Services;

/// <summary>
/// Review finding R5 (docs/THREAT_MODEL.md, section 7): the API's k (<c>SEAL_THRESHOLD</c>) and the custodian's k
/// are configured separately. If they differ, buckets do not open as they should: with the API's k lower, the API
/// rebuilds the secret from too few shares and every unlock fails. Once the API has started, this asks the
/// custodian's <c>GET /health</c> for its k, retrying until the custodian answers (it may start after the API),
/// and stops the API if the two differ.
/// </summary>
public sealed class CustodianThresholdCheck(
    IHttpClientFactory httpFactory,
    SealSettings settings,
    CustodianCheckOptions options,
    IHostApplicationLifetime lifetime,
    ILogger<CustodianThresholdCheck> log) : BackgroundService
{
    /// <summary>Named HTTP client for the custodian's base address (same as the one <see cref="HttpCustodianClient"/> uses).</summary>
    public const string HttpClientName = "custodian";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await WhenStartedAsync(stoppingToken);
            var custodianK = await AskCustodianAsync(stoppingToken);
            Evaluate(custodianK);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The API is shutting down before the custodian answered.
        }
    }

    /// <summary>Waits until the host has fully started, so stopping it on a mismatch never races its startup.</summary>
    private async Task WhenStartedAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var onStarted = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        using var onStopping = stoppingToken.Register(() => started.TrySetCanceled(stoppingToken));
        await started.Task;
    }

    /// <summary>
    /// The custodian's k, or null when its /health answers without one (not JSON, or no <c>threshold</c>).
    /// Retries while the custodian is unreachable or answers with an HTTP error.
    /// </summary>
    private async Task<int?> AskCustodianAsync(CancellationToken stoppingToken)
    {
        using var http = httpFactory.CreateClient(HttpClientName);
        var warned = false;
        while (true)
        {
            try
            {
                var health = await http.GetFromJsonAsync<CustodianHealth>("/health", stoppingToken);
                return health?.Threshold;
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                return null; // something answered, but not with the custodian's health JSON
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested
                                       && ex is HttpRequestException or TaskCanceledException)
            {
                if (!warned)
                {
                    log.LogWarning("Custodian not answering at {Url} yet ({Error}); reports cannot be sealed until it does. Retrying",
                        http.BaseAddress, ex.GetType().Name);
                    warned = true;
                }
            }
            await Task.Delay(options.RetryInterval, stoppingToken);
        }
    }

    private void Evaluate(int? custodianK)
    {
        if (custodianK is null)
        {
            log.LogWarning("Custodian /health did not report its threshold k, so SEAL_THRESHOLD ({ApiK}) could not be checked against it. Is CUSTODIAN_URL the custodian?",
                settings.Threshold);
            return;
        }

        if (custodianK == settings.Threshold)
        {
            log.LogInformation("Custodian threshold k={K} matches SEAL_THRESHOLD", custodianK);
            return;
        }

        log.LogCritical("SEAL_THRESHOLD is {ApiK} here but the custodian uses k={CustodianK}, so buckets would not open correctly. " +
                        "Set the same SEAL_THRESHOLD for the API and the custodian and restart both. Stopping the API",
            settings.Threshold, custodianK);
        lifetime.StopApplication();
    }

    private sealed record CustodianHealth(string? Service, int? Threshold);
}

/// <summary>Timing for <see cref="CustodianThresholdCheck"/>; tests shorten the retry interval.</summary>
public sealed record CustodianCheckOptions(TimeSpan RetryInterval);
