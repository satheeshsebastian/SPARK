using FluentAssertions;
using Spark.Application.AdminPricing;
using Spark.Application.Authorization;
using Spark.Application.Loyalty;
using Spark.Application.Pricing;
using Spark.Domain.AdminPricing;
using Spark.Domain.Audit;
using Spark.Domain.Authorization;
using Spark.Domain.Loyalty;
using Spark.Domain.Pricing;

namespace Spark.Application.Tests.AdminPricing;

public class PricingConfigServiceTests
{
    private sealed class FakeConfigs : IPricingConfigRepository
    {
        public List<PricingConfig> Items { get; } = [];
        public Task<IReadOnlyList<PricingConfig>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PricingConfig>>(Items.ToList());
        public Task AddAsync(PricingConfig config, CancellationToken ct = default) { Items.Add(config); return Task.CompletedTask; }
    }

    private sealed class FakeAuditRepo : IAuditRepository
    {
        public List<AuditEntry> Items { get; } = [];
        public Task AddAsync(AuditEntry entry, CancellationToken ct = default) { Items.Add(entry); return Task.CompletedTask; }
        public Task<IReadOnlyList<AuditEntry>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AuditEntry>>(Items.ToList());
    }

    private sealed class FakeStaff(params StaffUser[] users) : IStaffRepository
    {
        public Task<StaffUser?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default) => Task.FromResult(users.FirstOrDefault(u => u.NormalizedEmail == normalizedEmail));
        public Task<StaffUser?> FindByIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult(users.FirstOrDefault(u => u.Id == id));
        public Task<StaffSession?> FindSessionAsync(string tokenHash, CancellationToken ct = default) => Task.FromResult<StaffSession?>(null);
        public Task AddSessionAsync(StaffSession session, CancellationToken ct = default) => Task.CompletedTask;
        public Task SaveAsync(StaffUser user, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeDiscounts : IDiscountRuleRepository
    {
        public List<DiscountRule> Rules { get; } = [];
        public DiscountCap Cap { get; } = DiscountCap.Default();
        public Task<IReadOnlyList<DiscountRule>> ListAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<DiscountRule>>(Rules.ToList());
        public Task<DiscountRule?> FindAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Rules.FirstOrDefault(r => r.Id == id));
        public Task AddAsync(DiscountRule rule, CancellationToken ct = default) { Rules.Add(rule); return Task.CompletedTask; }
        public Task SaveAsync(DiscountRule rule, CancellationToken ct = default) => Task.CompletedTask;
        public Task<DiscountCap> GetCapAsync(CancellationToken ct = default) => Task.FromResult(Cap);
        public Task SaveCapAsync(DiscountCap cap, CancellationToken ct = default) => Task.CompletedTask;
        public Task<int> PriorOrderCountAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult(0);
    }

    private sealed class FakeLoyalty : ILoyaltyLedgerRepository
    {
        public List<LoyaltyRate> Rates { get; } = [];
        public Task<IReadOnlyList<LoyaltyEntry>> ListAsync(Guid accountId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<LoyaltyEntry>>([]);
        public Task<LoyaltyEntry?> FindByKeyAsync(string key, CancellationToken ct = default) => Task.FromResult<LoyaltyEntry?>(null);
        public Task AddAsync(LoyaltyEntry entry, CancellationToken ct = default) => Task.CompletedTask;
        public Task<IReadOnlyList<LoyaltyRate>> ListRatesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<LoyaltyRate>>(Rates.ToList());
        public Task AddRateAsync(LoyaltyRate rate, CancellationToken ct = default) { Rates.Add(rate); return Task.CompletedTask; }
    }

    private sealed class MutableTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Rig
    {
        public FakeConfigs Configs { get; } = new();
        public FakeAuditRepo AuditRepo { get; } = new();
        public FakeDiscounts Discounts { get; } = new();
        public FakeLoyalty Loyalty { get; } = new();
        public MutableTime Time { get; } = new(DateTimeOffset.Parse("2026-12-08T14:05:00Z"));
        public StaffUser Admin { get; } = StaffUser.Create("alex@spark.example", "Alex Chen", "hash", StaffRole.CentralAdmin, []);
        public PricingConfigService Service { get; }
        public AuditLog Audit { get; }

