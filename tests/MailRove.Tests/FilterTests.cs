using MailRove.Filtering;
using MailRove.Models;

namespace MailRove.Tests;

public class TextGroupMatcherTests
{
    private static TextGroupMatcher Group(LogicalOperator op, params (TextMatchMode Mode, string Value)[] conditions) =>
        TextGroupMatcher.Compile(new TextFilterGroup
        {
            Operator = op,
            Conditions = conditions.Select(c => new TextCondition(c.Mode, c.Value)).ToList()
        }, "test");

    [Theory]
    [InlineData(TextMatchMode.Contains, "ras", "Richiesta accesso RAS urgente", true)]
    [InlineData(TextMatchMode.Contains, "vpn", "Richiesta accesso RAS", false)]
    [InlineData(TextMatchMode.NotContains, "vpn", "Richiesta accesso RAS", true)]
    [InlineData(TextMatchMode.NotContains, "RAS", "richiesta ras", false)]
    [InlineData(TextMatchMode.Equals, "richiesta accesso ras", "  Richiesta accesso RAS ", true)]
    [InlineData(TextMatchMode.Equals, "richiesta", "Richiesta accesso", false)]
    [InlineData(TextMatchMode.StartsWith, "re:", "RE: Ticket 42", true)]
    [InlineData(TextMatchMode.StartsWith, "ticket", "RE: Ticket 42", false)]
    [InlineData(TextMatchMode.EndsWith, "42", "RE: Ticket 42", true)]
    [InlineData(TextMatchMode.EndsWith, "RE", "RE: Ticket 42", false)]
    [InlineData(TextMatchMode.Regex, @"ticket\s+\d{2}\b", "RE: TICKET 42", true)]
    [InlineData(TextMatchMode.Regex, @"^\d+$", "RE: TICKET 42", false)]
    public void Single_condition_modes(TextMatchMode mode, string value, string text, bool expected) =>
        Assert.Equal(expected, Group(LogicalOperator.And, (mode, value)).Matches(text));

    [Fact]
    public void And_requires_all_conditions()
    {
        var g = Group(LogicalOperator.And, (TextMatchMode.Contains, "accesso"), (TextMatchMode.NotContains, "annullata"));
        Assert.True(g.Matches("Richiesta accesso RAS"));
        Assert.False(g.Matches("Richiesta accesso annullata"));
        Assert.False(g.Matches("Altro"));
    }

    [Fact]
    public void Or_requires_at_least_one_condition()
    {
        var g = Group(LogicalOperator.Or, (TextMatchMode.StartsWith, "ras"), (TextMatchMode.EndsWith, "urgente"));
        Assert.True(g.Matches("RAS nuovo"));
        Assert.True(g.Matches("richiesta urgente"));
        Assert.False(g.Matches("richiesta normale"));
    }

    [Fact]
    public void Empty_values_are_ignored_and_empty_group_matches_everything()
    {
        var g = Group(LogicalOperator.And, (TextMatchMode.Contains, ""), (TextMatchMode.Equals, ""));
        Assert.True(g.IsEmpty);
        Assert.True(g.Matches(null));
        Assert.True(g.Matches("qualsiasi"));
    }

    [Fact]
    public void Null_text_is_treated_as_empty()
    {
        Assert.False(Group(LogicalOperator.And, (TextMatchMode.Contains, "x")).Matches(null));
        Assert.True(Group(LogicalOperator.And, (TextMatchMode.NotContains, "x")).Matches(null));
    }

    [Fact]
    public void Invalid_regex_raises_validation_error()
    {
        var ex = Assert.Throws<FilterValidationException>(() => Group(LogicalOperator.And, (TextMatchMode.Regex, "([a-z")));
        Assert.Contains("test", ex.Message);
    }

    [Fact]
    public void Catastrophic_regex_times_out_and_is_counted_as_no_match()
    {
        var g = Group(LogicalOperator.And, (TextMatchMode.Regex, @"^(a+)+$"));
        var evil = new string('a', 40) + "!";
        Assert.False(g.Matches(evil));
        Assert.Equal(1, g.RegexTimeouts);
    }
}

