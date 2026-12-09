namespace Spark.Domain.Customers;

public enum HomeType { SingleFamily = 1, Townhome = 2, Condo = 3 }

/// <summary>Customer contact details (one per account). Seeded from the account name and email on first read.</summary>
public sealed class CustomerProfile
{
    private CustomerProfile() { }

    public Guid AccountId { get; private set; }
    public string Name { get; private set; } = "";
    public string Email { get; private set; } = "";
    public string? Phone { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static CustomerProfile Create(Guid accountId, string name, string email, DateTimeOffset now) =>
        new() { AccountId = accountId, Name = name, Email = email, UpdatedAt = now };

    public void Update(string name, string email, string? phone, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(email)) throw new ArgumentException("Email is required.", nameof(email));
        Name = name.Trim();
        Email = email.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        UpdatedAt = now;
    }
}

/// <summary>A US home owned by exactly one account. Every lookup is scoped by <see cref="AccountId"/>.</summary>
public sealed class CustomerHome
{
    private CustomerHome() { }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public string? Nickname { get; private set; }
    public string Street { get; private set; } = "";
    public string City { get; private set; } = "";
    public string State { get; private set; } = "";
    public string Zip { get; private set; } = "";
    public string Country { get; private set; } = "US";
    public HomeType HomeType { get; private set; }
    public int SizeSqFt { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static CustomerHome Create(Guid accountId, string? nickname, string street, string city, string state, string zip,
        HomeType homeType, int sizeSqFt, string? notes, DateTimeOffset now)
    {
        var h = new CustomerHome { Id = Guid.NewGuid(), AccountId = accountId, CreatedAt = now };
        h.Apply(nickname, street, city, state, zip, homeType, sizeSqFt, notes, now);
        return h;
    }

    public void Apply(string? nickname, string street, string city, string state, string zip,
        HomeType homeType, int sizeSqFt, string? notes, DateTimeOffset now)
    {
        Nickname = string.IsNullOrWhiteSpace(nickname) ? null : nickname.Trim();
        Street = street.Trim();
        City = city.Trim();
        State = state.Trim().ToUpperInvariant();
        Zip = zip.Trim();
        Country = "US";
        HomeType = homeType;
        SizeSqFt = sizeSqFt;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        UpdatedAt = now;
    }
}