        public Rig()
        {
            Audit = new AuditLog(AuditRepo, new FakeStaff(Admin), Time);
            Service = new PricingConfigService(Configs, Audit, Discounts, Loyalty, Time);
        }
    }

    private static DateOnly D(string s) => DateOnly.Parse(s);

    private static PricingConfigInput Input(string effective = "2026-12-08", string? gift = null, decimal? cap = null,
        Dictionary<Guid, long>? addOns = null, Dictionary<string, long>? fees = null, Dictionary<Guid, bool>? eligibility = null,
        Dictionary<string, decimal>? rates = null) =>
        new(D(effective), gift, addOns, fees, cap, eligibility, rates);

    // ---- AC-087 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Save_WhenValid_ShouldTakeEffectAtItsEffectiveDate()
    {
        var rig = new Rig();
        var addOn = Guid.NewGuid();

        var r = await rig.Service.SaveAsync(rig.Admin.Id, Input("2027-01-02", "Gifts are non-refundable once sent.", 20m,
            new() { [addOn] = 4500 }, new() { ["SERVICE_FEE"] = 1500 }));

        r.Outcome.Should().Be(PricingConfigOutcome.Ok);
        r.Config!.Version.Should().Be(1);
        r.Config.AddOnPrices[addOn].Should().Be(4500);
        r.Config.Fees["SERVICE_FEE"].Should().Be(1500);
        (await rig.Service.GetAsync(D("2027-01-01"))).Active.Version.Should().Be(0);
        var onDate = (await rig.Service.GetAsync(D("2027-01-02"))).Active;
        onDate.Version.Should().Be(1);
        onDate.GiftTerms.Should().Be("Gifts are non-refundable once sent.");
        onDate.DiscountCapPct.Should().Be(20m);
    }

    [Fact]
    public async Task Save_WhenEffectiveToday_ShouldApplyCapToTheLiveDiscountRules()
    {
        var rig = new Rig();

        await rig.Service.SaveAsync(rig.Admin.Id, Input(cap: 20m));

        rig.Discounts.Cap.MaxDiscountPct.Should().Be(20m);
    }

    [Fact]
    public async Task Save_WhenCapIsFutureDated_ShouldApplyItOnlyOnceTheDateArrives()
    {
        var rig = new Rig();
        await rig.Service.SaveAsync(rig.Admin.Id, Input("2027-01-02", cap: 15m));
        rig.Discounts.Cap.MaxDiscountPct.Should().Be(30m);

        rig.Time.Now = DateTimeOffset.Parse("2027-01-02T08:00:00Z");
        await rig.Service.GetAsync();

        rig.Discounts.Cap.MaxDiscountPct.Should().Be(15m);
    }

    [Fact]
    public async Task Save_WhenEligibilityChanges_ShouldSwitchTheRuleAndKeepTheRest()
    {
        var rig = new Rig();
        var promo = DiscountRule.Create("Promo", DiscountType.Promo, 10m, null, D("2026-01-01"), D("2027-12-31"), 1);
        var first = DiscountRule.Create("First booking", DiscountType.FirstTime, 5m, null, D("2026-01-01"), D("2027-12-31"), 2);
        rig.Discounts.Rules.AddRange([promo, first]);

        var r = await rig.Service.SaveAsync(rig.Admin.Id, Input(eligibility: new() { [promo.Id] = false }));

        r.Outcome.Should().Be(PricingConfigOutcome.Ok);
        promo.Active.Should().BeFalse();
        first.Active.Should().BeTrue();
        r.Config!.DiscountEligibility[first.Id].Should().BeTrue();
    }

    [Fact]
    public async Task Save_WhenEligibilityNamesUnknownRule_ShouldBeInvalid()
    {
        var rig = new Rig();

        var r = await rig.Service.SaveAsync(rig.Admin.Id, Input(eligibility: new() { [Guid.NewGuid()] = true }));

        r.Outcome.Should().Be(PricingConfigOutcome.Invalid);
        r.Errors.Should().ContainKey("discountEligibility");
    }

