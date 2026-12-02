using System.ComponentModel;
using AgentConductor.Application.Plugins.Attributes;
using Microsoft.SemanticKernel;

namespace AgentConductor.Application.Plugins.Implementations;

// Offline, deterministic services for the "ClaimsAudit" evaluation scenario: a travel-expense audit that spans five
// business domains, plus an unrelated asset catalogue. Together they form a catalogue of 30 tools of which a task
// uses about a dozen. All data is fixed, so every strategy sees the same world and the answer key is known.

[Plugin("TripCalendar")]
[Description("Business-trip register: trips of employees with country, number of travel days, number of hotel nights and the hotel invoice.")]
public class TripCalendarPlugin
{
    private sealed record Trip(string Id, string Employee, string Country, string Month, int Days, int Nights, double Invoice, string Currency);

    private static readonly Trip[] Trips =
    [
        new("T-501", "E-101", "PL", "2026-09", 4, 3, 1260, "PLN"),
        new("T-502", "E-102", "CH", "2026-09", 3, 2, 540, "CHF"),
        new("T-503", "E-103", "UK", "2026-09", 5, 4, 880, "GBP"),
    ];

    private static string Fmt(Trip t) =>
        $"{t.Id}: employee {t.Employee}, country {t.Country}, month {t.Month}, {t.Days} travel days, {t.Nights} hotel nights, hotel invoice {t.Invoice:0.00} {t.Currency} (total for all nights)";

    [KernelFunction("GetTrip")]
    [Description("Returns one business trip by id: employee, country, month, number of travel days, number of hotel nights and the hotel invoice in local currency.")]
    public string GetTrip([Description("Trip id, e.g. T-501")] string tripId) =>
        Trips.FirstOrDefault(x => x.Id.Equals(tripId.Trim(), StringComparison.OrdinalIgnoreCase)) is { } t ? Fmt(t) : $"Trip '{tripId}' not found.";

    [KernelFunction("ListTrips")]
    [Description("Lists the trips of one employee.")]
    public string ListTrips([Description("Employee id")] string employeeId)
    {
        var list = Trips.Where(t => t.Employee.Equals(employeeId.Trim(), StringComparison.OrdinalIgnoreCase)).Select(Fmt).ToList();
        return list.Count == 0 ? "No trips." : string.Join("\n", list);
    }

    [KernelFunction("GetTripCountry")]
    [Description("Returns the destination country code of a trip.")]
    public string GetTripCountry([Description("Trip id")] string tripId) =>
        Trips.FirstOrDefault(t => t.Id.Equals(tripId.Trim(), StringComparison.OrdinalIgnoreCase))?.Country ?? "Trip not found.";

    [KernelFunction("GetTripDays")]
    [Description("Returns the number of travel days and hotel nights of a trip.")]
    public string GetTripDays([Description("Trip id")] string tripId) =>
        Trips.FirstOrDefault(x => x.Id.Equals(tripId.Trim(), StringComparison.OrdinalIgnoreCase)) is { } t ? $"{t.Days} travel days, {t.Nights} hotel nights" : "Trip not found.";

    [KernelFunction("GetHotelInvoice")]
    [Description("Returns the hotel invoice of a trip (total for all nights) in local currency.")]
    public string GetHotelInvoice([Description("Trip id")] string tripId) =>
        Trips.FirstOrDefault(x => x.Id.Equals(tripId.Trim(), StringComparison.OrdinalIgnoreCase)) is { } t ? $"{t.Invoice:0.00} {t.Currency}, month {t.Month}" : "Trip not found.";
}

[Plugin("HrDirectory")]
[Description("Employee directory: grade, cost centre, manager, contract and leave data of employees.")]
public class HrDirectoryPlugin
{
    private static readonly Dictionary<string, (string Name, string Grade, string Cc, string Manager)> Staff = new(StringComparer.OrdinalIgnoreCase)
    {
        ["E-101"] = ("Maria Lenz", "G3", "CC-17", "E-900"),
        ["E-102"] = ("Pavlo Marek", "G4", "CC-17", "E-900"),
        ["E-103"] = ("Olena Vik", "G2", "CC-22", "E-901"),
    };

    [KernelFunction("GetEmployee")]
    [Description("Returns name, grade, cost centre and manager of an employee.")]
    public string GetEmployee([Description("Employee id, e.g. E-101")] string employeeId) =>
        Staff.TryGetValue(employeeId.Trim(), out var s) ? $"{employeeId.Trim()}: {s.Name}, grade {s.Grade}, cost centre {s.Cc}, manager {s.Manager}" : $"Employee '{employeeId}' not found.";

    [KernelFunction("GetGrade")]
    [Description("Returns the grade (G1-G5) of an employee.")]
    public string GetGrade([Description("Employee id")] string employeeId) =>
        Staff.TryGetValue(employeeId.Trim(), out var s) ? s.Grade : "Employee not found.";

