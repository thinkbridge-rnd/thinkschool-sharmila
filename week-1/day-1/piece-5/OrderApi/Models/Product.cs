namespace OrderApi.Models;

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsActive { get; set; }
    public bool AllowBackOrder { get; set; }
    public bool IsTaxable { get; set; }
}