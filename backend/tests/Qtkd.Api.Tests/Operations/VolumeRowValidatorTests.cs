using Qtkd.Api.Operations;

namespace Qtkd.Api.Tests.Operations;

/// <summary>Luật kiểm tra từng dòng sản lượng (UC-33 A7a/A7b), không cần database.</summary>
public class VolumeRowValidatorTests
{
    private static readonly VolumeServiceRef Active = new(Guid.NewGuid(), "DV01", "Xếp dỡ", "Active", "Container");
    private static readonly VolumeServiceRef Inactive = new(Guid.NewGuid(), "DV02", "Cũ", "Inactive", "Tấn");

    // Kỳ 01-31/03/2027; hợp đồng 15/03/2027 - 31/12/2027 => ngày phát sinh hợp lệ từ 15/03 đến 31/03.
    private static VolumeRowValidator Validator() => new(
        new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 31), new DateOnly(2027, 3, 15), new DateOnly(2027, 12, 31), [Active, Inactive]);

    private static RawVolumeRow Row(
        string? service = "DV01", string? date = "2027-03-20", string? quantity = "5", string? number = "CT-1", string? documentDate = null) =>
        new(2, service, date, quantity, number, documentDate);

    [Fact]
    public void A_complete_row_is_valid_and_takes_the_unit_from_the_service()
    {
        var result = Validator().Validate(Row(documentDate: "2027-03-18"));

        Assert.Empty(result.Errors);
        Assert.NotNull(result.Row);
        Assert.Equal("Container", result.Row.Service.Unit);
        Assert.Equal(new DateOnly(2027, 3, 20), result.Row.OccurrenceDate);
        Assert.Equal(new DateOnly(2027, 3, 18), result.Row.DocumentDate);
    }

    [Theory]
    [InlineData("dv01")]
    [InlineData("  DV01 ")]
    public void Service_code_ignores_case_and_surrounding_spaces(string code) =>
        Assert.NotNull(Validator().Validate(Row(service: code)).Row);

    [Theory]
    [InlineData("2027-03-15")]
    [InlineData("2027-03-31")]
    [InlineData("20/03/2027")]
    [InlineData("1/3/2027x", false)]
    [InlineData("2027-03-14", false)]
    [InlineData("2027-04-01", false)]
    [InlineData("2026-03-20", false)]
    public void Occurrence_date_must_fall_in_both_the_period_and_the_contract_term(string date, bool valid = true)
    {
        var result = Validator().Validate(Row(date: date));

        Assert.Equal(valid, result.Row is not null);
        if (!valid)
        {
            Assert.Equal(VolumeRowValidator.FieldOccurrenceDate, Assert.Single(result.Errors).Field);
        }
    }

    [Theory]
    [InlineData("0.0001")]
    [InlineData("99999999999999.9999")]
    [InlineData("1000")]
    public void Quantity_accepts_positive_numbers_up_to_four_decimals(string quantity) =>
        Assert.NotNull(Validator().Validate(Row(quantity: quantity)).Row);

    [Theory]
    [InlineData("0")]
    [InlineData("0.0000")]
    [InlineData("-1")]
    [InlineData("1.00001")]
    [InlineData("1,5")]
    [InlineData("1e3")]
    [InlineData("100000000000000")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData(null)]
    public void Quantity_rejects_everything_else(string? quantity)
    {
        var result = Validator().Validate(Row(quantity: quantity));

        Assert.Null(result.Row);
        Assert.Equal(VolumeRowValidator.FieldQuantity, Assert.Single(result.Errors).Field);
    }

    [Fact]
    public void Inactive_and_unknown_services_are_rejected_with_different_messages()
    {
        var inactive = Validator().Validate(Row(service: "DV02"));
        var unknown = Validator().Validate(Row(service: "NOPE"));

        Assert.Contains("ngừng sử dụng", Assert.Single(inactive.Errors).Message);
        Assert.Contains("không tồn tại", Assert.Single(unknown.Errors).Message);
    }

    [Fact]
    public void Every_problem_of_a_row_is_reported_at_once()
    {
        var result = Validator().Validate(new RawVolumeRow(9, null, "xx", "-1", null, "yy"));

        Assert.Null(result.Row);
        Assert.Equal(
            [VolumeRowValidator.FieldServiceCode, VolumeRowValidator.FieldOccurrenceDate, VolumeRowValidator.FieldQuantity, VolumeRowValidator.FieldDocumentNumber, VolumeRowValidator.FieldDocumentDate],
            result.Errors.Select(e => e.Field));
        Assert.All(result.Errors, e => Assert.Equal(9, e.RowNumber));
    }

    [Fact]
    public void Document_number_is_required_and_limited_in_length()
    {
        Assert.Equal(VolumeRowValidator.FieldDocumentNumber, Assert.Single(Validator().Validate(Row(number: "  ")).Errors).Field);
        Assert.Null(Validator().Validate(Row(number: new string('A', 101))).Row);
        Assert.NotNull(Validator().Validate(Row(number: new string('A', 100))).Row);
    }

    [Fact]
    public void Document_date_is_optional_but_must_be_a_date_when_given()
    {
        Assert.NotNull(Validator().Validate(Row(documentDate: null)).Row);
        Assert.Equal(VolumeRowValidator.FieldDocumentDate, Assert.Single(Validator().Validate(Row(documentDate: "31/02/2027")).Errors).Field);
    }
}
