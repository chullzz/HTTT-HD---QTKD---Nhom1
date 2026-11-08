namespace Qtkd.Api.Customers;

public class Customer
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string TaxCode { get; set; }
    public required string Address { get; set; }
    public required string Representative { get; set; }
    public string? Position { get; set; }
    public required string ContactPerson { get; set; }
    public required string Phone { get; set; }
    public string? Email { get; set; }
    public CustomerStatus Status { get; set; } = CustomerStatus.Active;
}

public enum CustomerStatus { Active, Suspended }
