using Qtkd.Api.Contracts;

namespace Qtkd.Api.Tests.Contracts;

/// <summary>Quy tắc ngày của Phụ lục so với Hợp đồng gốc (UC-25 bước 5, TASK-58.1).</summary>
public class AddendumRulesTests
{
    /// <summary>Hợp đồng gốc 2027-01-01 đến 2027-11-30.</summary>
    private static readonly Contract Parent = new()
    {
        Code = "HD-RULES",
        Name = "Hợp đồng gốc",
        EffectiveDate = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
        ExpiryDate = new DateTimeOffset(2027, 11, 30, 0, 0, 0, TimeSpan.Zero),
    };

    private static Dictionary<string, string[]> Validate(DateOnly effectiveDate, DateOnly newEndDate)
    {
        var errors = new Dictionary<string, string[]>();
        AddendumRules.ValidateTerms(Parent, [AddendumRules.TermChange], effectiveDate, newEndDate, errors);
        return errors;
    }

    [Fact]
    public void Invalid_renewal_end_date_does_not_add_a_false_effective_date_error()
    {
        var errors = Validate(new DateOnly(2027, 9, 1), new DateOnly(2027, 6, 30));

        Assert.True(errors.ContainsKey("newEndDate"));
        Assert.False(errors.ContainsKey("effectiveDate"));
    }

    [Fact]
    public void Effective_date_after_the_current_term_is_still_reported_when_the_renewal_end_date_is_invalid()
    {
        var errors = Validate(new DateOnly(2027, 12, 15), new DateOnly(2027, 6, 30));

        Assert.True(errors.ContainsKey("newEndDate"));
        Assert.True(errors.ContainsKey("effectiveDate"));
    }

    [Fact]
    public void Effective_date_within_a_valid_renewed_term_is_accepted()
    {
        var errors = Validate(new DateOnly(2028, 3, 1), new DateOnly(2028, 6, 30));

        Assert.Empty(errors);
    }
}