public class DateRangeResolverTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 15, 0, 0);

    [Fact]
    public void All_dates_is_unbounded() =>
        Assert.True(DateRangeResolver.Resolve(new DateFilter { Kind = DateRangeKind.All }, Now).IsUnbounded);

    [Theory]
    [InlineData(DateRangeKind.Last7Days, 7)]
    [InlineData(DateRangeKind.Last30Days, 30)]
    [InlineData(DateRangeKind.Last90Days, 90)]
    [InlineData(DateRangeKind.Last365Days, 365)]
    public void Last_n_days_is_rolling_window(DateRangeKind kind, int days)
    {
        var r = DateRangeResolver.Resolve(new DateFilter { Kind = kind }, Now);
        Assert.Equal(Now.AddDays(-days), r.Start);
        Assert.Null(r.EndExclusive);
        Assert.True(r.Contains(Now.AddDays(-days).AddMinutes(1)));
        Assert.False(r.Contains(Now.AddDays(-days).AddMinutes(-1)));
    }

    [Fact]
    public void Current_year_starts_on_january_first()
    {
        var r = DateRangeResolver.Resolve(new DateFilter { Kind = DateRangeKind.CurrentYear }, Now);
        Assert.Equal(new DateTime(2026, 1, 1), r.Start);
        Assert.False(r.Contains(new DateTime(2025, 12, 31, 23, 59, 59)));
        Assert.True(r.Contains(new DateTime(2026, 1, 1)));
    }

    [Fact]
    public void Custom_range_includes_whole_days()
    {
        var r = DateRangeResolver.Resolve(new DateFilter
        {
            Kind = DateRangeKind.Custom,
            From = new DateTime(2026, 3, 1, 18, 0, 0),
            To = new DateTime(2026, 3, 31, 1, 0, 0)
        }, Now);
        Assert.True(r.Contains(new DateTime(2026, 3, 1, 0, 0, 0)));
        Assert.True(r.Contains(new DateTime(2026, 3, 31, 23, 59, 59)));
        Assert.False(r.Contains(new DateTime(2026, 4, 1)));
        Assert.False(r.Contains(new DateTime(2026, 2, 28, 23, 59, 59)));
    }

    [Fact]
    public void Custom_range_with_open_end()
    {
        var r = DateRangeResolver.Resolve(new DateFilter { Kind = DateRangeKind.Custom, From = new DateTime(2026, 3, 1) }, Now);
        Assert.Null(r.EndExclusive);
        Assert.True(r.Contains(new DateTime(2030, 1, 1)));
    }

    [Fact]
    public void Inverted_custom_range_is_rejected() =>
        Assert.Throws<FilterValidationException>(() => DateRangeResolver.Resolve(
            new DateFilter { Kind = DateRangeKind.Custom, From = new DateTime(2026, 5, 2), To = new DateTime(2026, 5, 1) }, Now));
}

public class MailFilterTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0);

    private static SearchCriteria Criteria() => new()
    {
        Sender = new SenderFilter { Include = { "example.com", "alpha.example" } },
        Subject = new TextFilterGroup { Conditions = { new TextCondition(TextMatchMode.Contains, "RAS") } },
        Body = new TextFilterGroup { Conditions = { new TextCondition(TextMatchMode.Contains, "verifica") } },
        Date = new DateFilter { Kind = DateRangeKind.Last30Days }
    };

    [Fact]
    public void Groups_are_combined_in_and()
    {
        var f = MailFilter.Compile(Criteria(), Now);
        var recent = Now.AddDays(-1);
        Assert.True(f.Matches(recent, "a@example.com", "example.com", "Richiesta RAS", "Serve una verifica"));
        Assert.False(f.Matches(recent, "a@other.example", "other.example", "Richiesta RAS", "Serve una verifica")); // mittente
        Assert.False(f.Matches(recent, "a@example.com", "example.com", "Altro oggetto", "Serve una verifica"));    // oggetto
        Assert.False(f.Matches(recent, "a@example.com", "example.com", "Richiesta RAS", "Nessun controllo"));      // corpo
        Assert.False(f.Matches(Now.AddDays(-40), "a@example.com", "example.com", "Richiesta RAS", "verifica"));    // data
    }

    [Fact]
    public void RequiresBody_only_when_body_conditions_present()
    {
        Assert.True(MailFilter.Compile(Criteria(), Now).RequiresBody);
        var c = Criteria();
        c.Body = new TextFilterGroup();
        Assert.False(MailFilter.Compile(c, Now).RequiresBody);
    }
}