    [KernelFunction("GetCostCentre")]
    [Description("Returns the cost centre an employee is booked on.")]
    public string GetCostCentre([Description("Employee id")] string employeeId) =>
        Staff.TryGetValue(employeeId.Trim(), out var s) ? s.Cc : "Employee not found.";

    [KernelFunction("GetLeaveBalance")]
    [Description("Returns the remaining annual leave days of an employee.")]
    public string GetLeaveBalance([Description("Employee id")] string employeeId) =>
        Staff.ContainsKey(employeeId.Trim()) ? "14 days" : "Employee not found.";

    [KernelFunction("GetContractType")]
    [Description("Returns the contract type (permanent or fixed-term) of an employee.")]
    public string GetContractType([Description("Employee id")] string employeeId) =>
        Staff.ContainsKey(employeeId.Trim()) ? "permanent" : "Employee not found.";
}

[Plugin("FinanceRates")]
[Description("Finance reference data: monthly currency rates to EUR, per-diem rates by country and grade, VAT and mileage rates.")]
public class FinanceRatesPlugin
{
    // EUR per one unit of the currency, by month.
    private static readonly Dictionary<(string Cur, string Month), double> Fx = new()
    {
        [("PLN", "2026-08")] = 0.2318, [("PLN", "2026-09")] = 0.2331,
        [("CHF", "2026-08")] = 1.0377, [("CHF", "2026-09")] = 1.0412,
        [("GBP", "2026-08")] = 1.1602, [("GBP", "2026-09")] = 1.1560,
    };

    private static readonly Dictionary<(string Country, string Grade), double> PerDiem = new()
    {
        [("PL", "G2")] = 45, [("PL", "G3")] = 55, [("PL", "G4")] = 65,
        [("CH", "G2")] = 70, [("CH", "G3")] = 76, [("CH", "G4")] = 82,
        [("UK", "G2")] = 61, [("UK", "G3")] = 68, [("UK", "G4")] = 75,
    };

    [KernelFunction("GetFxRate")]
    [Description("Returns the exchange rate of a currency (PLN, CHF, GBP) to EUR for a month (yyyy-MM): EUR per one unit of the currency. Use the month of the expense.")]
    public string GetFxRate([Description("Currency code")] string currency, [Description("Month, yyyy-MM")] string month) =>
        Fx.TryGetValue((currency.Trim().ToUpperInvariant(), month.Trim()), out var r) ? $"1 {currency.Trim().ToUpperInvariant()} = {r:0.0000} EUR ({month.Trim()})" : "No rate for that currency and month.";

    [KernelFunction("GetPerDiem")]
    [Description("Returns the daily allowance (per diem) in EUR for a destination country code (PL, CH, UK) and an employee grade (G2-G4).")]
    public string GetPerDiem([Description("Country code")] string country, [Description("Grade, e.g. G3")] string grade) =>
        PerDiem.TryGetValue((country.Trim().ToUpperInvariant(), grade.Trim().ToUpperInvariant()), out var v) ? $"{v:0.00} EUR per day" : "No per diem for that country and grade.";

    [KernelFunction("GetVatRate")]
    [Description("Returns the standard VAT rate of a country code.")]
    public string GetVatRate([Description("Country code")] string country) =>
        country.Trim().ToUpperInvariant() switch { "PL" => "23 %", "CH" => "8.1 %", "UK" => "20 %", _ => "Unknown country." };

    [KernelFunction("GetMileageRate")]
    [Description("Returns the reimbursement rate per kilometre in a country (private car).")]
    public string GetMileageRate([Description("Country code")] string country) =>
        country.Trim().ToUpperInvariant() switch { "PL" => "0.30 EUR/km", "CH" => "0.70 EUR/km", "UK" => "0.45 EUR/km", _ => "Unknown country." };

    [KernelFunction("ListSupportedCurrencies")]
    [Description("Lists the currencies for which monthly rates are available.")]
    public string ListSupportedCurrencies() => "PLN, CHF, GBP (months 2026-08 and 2026-09)";
}

[Plugin("TravelPolicy")]
[Description("Company travel policy: hotel price caps, flight class rules and approval thresholds by grade.")]
public class TravelPolicyPlugin
{
    private static readonly Dictionary<(string Country, string Grade), double> HotelCap = new()
    {
        [("PL", "G2")] = 75, [("PL", "G3")] = 90, [("PL", "G4")] = 110,
        [("CH", "G2")] = 150, [("CH", "G3")] = 170, [("CH", "G4")] = 190,
        [("UK", "G2")] = 120, [("UK", "G3")] = 140, [("UK", "G4")] = 160,
    };

