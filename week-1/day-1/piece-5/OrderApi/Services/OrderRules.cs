namespace OrderApi.Services;

/// <summary>
/// Every "magic number" from the legacy controller, given a name in one place.
/// If the business changes a rule, this is the only file that changes.
/// </summary>
public static class OrderRules
{
    // Order limits
    public const int MaxDistinctItems = 50;
    public const int MinQuantityPerLine = 1;
    public const int MaxQuantityPerLine = 100;

    // Tax
    public const decimal TaxRate = 0.0825m;

    // Bulk (per-line) discounts
    public const int LargeBulkQuantity = 10;
    public const decimal LargeBulkDiscountRate = 0.05m;
    public const int SmallBulkQuantity = 5;
    public const decimal SmallBulkDiscountRate = 0.02m;

    // VIP discount
    public const decimal VipThreshold = 200m;
    public const decimal VipDiscountRate = 0.03m;

    // Shipping
    public const decimal FreeShippingThreshold = 75m;
    public const decimal StandardShippingFee = 9.99m;
    public const decimal BackOrderShippingFee = 14.99m;
    public const decimal ExpressSurcharge = 19.95m;

    // Codes the API accepts (compared case-insensitively)
    public const string ExpressShipping = "EXPRESS";
    public const string CardPayment = "CARD";
    public const string InvoicePayment = "INVOICE";
    public const string PercentCoupon = "PERCENT";
}

/// <summary>Order status values, instead of string literals scattered around.</summary>
public static class OrderStatus
{
    public const string Pending = "Pending";
    public const string BackOrder = "BackOrder";
    public const string AwaitingPayment = "AwaitingPayment";
}