public class FolderSelectionResolverTests
{
    private static FolderNode N(string id, string path, SpecialFolderKind kind = SpecialFolderKind.None, params FolderNode[] children)
    {
        var n = new FolderNode { EntryId = id, StoreId = "S", Name = path.Split('\\').Last(), Path = path, Kind = kind };
        n.Children.AddRange(children);
        return n;
    }

    private static FolderNode Tree() =>
        N("root", @"\\Box", SpecialFolderKind.Root,
            N("inbox", @"\\Box\Inbox", SpecialFolderKind.Inbox,
                N("sub1", @"\\Box\Inbox\Fornitori"),
                N("sub2", @"\\Box\Inbox\Clienti", SpecialFolderKind.None, N("sub3", @"\\Box\Inbox\Clienti\2026"))),
            N("sent", @"\\Box\Sent", SpecialFolderKind.SentMail),
            N("deleted", @"\\Box\Deleted", SpecialFolderKind.DeletedItems, N("delsub", @"\\Box\Deleted\Old")),
            N("archive", @"\\Box\Archivio", SpecialFolderKind.Archive));

    [Fact]
    public void All_folders_skips_default_exclusions_and_their_subtrees()
    {
        var targets = FolderSelectionResolver.Resolve(new[] { Tree() }, new FolderSelection { AllFolders = true });
        var ids = targets.Select(t => t.EntryId).ToList();
        Assert.Equal(new[] { "root", "inbox", "sub1", "sub2", "sub3", "archive" }, ids);
    }

    [Fact]
    public void Exclusions_can_be_changed_by_the_user()
    {
        var targets = FolderSelectionResolver.Resolve(new[] { Tree() },
            new FolderSelection { AllFolders = true, ExcludedSpecialFolders = new() { SpecialFolderKind.Junk } });
        Assert.Contains(targets, t => t.EntryId == "sent");
        Assert.Contains(targets, t => t.EntryId == "delsub");
    }

    [Fact]
    public void Selected_folder_with_subfolders()
    {
        var sel = new FolderSelection
        {
            AllFolders = false,
            IncludeSubfolders = true,
            SelectedFolders = { new FolderRef { EntryId = "inbox", StoreId = "S" } }
        };
        Assert.Equal(new[] { "inbox", "sub1", "sub2", "sub3" }, FolderSelectionResolver.Resolve(new[] { Tree() }, sel).Select(t => t.EntryId));
    }

    [Fact]
    public void Selected_folder_without_subfolders()
    {
        var sel = new FolderSelection { AllFolders = false, IncludeSubfolders = false, SelectedFolders = { new FolderRef { EntryId = "inbox", StoreId = "S" } } };
        Assert.Equal(new[] { "inbox" }, FolderSelectionResolver.Resolve(new[] { Tree() }, sel).Select(t => t.EntryId));
    }

    [Fact]
    public void Overlapping_selection_produces_no_duplicate_folders()
    {
        var sel = new FolderSelection
        {
            AllFolders = false,
            IncludeSubfolders = true,
            SelectedFolders =
            {
                new FolderRef { EntryId = "inbox", StoreId = "S" },
                new FolderRef { EntryId = "sub2", StoreId = "S" },
                new FolderRef { EntryId = "sub3", StoreId = "S" }
            }
        };
        var targets = FolderSelectionResolver.Resolve(new[] { Tree() }, sel);
        Assert.Equal(targets.Count, targets.Select(t => t.Key).Distinct().Count());
        Assert.Equal(4, targets.Count);
    }

    [Fact]
    public void Explicitly_selected_excluded_folder_is_included()
    {
        var sel = new FolderSelection { AllFolders = false, SelectedFolders = { new FolderRef { EntryId = "sent", StoreId = "S" } } };
        Assert.Equal(new[] { "sent" }, FolderSelectionResolver.Resolve(new[] { Tree() }, sel).Select(t => t.EntryId));
    }

    [Fact]
    public void Selection_falls_back_to_path_when_entry_id_changed()
    {
        var sel = new FolderSelection { AllFolders = false, IncludeSubfolders = false, SelectedFolders = { new FolderRef { EntryId = "old-id", StoreId = "S", Path = @"\\Box\Archivio" } } };
        Assert.Equal(new[] { "archive" }, FolderSelectionResolver.Resolve(new[] { Tree() }, sel).Select(t => t.EntryId));
    }
}
