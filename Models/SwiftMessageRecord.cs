namespace SwiftParser.Api.Models;

public class SwiftMessageRecord
{
    public long Id { get; set; }
    public string? Sender { get; set; }
    public string? Receiver { get; set; }
    public string? Reference { get; set; }
    public string? ValueDate { get; set; }
    public string? Currency { get; set; }
    public decimal? Amount { get; set; }
    public string? BankOperationCode { get; set; }
    public string? OrderingCustomer { get; set; }
    public string? Beneficiary { get; set; }
    public string? RemittanceInfo { get; set; }
    public string? Block1Raw { get; set; }
    public string? Block2Raw { get; set; }
    public string? Block4Raw { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}