    [KernelFunction("GetHotelCap")]
    [Description("Returns the maximum reimbursable hotel price per night in EUR for a destination country code and an employee grade. Anything above the cap is not reimbursed.")]
    public string GetHotelCap([Description("Country code")] string country, [Description("Grade, e.g. G3")] string grade) =>
        HotelCap.TryGetValue((country.Trim().ToUpperInvariant(), grade.Trim().ToUpperInvariant()), out var v) ? $"{v:0.00} EUR per night" : "No cap defined for that country and grade.";

    [KernelFunction("GetFlightClassRule")]
    [Description("Returns the flight class an employee grade may book.")]
    public string GetFlightClassRule([Description("Grade")] string grade) =>
        grade.Trim().ToUpperInvariant() is "G4" or "G5" ? "Premium economy allowed" : "Economy only";

    [KernelFunction("GetApprovalThreshold")]
    [Description("Returns the claim amount in EUR above which a manager approval is required for a grade.")]
    public string GetApprovalThreshold([Description("Grade")] string grade) =>
        grade.Trim().ToUpperInvariant() switch { "G2" => "500 EUR", "G3" => "800 EUR", "G4" => "1200 EUR", _ => "2000 EUR" };

    [KernelFunction("GetMealCap")]
    [Description("Returns the maximum reimbursable amount for a single business dinner in EUR.")]
    public string GetMealCap() => "60 EUR per person";

    [KernelFunction("GetPolicyVersion")]
    [Description("Returns the version and effective date of the travel policy.")]
    public string GetPolicyVersion() => "Travel policy v7, effective 2026-01-01";
}

[Plugin("BudgetLedger")]
[Description("Budget ledger of cost centres: annual travel budget, amount already spent, approver and forecast.")]
public class BudgetLedgerPlugin
{
    private static readonly Dictionary<string, (double Budget, double Spent, string Approver)> Ledger = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CC-17"] = (5000, 3920, "D. Koval"),
        ["CC-22"] = (4000, 1500, "S. Brandt"),
    };

    [KernelFunction("GetBudget")]
    [Description("Returns the annual travel budget of a cost centre in EUR.")]
    public string GetBudget([Description("Cost centre, e.g. CC-17")] string costCentre) =>
        Ledger.TryGetValue(costCentre.Trim(), out var l) ? $"{l.Budget:0.00} EUR" : "Cost centre not found.";

    [KernelFunction("GetSpent")]
    [Description("Returns the travel spend already booked on a cost centre in EUR (before the claims being audited).")]
    public string GetSpent([Description("Cost centre")] string costCentre) =>
        Ledger.TryGetValue(costCentre.Trim(), out var l) ? $"{l.Spent:0.00} EUR" : "Cost centre not found.";

    [KernelFunction("GetApprover")]
    [Description("Returns the budget approver of a cost centre.")]
    public string GetApprover([Description("Cost centre")] string costCentre) =>
        Ledger.TryGetValue(costCentre.Trim(), out var l) ? l.Approver : "Cost centre not found.";

    [KernelFunction("GetForecast")]
    [Description("Returns the forecast year-end travel spend of a cost centre in EUR, excluding the claims being audited.")]
    public string GetForecast([Description("Cost centre")] string costCentre) =>
        Ledger.TryGetValue(costCentre.Trim(), out var l) ? $"{l.Spent * 1.1:0.00} EUR" : "Cost centre not found.";

    [KernelFunction("ListCostCentres")]
    [Description("Lists all cost centres of the ledger.")]
    public string ListCostCentres() => "CC-17, CC-22";
}

[Plugin("AssetCatalog")]
[Description("IT asset catalogue: laptops, phones and other equipment with warranty, vendor and stock data. Unrelated to travel and expenses.")]
public class AssetCatalogPlugin
{
    [KernelFunction("ListAssets")]
    [Description("Lists equipment items in the IT asset catalogue.")]
    public string ListAssets() => "AS-01 laptop, AS-02 phone, AS-03 monitor, AS-04 docking station";

    [KernelFunction("GetAsset")]
    [Description("Returns details of one IT asset by id.")]
    public string GetAsset([Description("Asset id")] string assetId) => $"{assetId}: standard equipment item, assigned, in service";

    [KernelFunction("GetWarranty")]
    [Description("Returns the warranty end date of an IT asset.")]
    public string GetWarranty([Description("Asset id")] string assetId) => "2028-06-30";

    [KernelFunction("GetVendor")]
    [Description("Returns the supplier of an IT asset.")]
    public string GetVendor([Description("Asset id")] string assetId) => "Northwind Supplies";

    [KernelFunction("GetStock")]
    [Description("Returns the number of spare units of an equipment type in stock.")]
    public string GetStock([Description("Equipment type")] string type) => "3 units";
}