    [Fact]
    public async Task Save_WhenTierRatesChange_ShouldAddDatedRateRowsOnlyForChangedTiers()
    {
        var rig = new Rig();

        var r = await rig.Service.SaveAsync(rig.Admin.Id, Input("2027-01-02", rates: new() { ["SIGNATURE"] = 1.75m, ["PREMIUM"] = 2.5m }));

        r.Outcome.Should().Be(PricingConfigOutcome.Ok);
        rig.Loyalty.Rates.Select(x => x.TierCode).Should().BeEquivalentTo("SIGNATURE", "PREMIUM");
        rig.Loyalty.Rates.Should().OnlyContain(x => x.EffectiveFrom == DateTimeOffset.Parse("2027-01-02T00:00:00Z"));
        LoyaltyRules.RateAt(rig.Loyalty.Rates, "SIGNATURE", DateTimeOffset.Parse("2026-12-20T00:00:00Z")).Should().Be(1.5m);
        LoyaltyRules.RateAt(rig.Loyalty.Rates, "SIGNATURE", DateTimeOffset.Parse("2027-01-02T00:00:00Z")).Should().Be(1.75m);
    }

    [Fact]
    public async Task Save_WhenHigherTierEarnsLess_ShouldRejectWithRateOrderAndSaveNothing()
    {
        var rig = new Rig();

        var r = await rig.Service.SaveAsync(rig.Admin.Id, Input(rates: new() { ["PREMIUM"] = 0.8m }));

        r.Outcome.Should().Be(PricingConfigOutcome.RateOrder);
        rig.Configs.Items.Should().BeEmpty();
        rig.Loyalty.Rates.Should().BeEmpty();
        rig.AuditRepo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Save_WhenOnlyOneSectionSent_ShouldCarryTheOtherSectionsOver()
    {
        var rig = new Rig();
        var addOn = Guid.NewGuid();
        await rig.Service.SaveAsync(rig.Admin.Id, Input(gift: "Terms A", cap: 25m, addOns: new() { [addOn] = 1000 }));

        var r = await rig.Service.SaveAsync(rig.Admin.Id, Input(fees: new() { ["SERVICE_FEE"] = 500 }));

        r.Config!.Version.Should().Be(2);
        r.Config.GiftTerms.Should().Be("Terms A");
        r.Config.DiscountCapPct.Should().Be(25m);
        r.Config.AddOnPrices[addOn].Should().Be(1000);
        r.Config.Fees["SERVICE_FEE"].Should().Be(500);
    }

    [Fact]
    public async Task Save_WhenInvalid_ShouldReturnFieldErrorsAndSaveNothing()
    {
        var rig = new Rig();

        var r = await rig.Service.SaveAsync(rig.Admin.Id, new PricingConfigInput(D("2026-12-01"),         new string('x', 2001),
                    new Dictionary<Guid, long> { [Guid.NewGuid()] = 0 }, new Dictionary<string, long> { ["bad code"] = -5 }, 101m, null,
                    new Dictionary<string, decimal> { ["GOLD"] = 1 }));

        r.Outcome.Should().Be(PricingConfigOutcome.Invalid);
        r.Errors!.Keys.Should().BeEquivalentTo("effectiveFrom", "giftTerms", "addOnPrices", "fees", "discountCapPct", "loyaltyRates");
        rig.Configs.Items.Should().BeEmpty();
        rig.AuditRepo.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Save_WhenInputIsNullOrDateMissing_ShouldBeInvalid()
    {
        var rig = new Rig();

        (await rig.Service.SaveAsync(rig.Admin.Id, null)).Outcome.Should().Be(PricingConfigOutcome.Invalid);
        (await rig.Service.SaveAsync(rig.Admin.Id, new PricingConfigInput(null, null, null, null, null, null, null))).Errors.Should().ContainKey("effectiveFrom");
    }

    // ---- AC-088 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task LaterPublish_ShouldLeaveAnEarlierVersionAndItsTermsUnchanged()
    {
        var rig = new Rig();
        var addOn = Guid.NewGuid();
        await rig.Service.SaveAsync(rig.Admin.Id, Input("2026-12-08", "Original terms", 30m, new() { [addOn] = 4000 }));
        var confirmedOrderVersion = (await rig.Service.GetAsync()).Active.Version;

        await rig.Service.SaveAsync(rig.Admin.Id, Input("2026-12-09", "New terms", 20m, new() { [addOn] = 9900 }));

        var pinned = await rig.Service.GetVersionAsync(confirmedOrderVersion);
        pinned!.GiftTerms.Should().Be("Original terms");
        pinned.AddOnPrices[addOn].Should().Be(4000);
        pinned.DiscountCapPct.Should().Be(30m);
        (await rig.Service.GetAsync(D("2026-12-08"))).Active.AddOnPrices[addOn].Should().Be(4000);
        (await rig.Service.GetAsync(D("2026-12-09"))).Active.AddOnPrices[addOn].Should().Be(9900);
    }

    [Fact]
    public async Task GetVersion_WhenUnknown_ShouldBeNull()
    {
        var rig = new Rig();

        (await rig.Service.GetVersionAsync(7)).Should().BeNull();
    }

    [Fact]
    public async Task Get_WhenNothingSaved_ShouldReturnTheLiveBaseline()
    {
        var rig = new Rig();

        var view = await rig.Service.GetAsync();

        view.Versions.Should().BeEmpty();
        view.Active.Version.Should().Be(0);
        view.Active.DiscountCapPct.Should().Be(30m);
        view.Active.LoyaltyRates.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["ESSENTIAL"] = 1m, ["SIGNATURE"] = 1.5m, ["PREMIUM"] = 2m });
    }

