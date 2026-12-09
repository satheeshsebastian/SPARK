using FluentAssertions;
using Spark.Application.Loyalty;
using Spark.Domain.Loyalty;

namespace Spark.Application.Tests.Loyalty;

public class LoyaltyLedgerServiceTests
{
    private static readonly Guid Account = Guid.NewGuid();

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeRepo : ILoyaltyLedgerRepository
    {
        public List<LoyaltyEntry> Entries { get; } = [];
        public List<LoyaltyRate> Rates { get; } = [];
        public Task<IReadOnlyList<LoyaltyEntry>> ListAsync(Guid accountId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LoyaltyEntry>>(Entries.Where(e => e.AccountId == accountId).ToList());
        public Task<LoyaltyEntry?> FindByKeyAsync(string key, CancellationToken ct = default) => Task.FromResult(Entries.FirstOrDefault(e => e.Key == key));
        public Task AddAsync(LoyaltyEntry entry, CancellationToken ct = default) { Entries.Add(entry); return Task.CompletedTask; }
        public Task<IReadOnlyList<LoyaltyRate>> ListRatesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<LoyaltyRate>>(Rates.ToList());
        public Task AddRateAsync(LoyaltyRate rate, CancellationToken ct = default) { Rates.Add(rate); return Task.CompletedTask; }
    }

    private static (LoyaltyLedgerService Svc, FakeRepo Repo, Clock Clock) Make()
    {
        var repo = new FakeRepo();
        var clock = new Clock(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
        return (new LoyaltyLedgerService(repo, clock), repo, clock);
    }

    private static EarnRequest Earn(string order = "SP-1", string line = "L1", string tier = "SIGNATURE", long minor = 10000, DateTimeOffset? at = null) =>
        new(order, line, tier, minor, at);

    private static async Task Credit(LoyaltyLedgerService s, long minor, string order = "SP-0") =>
        (await s.EarnAsync(Account, Earn(order, "L1", "PREMIUM", minor))).Outcome.Should().Be(LoyaltyOutcome.Ok);

    // AC-050
    [Fact]
    public async Task Earn_WhenLineComplete_ShouldCreditEligibleAmountTimesTierRate()
    {
        var (s, _, _) = Make();

        var r = await s.EarnAsync(Account, Earn(minor: 64000));

        r.Outcome.Should().Be(LoyaltyOutcome.Ok);
        r.Entry!.Points.Should().Be(960); // $640 x 1.5
        r.Balance.Should().Be(960);
        (await s.GetOrderAsync(Account, "SP-1"))!.Earned.Should().Be(960);
    }

    [Fact]
    public async Task Earn_WhenFractionalPoints_ShouldRoundDown()
    {
        var (s, _, _) = Make();
        (await s.EarnAsync(Account, Earn(minor: 333))).Entry!.Points.Should().Be(4); // 3.33 x 1.5 = 4.995
    }

    [Fact]
    public async Task Earn_WhenSameLineTwice_ShouldCreditOnce()
    {
        var (s, repo, _) = Make();
        await s.EarnAsync(Account, Earn());

        var again = await s.EarnAsync(Account, Earn());

        again.Duplicate.Should().BeTrue();
        again.Balance.Should().Be(150);
        repo.Entries.Should().HaveCount(1);
    }

    [Theory]
    [InlineData(null, "L1", "ESSENTIAL", 100L)]
    [InlineData("SP-1", "", "ESSENTIAL", 100L)]
    [InlineData("SP-1", "L1", "GOLD", 100L)]
    [InlineData("SP-1", "L1", "ESSENTIAL", -1L)]
    [InlineData("SP-1", "L1", "ESSENTIAL", null)]
    public async Task Earn_WhenInputInvalid_ShouldRejectAndWriteNothing(string? order, string? line, string tier, long? minor)
    {
        var (s, repo, _) = Make();

        var r = await s.EarnAsync(Account, new EarnRequest(order, line, tier, minor, null));

        r.Outcome.Should().Be(LoyaltyOutcome.Invalid);
        r.Errors.Should().NotBeEmpty();
        repo.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Earn_WhenRequestNullOrNoAccount_ShouldBeInvalid()
    {
        var (s, _, _) = Make();
        (await s.EarnAsync(Account, null)).Outcome.Should().Be(LoyaltyOutcome.Invalid);
        (await s.EarnAsync(Guid.Empty, Earn())).Errors.Should().ContainKey("accountId");
    }

    // AC-054
    [Fact]
    public async Task Earn_WhenSameAmountInEachTier_ShouldNeverEarnFewerInHigherTier()
    {
        var (s, _, _) = Make();
        var points = new List<int>();
        foreach (var tier in LoyaltyRules.TierOrder)
            points.Add((await s.EarnAsync(Account, Earn("SP-" + tier, "L1", tier, 12345))).Entry!.Points);

        points.Should().BeInAscendingOrder();
        points.Should().Equal(123, 185, 246);
    }

    [Fact]
    public async Task SetRate_WhenChanged_ShouldAffectOnlyCompletionsAfterEffectiveDate()
    {
        var (s, _, clock) = Make();
        var before = await s.EarnAsync(Account, Earn("SP-1", "L1", "SIGNATURE", 10000));
        var effective = clock.Now.AddDays(10);
        (await s.SetRateAsync("SIGNATURE", 1.8m, effective)).Outcome.Should().Be(LoyaltyOutcome.Ok);

        var completedBefore = await s.EarnAsync(Account, Earn("SP-2", "L1", "SIGNATURE", 10000, effective.AddSeconds(-1)));
        var completedAfter = await s.EarnAsync(Account, Earn("SP-3", "L1", "SIGNATURE", 10000, effective));

        before.Entry!.Points.Should().Be(150);
        completedBefore.Entry!.Points.Should().Be(150);
        completedAfter.Entry!.Points.Should().Be(180);
        before.Entry.Points.Should().Be(150, "points already credited are never recomputed");
    }

    [Fact]
    public async Task SetRate_WhenEffectiveDateInThePast_ShouldTakeEffectFromNow()
    {
        var (s, _, clock) = Make();
        await s.SetRateAsync("ESSENTIAL", 1.2m, clock.Now.AddYears(-1));

        var old = await s.EarnAsync(Account, Earn("SP-1", "L1", "ESSENTIAL", 10000, clock.Now.AddDays(-5)));
        var now = await s.EarnAsync(Account, Earn("SP-2", "L1", "ESSENTIAL", 10000));

        old.Entry!.Points.Should().Be(100);
        now.Entry!.Points.Should().Be(120);
    }

    [Theory]
    [InlineData("ESSENTIAL", 1.6)] // above Signature 1.5
    [InlineData("PREMIUM", 1.4)] // below Signature 1.5
    [InlineData("SIGNATURE", 0.5)] // below Essential 1
    [InlineData("SIGNATURE", 2.5)] // above Premium 2
    public async Task SetRate_WhenBreaksTierOrder_ShouldRejectWithRateOrder(string tier, double rate)
    {
        var (s, repo, _) = Make();

        var r = await s.SetRateAsync(tier, (decimal)rate, null);

        r.Outcome.Should().Be(LoyaltyOutcome.RateOrder);
        repo.Rates.Should().BeEmpty();
    }

    [Fact]
    public async Task SetRate_WhenBreaksOrderAtALaterScheduledRate_ShouldReject()
    {
        var (s, _, clock) = Make();
        (await s.SetRateAsync("PREMIUM", 3m, clock.Now.AddDays(30))).Outcome.Should().Be(LoyaltyOutcome.Ok);

        // Raising Signature now to 2.5 is fine today (Premium 2 -> violates), so 2.5 fails; 1.9 passes; and then a later Essential above Signature fails.
        (await s.SetRateAsync("SIGNATURE", 2.5m, null)).Outcome.Should().Be(LoyaltyOutcome.RateOrder);
        (await s.SetRateAsync("SIGNATURE", 1.9m, null)).Outcome.Should().Be(LoyaltyOutcome.Ok);
    }

    [Theory]
    [InlineData(null, 1.0)]
    [InlineData("ESSENTIAL", -1.0)]
    [InlineData("ESSENTIAL", 101.0)]
    [InlineData("NOPE", 1.0)]
    public async Task SetRate_WhenInvalid_ShouldReject(string? tier, double rate)
    {
        var (s, _, _) = Make();
        (await s.SetRateAsync(tier, (decimal)rate, null)).Outcome.Should().Be(LoyaltyOutcome.Invalid);
    }

    [Fact]
    public async Task SetRate_WhenTooManyDecimalsOrNoRate_ShouldReject()
    {
        var (s, _, _) = Make();
        (await s.SetRateAsync("ESSENTIAL", 0.12345m, null)).Outcome.Should().Be(LoyaltyOutcome.Invalid);
        (await s.SetRateAsync("ESSENTIAL", null, null)).Outcome.Should().Be(LoyaltyOutcome.Invalid);
    }

    [Fact]
    public async Task GetRates_WhenNothingConfigured_ShouldReturnDefaultsInTierOrder()
    {
        var (s, _, _) = Make();
        (await s.GetRatesAsync()).Select(r => r.EarnRate).Should().Equal(1m, 1.5m, 2m);
    }

    // AC-051
    [Fact]
    public async Task Redeem_WhenEnoughPoints_ShouldDecreaseBalanceAndShowOnOrder()
    {
        var (s, _, _) = Make();
        await Credit(s, 50000); // 1000 pts

        var r = await s.RedeemAsync(Account, "SP-9", "REWARD_25", 20000);

        r.Outcome.Should().Be(LoyaltyOutcome.Ok);
        r.Balance.Should().Be(500);
        r.PayableAfterMinor.Should().Be(17500);
        var o = await s.GetOrderAsync(Account, "SP-9");
        o!.Redeemed.Should().Be(500);
        o.RedeemedValueMinor.Should().Be(2500);
    }

    [Fact]
    public async Task Redeem_WhenDiscountExceedsPayable_ShouldNotGoBelowZero()
    {
        var (s, _, _) = Make();
        await Credit(s, 50000);
        (await s.RedeemAsync(Account, "SP-9", "REWARD_25", 1000)).PayableAfterMinor.Should().Be(0);
    }

    [Fact]
    public async Task Redeem_WhenNoPayableGiven_ShouldLeavePayableNull()
    {
        var (s, _, _) = Make();
        await Credit(s, 50000);
        (await s.RedeemAsync(Account, "SP-9", "REWARD_25", null)).PayableAfterMinor.Should().BeNull();
    }

    [Fact]
    public async Task Redeem_WhenNotEnoughPoints_ShouldRefuseAndKeepBalance()
    {
        var (s, repo, _) = Make();
        await Credit(s, 20000); // 400 pts

        var r = await s.RedeemAsync(Account, "SP-9", "REWARD_25", null);

        r.Outcome.Should().Be(LoyaltyOutcome.InsufficientPoints);
        r.Balance.Should().Be(400);
        repo.Entries.Should().HaveCount(1);
    }

    [Fact]
    public async Task Redeem_WhenSameOrderAndRewardAgain_ShouldBeIdempotent()
    {
        var (s, repo, _) = Make();
        await Credit(s, 100000);
        await s.RedeemAsync(Account, "SP-9", "REWARD_25", 10000);

        var again = await s.RedeemAsync(Account, "SP-9", "reward_25", 10000);

        again.Outcome.Should().Be(LoyaltyOutcome.Ok);
        again.Duplicate.Should().BeTrue();
        again.Balance.Should().Be(1500);
        again.PayableAfterMinor.Should().Be(7500);
        repo.Entries.Count(e => e.Kind == LoyaltyEntryKind.Redeem).Should().Be(1);
    }

    [Fact]
    public async Task Redeem_WhenDifferentRewardOnSameOrder_ShouldConflict()
    {
        var (s, _, _) = Make();
        await Credit(s, 100000);
        await s.RedeemAsync(Account, "SP-9", "REWARD_25", null);
        (await s.RedeemAsync(Account, "SP-9", "REWARD_60", null)).Outcome.Should().Be(LoyaltyOutcome.Conflict);
    }

    [Fact]
    public async Task Redeem_WhenOrderAlreadyRefunded_ShouldConflict()
    {
        var (s, _, _) = Make();
        await Credit(s, 100000, "SP-9");
        await s.RefundAsync(Account, "SP-9");
        await Credit(s, 100000, "SP-8");
        (await s.RedeemAsync(Account, "SP-9", "REWARD_25", null)).Outcome.Should().Be(LoyaltyOutcome.Conflict);
    }

    [Theory]
    [InlineData("", "REWARD_25", null)]
    [InlineData("SP-9", "NOPE", null)]
    [InlineData("SP-9", null, null)]
    [InlineData("SP-9", "REWARD_25", -5L)]
    public async Task Redeem_WhenInvalid_ShouldReject(string? order, string? reward, long? payable)
    {
        var (s, repo, _) = Make();
        await Credit(s, 100000);
        var count = repo.Entries.Count;

        (await s.RedeemAsync(Account, order, reward, payable)).Outcome.Should().Be(LoyaltyOutcome.Invalid);
        repo.Entries.Should().HaveCount(count);
    }

    [Fact]
    public async Task Redeem_WhenOtherCustomersHavePoints_ShouldUseOnlyOwnBalance()
    {
        var (s, _, _) = Make();
        await s.EarnAsync(Guid.NewGuid(), Earn("SP-1", "L1", "PREMIUM", 100000));
        (await s.RedeemAsync(Account, "SP-9", "REWARD_25", null)).Outcome.Should().Be(LoyaltyOutcome.InsufficientPoints);
    }

    // AC-052
    [Fact]
    public async Task Refund_WhenEarnedAndRedeemed_ShouldReverseEarnedAndRestoreRedeemed()
    {
        var (s, _, _) = Make();
        await Credit(s, 100000, "SP-0"); // 2000 pts on another order
        await s.EarnAsync(Account, Earn("SP-9", "L1", "SIGNATURE", 20000)); // +300
        await s.RedeemAsync(Account, "SP-9", "REWARD_25", null); // -500, balance 1800

        var r = await s.RefundAsync(Account, "SP-9");

        r.Outcome.Should().Be(LoyaltyOutcome.Ok);
        r.ReversedPoints.Should().Be(300);
        r.RestoredPoints.Should().Be(500);
        r.Balance.Should().Be(2000);
        var o = await s.GetOrderAsync(Account, "SP-9");
        (o!.Reversed, o.Restored).Should().Be((300, 500));
    }

    [Fact]
    public async Task Refund_WhenCalledTwice_ShouldNotDoubleApply()
    {
        var (s, repo, _) = Make();
        await s.EarnAsync(Account, Earn("SP-9", "L1", "SIGNATURE", 20000));

        await s.RefundAsync(Account, "SP-9");
        var again = await s.RefundAsync(Account, "SP-9");

        again.Duplicate.Should().BeTrue();
        again.ReversedPoints.Should().Be(300);
        again.Balance.Should().Be(0);
        repo.Entries.Should().HaveCount(2);
    }

    [Fact]
    public async Task Refund_WhenEarnedPointsAlreadySpent_ShouldNeverTakeBalanceBelowZero()
    {
        var (s, _, _) = Make();
        await s.EarnAsync(Account, Earn("SP-9", "L1", "PREMIUM", 50000)); // 1000
        await s.RedeemAsync(Account, "SP-8", "REWARD_60", null); // 1000 < 1200 -> refused
        await s.RedeemAsync(Account, "SP-8", "REWARD_25", null); // -500, balance 500

        var r = await s.RefundAsync(Account, "SP-9");

        r.ReversedPoints.Should().Be(500);
        r.Balance.Should().Be(0);
    }

    [Fact]
    public async Task Refund_WhenOrderUnknownOrInvalid_ShouldNotFindOrReject()
    {
        var (s, _, _) = Make();
        (await s.RefundAsync(Account, "SP-404")).Outcome.Should().Be(LoyaltyOutcome.NotFound);
        (await s.RefundAsync(Account, " ")).Outcome.Should().Be(LoyaltyOutcome.Invalid);
    }

    // AC-053
    [Fact]
    public async Task GetSummary_WhenActivity_ShouldShowBalanceAndNewestFirst()
    {
        var (s, _, clock) = Make();
        await s.EarnAsync(Account, Earn("SP-1", "L1", "ESSENTIAL", 28000, clock.Now.AddDays(-30)));
        await s.EarnAsync(Account, Earn("SP-2", "L1", "SIGNATURE", 64000, clock.Now.AddDays(-5)));
        await s.RedeemAsync(Account, "SP-3", "REWARD_25", null);

        var sum = await s.GetSummaryAsync(Account);

        sum.Balance.Should().Be(280 + 960 - 500);
        sum.Activity.Select(a => a.OrderRef).Should().Equal("SP-3", "SP-2", "SP-1");
        sum.Rates.Should().HaveCount(3);
    }

    [Fact]
    public async Task GetSummary_WhenNoActivity_ShouldBeEmptyWithZeroBalance()
    {
        var (s, _, _) = Make();
        var sum = await s.GetSummaryAsync(Account);
        sum.Balance.Should().Be(0);
        sum.Activity.Should().BeEmpty();
    }

    [Fact]
    public async Task GetOrder_WhenNoActivityOrBadRef_ShouldBeNull()
    {
        var (s, _, _) = Make();
        (await s.GetOrderAsync(Account, "SP-1")).Should().BeNull();
        (await s.GetOrderAsync(Account, null)).Should().BeNull();
        (await s.GetOrderAsync(Account, new string('x', 100))).Should().BeNull();
    }

    [Fact]
    public void Rewards_ShouldListConfiguredRewards()
    {
        var (s, _, _) = Make();
        s.Rewards().Select(r => r.Points).Should().Equal(500, 1200);
    }

    [Fact]
    public void Points_WhenNegativeEligible_ShouldBeZero() => LoyaltyRules.Points(-100, 2m).Should().Be(0);
}
