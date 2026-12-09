namespace Spark.Application.Checkout;

/// <summary>The service address a tax request is made for (AC-068).</summary>
public sealed record TaxAddress(string Street, string City, string State, string Zip, string Country);

/// <summary>One taxable line: its amount after discounts, in minor units.</summary>
public sealed record TaxLineRequest(string LineId, string Description, long TaxableMinor);

/// <summary>The request sent to the tax service: service address plus taxable line amounts (AC-068).</summary>
public sealed record TaxRequest(TaxAddress Address, IReadOnlyList<TaxLineRequest> Lines, string Currency = "USD");

public sealed record TaxLineResult(string LineId, long TaxMinor);

/// <summary>The tax service answer; it is stored with the validation and later in the order snapshot (AC-068).</summary>
public sealed record TaxResponse(long TotalTaxMinor, decimal? Rate, string? Jurisdiction, IReadOnlyList<TaxLineResult> Lines, string? Reference);

/// <summary>Raised when the tax service is not configured, cannot be reached, times out or answers with something unusable. Tax is never estimated (AC-067).</summary>
public sealed class TaxServiceUnavailableException : Exception
{
    public TaxServiceUnavailableException() : base("The tax service is unavailable.") { }
    public TaxServiceUnavailableException(string message) : base(message) { }
    public TaxServiceUnavailableException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>Port to the external sales-tax service (Q10, ASSUMPTION-007).</summary>
public interface ITaxService
{
    /// <summary>Calculates sales tax. Throws <see cref="TaxServiceUnavailableException"/> when no reliable answer is available.</summary>
    Task<TaxResponse> CalculateAsync(TaxRequest request, CancellationToken ct = default);
}
