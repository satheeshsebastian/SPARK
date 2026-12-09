using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Spark.Domain.Customers;

namespace Spark.Application.Customers;

public sealed record ProfileDto(string Name, string Email, string? Phone);
public sealed record UpdateProfileRequest(string? Name, string? Email, string? Phone);

public sealed record HomeRequest(string? Nickname, string? Street, string? City, string? State, string? Zip, string? Country,
    string? HomeType, int? SizeSqFt, string? Notes);

/// <summary>Contract identity v1: <c>serviceable</c> and <c>locationId</c> are present; locations are resolved by a later story, so until then they are false / null.</summary>
public sealed record HomeDto(Guid Id, string? Nickname, string Street, string City, string State, string Zip, string Country,
    string HomeType, int SizeSqFt, string? Notes, bool Serviceable, Guid? LocationId);

public enum CustomerOutcome { Ok, Invalid, NotFound }

public sealed record CustomerResult<T>(CustomerOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string>? Errors = null)
{
    public static CustomerResult<T> Ok(T value) => new(CustomerOutcome.Ok, value);
    public static CustomerResult<T> NotFound() => new(CustomerOutcome.NotFound);
    public static CustomerResult<T> Invalid(IReadOnlyDictionary<string, string> errors) => new(CustomerOutcome.Invalid, default, errors);
}

public interface ICustomerProfileService
{
    /// <summary>Resolves a customer session credential to its account id; null when unknown, expired or malformed.</summary>
    Task<Guid?> AuthenticateAsync(string? credential, CancellationToken ct = default);
    Task<ProfileDto> GetProfileAsync(Guid accountId, CancellationToken ct = default);
    Task<CustomerResult<ProfileDto>> UpdateProfileAsync(Guid accountId, UpdateProfileRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<HomeDto>> ListHomesAsync(Guid accountId, CancellationToken ct = default);
    /// <summary>The only way flows pick a home (AC-009): returns the single home when it belongs to the account, otherwise NotFound.</summary>
    Task<CustomerResult<HomeDto>> GetHomeAsync(Guid accountId, Guid homeId, CancellationToken ct = default);
    Task<CustomerResult<HomeDto>> AddHomeAsync(Guid accountId, HomeRequest request, CancellationToken ct = default);
    Task<CustomerResult<HomeDto>> UpdateHomeAsync(Guid accountId, Guid homeId, HomeRequest request, CancellationToken ct = default);
    Task<bool> RemoveHomeAsync(Guid accountId, Guid homeId, CancellationToken ct = default);
}

public interface ICustomerProfileRepository
{
    Task<Guid?> FindAccountIdBySessionHashAsync(string sessionTokenHash, DateTimeOffset now, CancellationToken ct = default);
    Task<(string Name, string Email)?> GetAccountContactAsync(Guid accountId, CancellationToken ct = default);
    Task<CustomerProfile?> FindProfileAsync(Guid accountId, CancellationToken ct = default);
    Task SaveProfileAsync(CustomerProfile profile, CancellationToken ct = default);
    Task<IReadOnlyList<CustomerHome>> ListHomesAsync(Guid accountId, CancellationToken ct = default);
    Task<CustomerHome?> FindHomeAsync(Guid accountId, Guid homeId, CancellationToken ct = default);
    Task AddHomeAsync(CustomerHome home, CancellationToken ct = default);
    Task SaveHomeAsync(CustomerHome home, CancellationToken ct = default);
    Task RemoveHomeAsync(CustomerHome home, CancellationToken ct = default);
}

/// <summary>Contact details and multiple US homes (UC-002; AC-007, AC-008, AC-009).</summary>
public sealed partial class CustomerProfileService : ICustomerProfileService, IApplicationService
{
    public const int MaxHomes = 20;
    public const string NonUsMessage = "Enter a US ZIP code. SPARK serves US homes only.";

