using FluentAssertions;
using NSubstitute;
using Spark.Application.Identity;
using Spark.Domain.Identity;

namespace Spark.Application.Tests.Identity;

public class AccountServiceTests
{
    private sealed class FakeClock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeRepo : IAccountRepository
    {
        public List<Account> Accounts { get; } = [];
        public List<QueuedEmail> Emails { get; } = [];
        public int Saves { get; private set; }
        public Task<Account?> FindByEmailAsync(string e, CancellationToken ct = default) =>
            Task.FromResult(Accounts.FirstOrDefault(a => a.NormalizedEmail == e));
        public Task AddRegistrationAsync(Account a, QueuedEmail m, CancellationToken ct = default) { Accounts.Add(a); Emails.Add(m); return Task.CompletedTask; }
        public Task SaveAsync(Account a, CancellationToken ct = default) { Saves++; return Task.CompletedTask; }
    }

    private const string GoodPassword = "Correct-Horse-9";
    private readonly FakeRepo _repo = new();
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
    private readonly AccountService _sut;

    public AccountServiceTests() =>
        _sut = new AccountService(_repo, new Pbkdf2PasswordHasher(), _clock);

    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private async Task<string> RegisterAsync(string? email = null)
    {
        email ??= UniqueEmail();
        (await _sut.RegisterAsync(new RegisterRequest(email, GoodPassword, "Jordan Rivera"))).Outcome.Should().Be(RegisterOutcome.Accepted);
        return email;
    }

    // ---- AC-002 ----
    [Fact]
    public async Task RegisterAsync_WhenValid_ShouldCreateAccountHashPasswordAndQueueVerificationEmail()
    {
        var email = UniqueEmail();

        var r = await _sut.RegisterAsync(new RegisterRequest("  " + email.ToUpperInvariant() + " ", GoodPassword, " Jordan Rivera "));

        r.Outcome.Should().Be(RegisterOutcome.Accepted);
        var acct = _repo.Accounts.Should().ContainSingle().Subject;
        acct.NormalizedEmail.Should().Be(email);
        acct.Name.Should().Be("Jordan Rivera");
        acct.EmailVerified.Should().BeFalse();
        acct.PasswordHash.Should().NotContain(GoodPassword).And.StartWith("v1.");
        var mail = _repo.Emails.Should().ContainSingle().Subject;
        mail.AccountId.Should().Be(acct.Id);
        mail.Template.Should().Be("verify-email");
        mail.SentAt.Should().BeNull();
        acct.VerificationTokenHash.Should().NotBe(mail.Token); // only the hash is stored on the account
        acct.VerificationExpiresAt.Should().Be(_clock.Now.AddHours(24));
    }

    [Theory]
    [InlineData("short1!")]
    [InlineData("nonumberhere!!!")]
    [InlineData("nosymbol123456")]
    [InlineData("")]
    [InlineData(null)]
    public async Task RegisterAsync_WhenPasswordNotCompliant_ShouldReturnPolicyErrorAndCreateNothing(string? pw)
    {
        var r = await _sut.RegisterAsync(new RegisterRequest(UniqueEmail(), pw, "Jordan"));

        r.Outcome.Should().Be(RegisterOutcome.PasswordPolicy);
        r.Errors.Should().ContainKey("password");
        _repo.Accounts.Should().BeEmpty();
        _repo.Emails.Should().BeEmpty();
    }

    [Theory]
    [InlineData("jordan@", "Jordan", "email")]
    [InlineData("", "Jordan", "email")]
    [InlineData(null, "Jordan", "email")]
    [InlineData("a@b.com", " ", "name")]
    [InlineData("a@b.com", null, "name")]
    public async Task RegisterAsync_WhenEmailOrNameInvalid_ShouldReturnFieldErrors(string? email, string? name, string field)
    {
        var r = await _sut.RegisterAsync(new RegisterRequest(email, GoodPassword, name));

        r.Outcome.Should().Be(RegisterOutcome.Invalid);
        r.Errors.Should().ContainKey(field);
        _repo.Accounts.Should().BeEmpty();
    }

    [Fact]
    public async Task RegisterAsync_WhenFieldsTooLong_ShouldReject()
    {
        (await _sut.RegisterAsync(new RegisterRequest(new string('a', 250) + "@b.com", GoodPassword, "J"))).Outcome.Should().Be(RegisterOutcome.Invalid);
        (await _sut.RegisterAsync(new RegisterRequest("a@b.com", GoodPassword, new string('n', 101)))).Outcome.Should().Be(RegisterOutcome.Invalid);
        (await _sut.RegisterAsync(new RegisterRequest("a@b.com", GoodPassword + new string('x', 130), "J"))).Outcome.Should().Be(RegisterOutcome.PasswordPolicy);
    }

    [Fact]
    public async Task RegisterAsync_WhenEmailAlreadyRegistered_ShouldAnswerSameWithoutCreatingOrQueueing()
    {
        var email = await RegisterAsync();

        var r = await _sut.RegisterAsync(new RegisterRequest(email.ToUpperInvariant(), GoodPassword, "Other"));

        r.Outcome.Should().Be(RegisterOutcome.Accepted);
        _repo.Accounts.Should().HaveCount(1);
        _repo.Emails.Should().HaveCount(1);
    }

    // ---- AC-003 ----
    [Fact]
    public async Task SignInAsync_WhenCredentialsValid_ShouldStartSessionWithTokens()
    {
        var email = await RegisterAsync();

        var r = await _sut.SignInAsync(new SignInRequest(email, GoodPassword));

        r.Outcome.Should().Be(SignInOutcome.Success);
        r.Tokens!.AccessToken.Should().NotBeNullOrEmpty();
        r.Tokens.RefreshToken.Should().NotBe(r.Tokens.AccessToken);
        r.Tokens.ExpiresAt.Should().Be(_clock.Now.AddMinutes(15));
        _repo.Accounts[0].RefreshTokenHash.Should().NotBeNullOrEmpty().And.NotBe(r.Tokens.RefreshToken);
    }

