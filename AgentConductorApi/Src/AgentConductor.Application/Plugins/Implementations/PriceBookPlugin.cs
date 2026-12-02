using System.ComponentModel;
using AgentConductor.Application.Plugins.Attributes;
using Microsoft.SemanticKernel;

namespace AgentConductor.Application.Plugins.Implementations;

/// <summary>Offline price, discount, tax and FX tables for the strictly sequential "PriceChain" control scenario.</summary>
[Plugin("PriceBook")]
[Description("Looks up product base prices, loyalty discounts, VAT rates and currency conversion rates from the price book.")]
public class PriceBookPlugin
{
    private static readonly Dictionary<string, double> BasePrice = new(StringComparer.OrdinalIgnoreCase)
    {
        ["K-100"] = 41.20, ["K-200"] = 84.50, ["K-300"] = 129.00, ["M-10"] = 15.75,
    };

    private static readonly Dictionary<string, double> Discount = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bronze"] = 0.03, ["Silver"] = 0.07, ["Gold"] = 0.12, ["Platinum"] = 0.18,
    };

    private static readonly Dictionary<string, double> Vat = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Poland"] = 0.23, ["Germany"] = 0.19, ["Portugal"] = 0.23, ["Estonia"] = 0.22, ["Ukraine"] = 0.20,
    };

    private static readonly Dictionary<string, double> UsdTo = new(StringComparer.OrdinalIgnoreCase)
    {
        ["EUR"] = 0.92, ["PLN"] = 3.95, ["UAH"] = 41.50, ["GBP"] = 0.79,
    };

    [KernelFunction("GetBasePrice")]
    [Description("Returns the base price in USD of one unit of a product, by SKU (e.g. 'K-200').")]
    public string GetBasePrice([Description("Product SKU")] string sku) =>
        BasePrice.TryGetValue(sku.Trim(), out double p) ? $"{p:0.00} USD" : $"Unknown SKU '{sku}'.";

    [KernelFunction("GetLoyaltyDiscount")]
    [Description("Returns the loyalty discount rate for a customer tier (Bronze, Silver, Gold, Platinum) as a fraction, e.g. 0.12.")]
    public string GetLoyaltyDiscount([Description("Customer tier")] string tier) =>
        Discount.TryGetValue(tier.Trim(), out double d) ? d.ToString("0.00") : $"Unknown tier '{tier}'.";

    [KernelFunction("GetVatRate")]
    [Description("Returns the VAT rate of a country as a fraction, e.g. 0.23.")]
    public string GetVatRate([Description("Country name in English")] string country) =>
        Vat.TryGetValue(country.Trim(), out double v) ? v.ToString("0.00") : $"Unknown country '{country}'.";

    [KernelFunction("GetFxRate")]
    [Description("Returns how many units of the target currency one US dollar buys (USD to EUR, PLN, UAH or GBP).")]
    public string GetFxRate([Description("Target currency code")] string currency) =>
        UsdTo.TryGetValue(currency.Trim(), out double r) ? r.ToString("0.00") : $"Unknown currency '{currency}'.";
}
