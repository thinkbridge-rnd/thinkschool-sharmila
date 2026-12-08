namespace OrderApi.Models;

public class Customer
{
    public int Id { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;

    public bool IsVip { get; set; }
    public bool IsActive { get; set; }
    public bool CreditHold { get; set; }
    public bool IsPriceOverrideAllowed { get; set; }

    public DateTime? LastOrderDate { get; set; }
    public int OrderCount { get; set; }
}