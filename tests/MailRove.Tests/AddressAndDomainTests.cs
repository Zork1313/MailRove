using MailRove.Filtering;

namespace MailRove.Tests;

public class SmtpAddressTests
{
    [Theory]
    [InlineData("Mario.Rossi@Example.COM", "mario.rossi@example.com")]
    [InlineData("  mario@example.com  ", "mario@example.com")]
    [InlineData("SMTP:mario@example.com", "mario@example.com")]
    [InlineData("smtp:Mario@Example.com", "mario@example.com")]
    [InlineData("mailto:mario@example.com", "mario@example.com")]
    [InlineData("Mario Rossi <mario@example.com>", "mario@example.com")]
    [InlineData("\"Rossi, Mario\" <MARIO@EXAMPLE.COM>", "mario@example.com")]
    [InlineData("mario@example.com.", "mario@example.com")]
    public void Normalize_produces_lowercase_plain_address(string input, string expected) =>
        Assert.Equal(expected, SmtpAddress.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-address")]
    [InlineData("@example.com")]
    [InlineData("mario@")]
    [InlineData("mario rossi@example.com")]
    [InlineData("/o=ExchangeLabs/ou=Exchange Administrative Group (FYDIBOHF23SPDLT)/cn=Recipients/cn=abc123-mario")]
    public void Normalize_rejects_invalid_and_exchange_legacy_addresses(string? input) =>
        Assert.Equal(string.Empty, SmtpAddress.Normalize(input));

    [Fact]
    public void Legacy_dn_is_detected_case_insensitively()
    {
        Assert.True(SmtpAddress.IsExchangeLegacyDn("/O=ORG/OU=Site/cn=Recipients/cn=user"));
        Assert.False(SmtpAddress.IsExchangeLegacyDn("user@example.com"));
    }

    [Fact]
    public void GetDomain_returns_normalized_domain() =>
        Assert.Equal("mail.example.com", SmtpAddress.GetDomain("User@MAIL.Example.Com"));

    [Fact]
    public void SelectBest_skips_legacy_dn_and_empty_values() =>
        Assert.Equal("mario@example.com",
            SmtpAddress.SelectBest(null, "", "/o=Org/ou=x/cn=Recipients/cn=mario", "Mario@Example.com", "other@example.org"));

    [Fact]
    public void Idn_domains_are_converted_to_ascii_case_insensitively()
    {
        var upper = SmtpAddress.NormalizeDomain("CAFFÈ.example");
        Assert.StartsWith("xn--", upper);
        Assert.Equal(upper, SmtpAddress.NormalizeDomain("caffè.example"));
        Assert.Equal(upper, SmtpAddress.GetDomain("bar@Caffè.Example"));
    }

    [Theory]
    [InlineData("example.com", "example.com", false, true)]
    [InlineData("EXAMPLE.com", "example.COM", false, true)]
    [InlineData("mail.example.com", "example.com", false, false)]
    [InlineData("mail.example.com", "example.com", true, true)]
    [InlineData("a.b.example.com", "example.com", true, true)]
    [InlineData("notexample.test", "example.com", true, false)]
    [InlineData("example.com.attacker.test", "example.com", true, false)]
    [InlineData("example.co", "example.com", true, false)]
    [InlineData("", "example.com", true, false)]
    public void DomainMatches_exact_and_subdomain(string sender, string filter, bool subdomains, bool expected) =>
        Assert.Equal(expected, SmtpAddress.DomainMatches(sender, filter, subdomains));
}

public class SenderTokenParserTests
{
    [Fact]
    public void Splits_on_comma_semicolon_and_newlines()
    {
        var (valid, invalid) = SenderTokenParser.ParseMany("example.com, @Alpha.example;beta.test\r\nuser@Gamma.test\n\nexample.com");
        Assert.Equal(new[] { "example.com", "alpha.example", "beta.test", "user@gamma.test" }, valid);
        Assert.Empty(invalid);
    }

    [Fact]
    public void Reports_invalid_tokens()
    {
        var (valid, invalid) = SenderTokenParser.ParseMany("example.com; Mario; bad@");
        Assert.Equal(new[] { "example.com" }, valid);
        Assert.Equal(new[] { "Mario", "bad@" }, invalid);
    }

    [Fact]
    public void Distinguishes_domains_and_addresses()
    {
        Assert.Equal(SenderTokenKind.Domain, SenderTokenParser.Parse("@example.com")!.Value.Kind);
        Assert.Equal(SenderTokenKind.Address, SenderTokenParser.Parse("a@example.com")!.Value.Kind);
    }
}

public class SenderMatcherTests
{
    private static SenderMatcher Compile(string[] include, string[]? exclude = null, bool sub = false) =>
        SenderMatcher.Compile(new SenderFilter { Include = include.ToList(), Exclude = (exclude ?? Array.Empty<string>()).ToList(), IncludeSubdomains = sub });

    [Fact]
    public void Multiple_domains_are_combined_in_or()
    {
        var m = Compile(new[] { "example.com", "alpha.example" });
        Assert.True(m.Matches("a@example.com", "example.com"));
        Assert.True(m.Matches("b@alpha.example", "alpha.example"));
        Assert.False(m.Matches("c@beta.test", "beta.test"));
    }

    [Fact]
    public void Subdomains_only_when_enabled()
    {
        Assert.False(Compile(new[] { "example.com" }).Matches("a@mail.example.com", "mail.example.com"));
        Assert.True(Compile(new[] { "example.com" }, sub: true).Matches("a@mail.example.com", "mail.example.com"));
    }

    [Fact]
    public void Full_address_filter_matches_only_that_address()
    {
        var m = Compile(new[] { "boss@example.com" });
        Assert.True(m.Matches("boss@example.com", "example.com"));
        Assert.False(m.Matches("other@example.com", "example.com"));
    }

    [Fact]
    public void Exclusions_win_over_inclusions()
    {
        var m = Compile(new[] { "example.com" }, new[] { "noreply@example.com", "spam.example.com" }, sub: true);
        Assert.True(m.Matches("a@example.com", "example.com"));
        Assert.False(m.Matches("noreply@example.com", "example.com"));
        Assert.False(m.Matches("x@spam.example.com", "spam.example.com"));
    }

    [Fact]
    public void Empty_filter_matches_everything_including_unresolved_senders()
    {
        var m = Compile(Array.Empty<string>());
        Assert.True(m.Matches("", ""));
        Assert.True(m.Matches("a@b.example", "b.example"));
    }

    [Fact]
    public void Exclusion_only_filter()
    {
        var m = Compile(Array.Empty<string>(), new[] { "example.com" });
        Assert.False(m.Matches("a@example.com", "example.com"));
        Assert.True(m.Matches("a@alpha.example", "alpha.example"));
    }

    [Fact]
    public void Invalid_value_raises_validation_error() =>
        Assert.Throws<FilterValidationException>(() => Compile(new[] { "not valid" }));
}
