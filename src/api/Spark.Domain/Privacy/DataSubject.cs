using System.Security.Cryptography;
using System.Text;

namespace Spark.Domain.Privacy;

/// <summary>Kind of data subject request (UC-023).</summary>
public enum DataSubjectRequestKind
{
    /// <summary>Copy of the customer's data.</summary>
    Export = 1,

    /// <summary>Erasure / anonymization of the customer's data.</summary>
    Delete = 2,
}

/// <summary>Lifecycle of a data subject request.</summary>
public enum DataSubjectRequestStatus
{
    /// <summary>Export can be downloaded.</summary>
    Ready = 1,

    /// <summary>Erasure finished.</summary>
    Completed = 2,
}

/// <summary>
/// Audit record of a privacy request. It is keyed by a one-way <see cref="SubjectKey"/> (never the account id, email or any
/// other personal data) so it can outlive an erased account and still prove ownership for the requester.
/// </summary>
public sealed class DataSubjectRequest
{
    private DataSubjectRequest() { }

    /// <summary>Request id.</summary>
    public Guid Id { get; private set; }

    /// <summary>SHA-256 pseudonym of the account id.</summary>
    public string SubjectKey { get; private set; } = "";

    /// <summary>Export or delete.</summary>
    public DataSubjectRequestKind Kind { get; private set; }

    /// <summary>Current status.</summary>
    public DataSubjectRequestStatus Status { get; private set; }

    /// <summary>When the request was made.</summary>
    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>When it was completed (null while pending).</summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Computes the pseudonym used to key requests for an account.</summary>
    public static string KeyFor(Guid accountId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("spark-privacy:" + accountId.ToString("N"))));

    /// <summary>Creates a request that is immediately honored (export ready / erasure completed).</summary>
    public static DataSubjectRequest Create(Guid accountId, DataSubjectRequestKind kind, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(),
        SubjectKey = KeyFor(accountId),
        Kind = kind,
        Status = kind == DataSubjectRequestKind.Export ? DataSubjectRequestStatus.Ready : DataSubjectRequestStatus.Completed,
        RequestedAt = now,
        CompletedAt = now,
    };
}