    private static readonly HashSet<string> UsStates = new(StringComparer.Ordinal)
    {
        "AL","AK","AZ","AR","CA","CO","CT","DE","DC","FL","GA","HI","ID","IL","IN","IA","KS","KY","LA","ME","MD","MA","MI","MN","MS","MO",
        "MT","NE","NV","NH","NJ","NM","NY","NC","ND","OH","OK","OR","PA","RI","SC","SD","TN","TX","UT","VT","VA","WA","WV","WI","WY",
    };

    private readonly ICustomerProfileRepository _repo;
    private readonly TimeProvider _time;

    public CustomerProfileService(ICustomerProfileRepository repo, TimeProvider? time = null)
    {
        _repo = repo;
        _time = time ?? TimeProvider.System;
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^\d{5}(-\d{4})?$")]
    private static partial Regex ZipPattern();

    public async Task<Guid?> AuthenticateAsync(string? credential, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(credential) || credential.Length > 256) return null;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential.Trim())));
        return await _repo.FindAccountIdBySessionHashAsync(hash, _time.GetUtcNow(), ct);
    }

    public async Task<ProfileDto> GetProfileAsync(Guid accountId, CancellationToken ct = default)
    {
        var p = await EnsureProfileAsync(accountId, ct);
        return new ProfileDto(p.Name, p.Email, p.Phone);
    }

    public async Task<CustomerResult<ProfileDto>> UpdateProfileAsync(Guid accountId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string>();
        var name = request.Name?.Trim();
        var email = request.Email?.Trim();
        var phone = request.Phone?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 100) errors["name"] = "Enter your full name (up to 100 characters).";
        if (string.IsNullOrEmpty(email) || email.Length > 254 || !EmailPattern().IsMatch(email))
            errors["email"] = "Enter a valid email address, like name@example.com.";
        if (!string.IsNullOrEmpty(phone) && !IsValidPhone(phone)) errors["phone"] = "Enter a 10-digit US phone number, like (972) 555-0142.";
        if (errors.Count > 0) return CustomerResult<ProfileDto>.Invalid(errors);

        var p = await EnsureProfileAsync(accountId, ct);
        p.Update(name!, email!, phone, _time.GetUtcNow());
        await _repo.SaveProfileAsync(p, ct);
        return CustomerResult<ProfileDto>.Ok(new ProfileDto(p.Name, p.Email, p.Phone));
    }

    public async Task<IReadOnlyList<HomeDto>> ListHomesAsync(Guid accountId, CancellationToken ct = default) =>
        (await _repo.ListHomesAsync(accountId, ct)).Select(ToDto).ToList();

    public async Task<CustomerResult<HomeDto>> GetHomeAsync(Guid accountId, Guid homeId, CancellationToken ct = default)
    {
        var home = await _repo.FindHomeAsync(accountId, homeId, ct);
        return home is null ? CustomerResult<HomeDto>.NotFound() : CustomerResult<HomeDto>.Ok(ToDto(home));
    }

    public async Task<CustomerResult<HomeDto>> AddHomeAsync(Guid accountId, HomeRequest request, CancellationToken ct = default)
    {
        var (errors, v) = Validate(request);
        if (errors.Count == 0 && (await _repo.ListHomesAsync(accountId, ct)).Count >= MaxHomes)
            errors["street"] = $"You can save up to {MaxHomes} homes. Remove one to add another.";
        if (errors.Count > 0) return CustomerResult<HomeDto>.Invalid(errors);

        var home = CustomerHome.Create(accountId, v!.Nickname, v.Street, v.City, v.State, v.Zip, v.Type, v.Size, v.Notes, _time.GetUtcNow());
        await _repo.AddHomeAsync(home, ct);
        return CustomerResult<HomeDto>.Ok(ToDto(home));
    }

    public async Task<CustomerResult<HomeDto>> UpdateHomeAsync(Guid accountId, Guid homeId, HomeRequest request, CancellationToken ct = default)
    {
        var home = await _repo.FindHomeAsync(accountId, homeId, ct);
        if (home is null) return CustomerResult<HomeDto>.NotFound();
        var (errors, v) = Validate(request);
        if (errors.Count > 0) return CustomerResult<HomeDto>.Invalid(errors);

        home.Apply(v!.Nickname, v.Street, v.City, v.State, v.Zip, v.Type, v.Size, v.Notes, _time.GetUtcNow());
        await _repo.SaveHomeAsync(home, ct);
        return CustomerResult<HomeDto>.Ok(ToDto(home));
    }

    public async Task<bool> RemoveHomeAsync(Guid accountId, Guid homeId, CancellationToken ct = default)
    {
        var home = await _repo.FindHomeAsync(accountId, homeId, ct);
        if (home is null) return false;
        await _repo.RemoveHomeAsync(home, ct);
        return true;
    }

    private async Task<CustomerProfile> EnsureProfileAsync(Guid accountId, CancellationToken ct)
    {
        var existing = await _repo.FindProfileAsync(accountId, ct);
        if (existing is not null) return existing;
        var contact = await _repo.GetAccountContactAsync(accountId, ct) ?? ("", "");
        var created = CustomerProfile.Create(accountId, contact.Name, contact.Email, _time.GetUtcNow());
        await _repo.SaveProfileAsync(created, ct);
        return created;
    }

    private static bool IsValidPhone(string phone)
    {
        if (phone.Length > 25 || phone.Any(c => !(char.IsDigit(c) || " ()-.+".Contains(c)))) return false;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        return digits.Length == 10 || (digits.Length == 11 && digits[0] == '1');
    }

    private sealed record ValidHome(string? Nickname, string Street, string City, string State, string Zip, HomeType Type, int Size, string? Notes);

    private static (Dictionary<string, string> Errors, ValidHome? Home) Validate(HomeRequest r)
    {
        var errors = new Dictionary<string, string>();
        var street = r.Street?.Trim();
        var city = r.City?.Trim();
        var state = r.State?.Trim().ToUpperInvariant();
        var zip = r.Zip?.Trim();
        var country = string.IsNullOrWhiteSpace(r.Country) ? "US" : r.Country.Trim().ToUpperInvariant();
        var nickname = r.Nickname?.Trim();
        var notes = r.Notes?.Trim();

        if (country is not ("US" or "USA")) errors["country"] = "SPARK serves US homes only.";
        if (string.IsNullOrEmpty(street) || street.Length > 150) errors["street"] = "Enter the street address (up to 150 characters).";
        if (string.IsNullOrEmpty(city) || city.Length > 80) errors["city"] = "Enter the city (up to 80 characters).";
        if (string.IsNullOrEmpty(state) || !UsStates.Contains(state)) errors["state"] = "Choose a US state.";
        if (string.IsNullOrEmpty(zip) || !ZipPattern().IsMatch(zip)) errors["zip"] = NonUsMessage;
        if (!TryParseType(r.HomeType, out var type)) errors["homeType"] = "Choose a home type.";
        if (r.SizeSqFt is not { } size || size is < 200 or > 50_000) errors["sizeSqFt"] = "Enter the home size in square feet (200 to 50,000).";
        if (nickname is { Length: > 60 }) errors["nickname"] = "Use 60 characters or fewer.";
        if (notes is { Length: > 500 }) errors["notes"] = "Use 500 characters or fewer.";
        return errors.Count > 0
            ? (errors, null)
            : (errors, new ValidHome(nickname, street!, city!, state!, zip!, type, r.SizeSqFt!.Value, notes));
    }

    public static bool TryParseType(string? code, out HomeType type)
    {
        switch (code?.Trim().ToLowerInvariant())
        {
            case "single-family": type = HomeType.SingleFamily; return true;
            case "townhome": type = HomeType.Townhome; return true;
            case "condo": type = HomeType.Condo; return true;
            default: type = default; return false;
        }
    }

    public static string TypeCode(HomeType t) => t switch
    {
        HomeType.SingleFamily => "single-family",
        HomeType.Townhome => "townhome",
        _ => "condo",
    };

    private static HomeDto ToDto(CustomerHome h) =>
        new(h.Id, h.Nickname, h.Street, h.City, h.State, h.Zip, h.Country, TypeCode(h.HomeType), h.SizeSqFt, h.Notes, false, null);
}