    [Fact]
    public async Task SignInAsync_WhenEmailCaseDiffers_ShouldStillSucceed()
    {
        var email = await RegisterAsync();

        (await _sut.SignInAsync(new SignInRequest(email.ToUpperInvariant(), GoodPassword))).Outcome.Should().Be(SignInOutcome.Success);
    }

    [Fact]
    public async Task SignInAsync_WhenPriorFailures_ShouldResetCounterOnSuccess()
    {
        var email = await RegisterAsync();
        for (var i = 0; i < 4; i++) await _sut.SignInAsync(new SignInRequest(email, "wrong-password-1!"));

        (await _sut.SignInAsync(new SignInRequest(email, GoodPassword))).Outcome.Should().Be(SignInOutcome.Success);

        _repo.Accounts[0].FailedSignInCount.Should().Be(0);
        (await _sut.SignInAsync(new SignInRequest(email, "wrong-password-1!"))).Outcome.Should().Be(SignInOutcome.InvalidCredentials);
    }

    [Theory]
    [InlineData(null, "x")]
    [InlineData("a@b.com", null)]
    [InlineData("", "")]
    public async Task SignInAsync_WhenMissingInput_ShouldReturnInvalidCredentials(string? email, string? pw)
    {
        (await _sut.SignInAsync(new SignInRequest(email, pw))).Outcome.Should().Be(SignInOutcome.InvalidCredentials);
    }

    // ---- AC-004 ----
    [Fact]
    public async Task SignInAsync_WhenFiveFailuresThenSixthAttempt_ShouldBeThrottledEvenWithCorrectPassword()
    {
        var email = await RegisterAsync();
        for (var i = 0; i < 4; i++)
            (await _sut.SignInAsync(new SignInRequest(email, "wrong-password-1!"))).Outcome.Should().Be(SignInOutcome.InvalidCredentials);

        var fifth = await _sut.SignInAsync(new SignInRequest(email, "wrong-password-1!"));
        var sixth = await _sut.SignInAsync(new SignInRequest(email, GoodPassword));

        fifth.Outcome.Should().Be(SignInOutcome.Throttled);
        sixth.Outcome.Should().Be(SignInOutcome.Throttled);
        sixth.Tokens.Should().BeNull();
        sixth.RetryAfterSeconds.Should().BeInRange(1, 900);
    }

    [Fact]
    public async Task SignInAsync_WhenLockExpires_ShouldAllowSignInAgain()
    {
        var email = await RegisterAsync();
        for (var i = 0; i < 5; i++) await _sut.SignInAsync(new SignInRequest(email, "wrong-password-1!"));
        _clock.Now = _clock.Now.AddMinutes(15).AddSeconds(1);

        (await _sut.SignInAsync(new SignInRequest(email, GoodPassword))).Outcome.Should().Be(SignInOutcome.Success);
    }

    [Fact]
    public async Task SignInAsync_WhenEmailUnknown_ShouldBehaveLikeExistingAccountSoExistenceIsNotRevealed()
    {
        var unknown = UniqueEmail();
        for (var i = 0; i < 4; i++)
            (await _sut.SignInAsync(new SignInRequest(unknown, "wrong-password-1!"))).Outcome.Should().Be(SignInOutcome.InvalidCredentials);

        (await _sut.SignInAsync(new SignInRequest(unknown, "wrong-password-1!"))).Outcome.Should().Be(SignInOutcome.Throttled);
        (await _sut.SignInAsync(new SignInRequest(unknown, GoodPassword))).Outcome.Should().Be(SignInOutcome.Throttled);
        _clock.Now = _clock.Now.AddMinutes(16);
        (await _sut.SignInAsync(new SignInRequest(unknown, "wrong-password-1!"))).Outcome.Should().Be(SignInOutcome.InvalidCredentials);
    }

    // ---- hasher + domain ----
    [Fact]
    public void Pbkdf2PasswordHasher_ShouldSaltVerifyAndRejectMalformedHashes()
    {
        var h = new Pbkdf2PasswordHasher();
        var a = h.Hash("pw-12345678!x");
        var b = h.Hash("pw-12345678!x");

        a.Should().NotBe(b);
        h.Verify("pw-12345678!x", a).Should().BeTrue();
        h.Verify("other", a).Should().BeFalse();
        h.Verify("x", "garbage").Should().BeFalse();
        h.Verify("x", "v1.1.!!!.!!!").Should().BeFalse();
    }

    [Fact]
    public void Account_Create_WhenRequiredFieldMissing_ShouldThrow()
    {
        var now = DateTimeOffset.UtcNow;
        FluentActions.Invoking(() => Account.Create(" ", "n", "h", "t", now)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Account.Create("a@b.c", " ", "h", "t", now)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Account.Create("a@b.c", "n", "", "t", now)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task RegisterAsync_ShouldUseRepositoryOnceAndNeverPassPlainPassword()
    {
        var repo = Substitute.For<IAccountRepository>();
        var sut = new AccountService(repo, new Pbkdf2PasswordHasher());

        await sut.RegisterAsync(new RegisterRequest(UniqueEmail(), GoodPassword, "J"));

        await repo.Received(1).AddRegistrationAsync(
            Arg.Is<Account>(a => !a.PasswordHash.Contains(GoodPassword)), Arg.Any<QueuedEmail>(), Arg.Any<CancellationToken>());
    }
}