    // ---- AC-089 -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Save_ShouldAuditActorTimeAndBeforeAfterValues()
    {
        var rig = new Rig();

        var r = await rig.Service.SaveAsync(rig.Admin.Id, Input(cap: 20m));

        var entry = rig.AuditRepo.Items.Should().ContainSingle().Subject;
        entry.Id.Should().Be(r.AuditEntryId!.Value);
        entry.ActorId.Should().Be(rig.Admin.Id);
        entry.ActorName.Should().Be("Alex Chen");
        entry.OccurredUtc.Should().Be(DateTimeOffset.Parse("2026-12-08T14:05:00Z"));
        entry.Area.Should().Be(AuditEntry.AreaPricing);
        entry.Action.Should().Be("Discount cap");
        entry.Before.Should().Contain("v0").And.Contain("30%");
        entry.After.Should().Contain("v1").And.Contain("20%").And.Contain("2026-12-08");
    }

    [Fact]
    public async Task Save_WhenSeveralAreasChange_ShouldNameTheVersionAndListEachChange()
    {
        var rig = new Rig();

        await rig.Service.SaveAsync(rig.Admin.Id, Input(gift: "New terms", cap: 25m, rates: new() { ["PREMIUM"] = 3m }));

        var entry = rig.AuditRepo.Items.Single();
        entry.Action.Should().Be("Pricing config v1");
        entry.Before.Should().Contain("Gift terms: (none)").And.Contain("Loyalty rates: PREMIUM=2");
        entry.After.Should().Contain("Gift terms: New terms").And.Contain("Loyalty rates: PREMIUM=3").And.Contain("Discount cap: 25%");
    }

    [Fact]
    public async Task AuditLog_ShouldRecordOtherAreasAndFilterNewestFirst()
    {
        var rig = new Rig();
        await rig.Audit.RecordAsync(rig.Admin.Id, AuditEntry.AreaRefund, "Refund SP-10440 line 2", null, "$520.00");
        rig.Time.Now = DateTimeOffset.Parse("2026-12-09T10:00:00Z");
        await rig.Audit.RecordAsync(rig.Admin.Id, AuditEntry.AreaPackage, "Package published", "draft", "live");
        await rig.Audit.RecordAsync(Guid.NewGuid(), AuditEntry.AreaPromotion, "Promo", "off", "on");

        (await rig.Audit.ListAsync(null)).Select(e => e.Area).Should().Equal(AuditEntry.AreaPackage, AuditEntry.AreaPromotion, AuditEntry.AreaRefund);
        (await rig.Audit.ListAsync(new AuditFilter(Actor: "alex"))).Should().HaveCount(2);
        (await rig.Audit.ListAsync(new AuditFilter(Area: "refund"))).Should().ContainSingle().Which.After.Should().Be("$520.00");
        (await rig.Audit.ListAsync(new AuditFilter(From: D("2026-12-09")))).Should().HaveCount(2);
        (await rig.Audit.ListAsync(new AuditFilter(To: D("2026-12-07")))).Should().BeEmpty();
        (await rig.Audit.ListAsync(new AuditFilter(Actor: "nobody"))).Should().BeEmpty();
    }

    [Fact]
    public async Task AuditLog_WhenAreaUnknown_ShouldThrow()
    {
        var rig = new Rig();

        var act = () => rig.Audit.RecordAsync(rig.Admin.Id, "OTHER", "x", null, null);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }
}
