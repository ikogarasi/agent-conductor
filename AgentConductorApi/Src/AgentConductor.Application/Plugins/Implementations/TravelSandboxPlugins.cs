using System.ComponentModel;
using System.Text;
using AgentConductor.Application.Plugins.Attributes;
using Microsoft.SemanticKernel;

namespace AgentConductor.Application.Plugins.Implementations;

/// <summary>
/// Offline travel services for the "TravelSandbox" scenario, with two faults built into the data:
/// the flight service answers 503 on the first call of every agent that uses it (transient), and Lisbon has no
/// hotel rooms for 12-15 November 2026 (permanent: a conference fills the city, the plan itself must change).
/// Fault behaviour depends only on the plugin instance and the arguments, so every strategy faces the same world.
/// </summary>
[Plugin("TravelFlights")]
[Description("Flight search service (offline sandbox). Returns return-ticket prices per person in EUR.")]
public class TravelFlightsPlugin
{
    private int _calls;

    private static readonly Dictionary<string, string[]> Routes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WAW-LIS"] = ["FL-101 Warsaw-Lisbon, direct, 289 EUR pp", "FL-102 Warsaw-Lisbon via Munich, 241 EUR pp"],
        ["WAW-OPO"] = ["FL-201 Warsaw-Porto via Frankfurt, 224 EUR pp", "FL-202 Warsaw-Porto, direct, 265 EUR pp"],
    };

    [KernelFunction("SearchFlights")]
    [Description("Searches return flights between two airports (IATA codes, e.g. WAW, LIS, OPO) and returns options (flight code, routing, direct or with a connection) with return-ticket prices per person in EUR. It does not return dates, times or airline names; the fare applies to any date. Kyiv airports currently have no commercial service; the reply then names the nearest departure airport that does.")]
    public string SearchFlights(
        [Description("Origin IATA code")] string origin,
        [Description("Destination IATA code")] string destination)
    {
        if (Interlocked.Increment(ref _calls) == 1)
            return "ERROR 503 Service Unavailable: flight service is temporarily overloaded, try again.";

        // Tickets are return tickets, so the search is symmetric: asking for LIS-KBP finds the same fares as KBP-LIS.
        string o = origin.Trim(), d = destination.Trim();
        if (o.Equals("KBP", StringComparison.OrdinalIgnoreCase) || o.Equals("IEV", StringComparison.OrdinalIgnoreCase)
            || o.Equals("Kyiv", StringComparison.OrdinalIgnoreCase) || o.Equals("Kiev", StringComparison.OrdinalIgnoreCase))
            return "NO SERVICE: Kyiv airports have no commercial flights at the moment. Nearest departure airport with service: WAW (Warsaw).";
        return Routes.TryGetValue($"{o}-{d}", out var options) || Routes.TryGetValue($"{d}-{o}", out options)
            ? string.Join("\n", options)
            : $"No flights found for {origin}-{destination}.";
    }
}

[Plugin("TravelHotels")]
[Description("Hotel availability service (offline sandbox). Returns nightly rates in EUR for a city and stay dates.")]
public class TravelHotelsPlugin
{
    private static readonly Dictionary<string, string[]> Hotels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Cascais"] = ["HT-301 Bay View, 95 EUR/night", "HT-302 Marina Suites, 130 EUR/night", "HT-303 Grand Atlantic, 210 EUR/night"],
        ["Porto"]   = ["HT-401 Ribeira Inn, 70 EUR/night", "HT-402 Douro Palace, 98 EUR/night", "HT-403 Foz Boutique, 160 EUR/night"],
    };

    [KernelFunction("SearchHotels")]
    [Description("Searches hotels in a city for a stay (check-in date as yyyy-MM-dd and number of nights). Returns available hotels with the nightly rate in EUR, or states that nothing is available.")]
    public string SearchHotels(
        [Description("City name, e.g. Lisbon, Cascais, Porto")] string city,
        [Description("Check-in date, yyyy-MM-dd")] string checkIn,
        [Description("Number of nights")] int nights)
    {
        city = city.Trim();
        bool conferenceWeek = DateTime.TryParse(checkIn, out var d) && d >= new DateTime(2026, 11, 9) && d <= new DateTime(2026, 11, 14);

        if (city.Equals("Lisbon", StringComparison.OrdinalIgnoreCase) && conferenceWeek)
            return "NO AVAILABILITY: all hotels in Lisbon are sold out for these dates (major conference week). Nearby alternatives exist outside the city.";

        return Hotels.TryGetValue(city, out var list)
            ? string.Join("\n", list) + $"\n(rates for a stay of {nights} night(s) starting {checkIn})"
            : $"No hotel data for '{city}'.";
    }
}

[Plugin("TravelDining")]
[Description("Restaurant directory (offline sandbox). Returns restaurant suggestions with an average price per person in EUR.")]
public class TravelDiningPlugin
{
    private static readonly Dictionary<string, string[]> Restaurants = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Lisbon"]  = ["RS-501 Tasca do Bairro, Portuguese, 28 EUR pp", "RS-502 Mar e Sol, seafood, 42 EUR pp"],
        ["Cascais"] = ["RS-511 Pescador, seafood, 38 EUR pp", "RS-512 Casa Velha, Portuguese, 26 EUR pp", "RS-513 Vento Sul, grill, 32 EUR pp"],
        ["Porto"]   = ["RS-521 Cais Velho, Portuguese, 24 EUR pp", "RS-522 Francesinha House, local, 18 EUR pp"],
    };

    [KernelFunction("FindRestaurants")]
    [Description("Lists restaurants in a city with cuisine and average price per person in EUR. It is a static directory: no dates, opening hours, availability or reservations.")]
    public string FindRestaurants([Description("City name")] string city) =>
        Restaurants.TryGetValue(city.Trim(), out var list) ? string.Join("\n", list) : $"No restaurant data for '{city}'.";
}
