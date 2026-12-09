using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Spark.Application;
using Spark.Application.Checkout;

namespace Spark.Infrastructure.Checkout;

/// <summary>
/// Calls the external sales-tax service over HTTPS (<c>TaxService:BaseUrl</c>, optional <c>TaxService:ApiKey</c> from configuration or
/// a secret store, <c>TaxService:TimeoutSeconds</c> default 5). When it is not configured, unreachable, slow or answers badly it throws
/// <see cref="TaxServiceUnavailableException"/>; there is deliberately no fallback rate (AC-067).
/// </summary>
public sealed class HttpTaxService(IConfiguration config) : ITaxService, IApplicationService
{
    private sealed record Wire(long? TotalTaxMinor, decimal? Rate, string? Jurisdiction, List<TaxLineResult>? Lines, string? Reference);

    private static readonly HttpClient Client = new();

    public async Task<TaxResponse> CalculateAsync(TaxRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var baseUrl = config["TaxService:BaseUrl"];
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var root))
            throw new TaxServiceUnavailableException("The tax service is not configured.");
        var seconds = int.TryParse(config["TaxService:TimeoutSeconds"], out var s) && s is > 0 and <= 60 ? s : 5;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(root, "tax/calculate")) { Content = JsonContent.Create(request) };
            if (config["TaxService:ApiKey"] is { Length: > 0 } key) message.Headers.Add("X-Api-Key", key);
            using var res = await Client.SendAsync(message, timeout.Token);
            if (!res.IsSuccessStatusCode) throw new TaxServiceUnavailableException($"The tax service answered {(int)res.StatusCode}.");
            var wire = await res.Content.ReadFromJsonAsync<Wire>(new JsonSerializerOptions(JsonSerializerDefaults.Web), timeout.Token);
            if (wire?.TotalTaxMinor is not >= 0) throw new TaxServiceUnavailableException("The tax service answer was unusable.");
            return new TaxResponse(wire.TotalTaxMinor.Value, wire.Rate, wire.Jurisdiction, wire.Lines ?? [], wire.Reference);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TaxServiceUnavailableException("The tax service timed out.");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException)
        {
            throw new TaxServiceUnavailableException("The tax service could not be reached.", e);
        }
    }
}
