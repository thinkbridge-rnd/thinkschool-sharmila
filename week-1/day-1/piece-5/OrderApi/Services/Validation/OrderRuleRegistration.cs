namespace OrderApi.Services.Validation;

/// <summary>
/// The ONE list of order rules. Program.cs calls this, and so do the unit tests,
/// so a new rule is picked up everywhere by adding one line here.
/// </summary>
public static class OrderRuleRegistration
{
    public static IServiceCollection AddOrderRules(this IServiceCollection services)
    {
        // Scoped (one per request) like OrderService, so a future rule can safely
        // depend on the repository / DbContext.
        services.AddScoped<IOrderRule, CustomerCanOrderRule>();
        services.AddScoped<IOrderRule, ItemListRule>();
        services.AddScoped<IOrderRule, QuantityRangeRule>();
        services.AddScoped<IOrderRule, ProductAvailableRule>();
        services.AddScoped<IOrderRule, StockAvailableRule>();
        return services;
    }
}
