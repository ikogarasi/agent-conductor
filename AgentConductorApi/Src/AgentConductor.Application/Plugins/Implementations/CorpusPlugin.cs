using System.ComponentModel;
using System.Text;
using AgentConductor.Application.Plugins.Attributes;
using Microsoft.SemanticKernel;

namespace AgentConductor.Application.Plugins.Implementations;

/// <summary>
/// Offline, deterministic document store for the "WideTable" evaluation scenario. Ten fictional companies, each with a
/// profile and an annual report; three of them also have a correction notice that supersedes a figure of the report.
/// No network, no randomness: every strategy sees exactly the same facts, and the answer key is known in advance.
/// </summary>
[Plugin("Corpus")]
[Description("Searches and reads an internal archive of company documents (profiles, annual reports, correction notices).")]
public class CorpusPlugin
{
    private sealed record Company(string Name, string Hq, int Founded, int Employees, double Revenue, double Margin);

    private sealed record Doc(string Id, string Title, string Body);

    private static readonly Company[] Companies =
    [
        new("Alder Robotics",     "Tallinn",   1998,  412,  128.4, 11.2),
        new("Brightwell Foods",   "Porto",     1974, 2310,  842.0,  6.8),
        new("Cobalt Analytics",   "Krakow",    2011,  187,   36.9, 14.5),
        new("Dunmore Shipping",   "Rotterdam", 1952, 5120, 1904.7,  4.1),
        new("Eskel Pharma",       "Basel",     1989, 1460,  655.3, 18.9),
        new("Fennick Energy",     "Aberdeen",  2003,  960,  721.6,  9.3),
        new("Garrow Textiles",    "Lodz",      1966,  840,   97.2,  3.7),
        new("Halvern Media",      "Dublin",    2007,  330,   58.8,  8.0),
        new("Ironvale Mining",    "Perth",     1981, 3890, 1330.5, 12.6),
        new("Juniper Logistics",  "Gdansk",    2015,  265,   41.3,  5.2),
    ];

    private static readonly Dictionary<string, string> Corrections = new()
    {
        ["Dunmore Shipping"] = "The FY2025 revenue of Dunmore Shipping was overstated. Corrected revenue: 1884.7 MUSD (previously reported 1904.7 MUSD).",
        ["Halvern Media"]    = "The FY2025 revenue of Halvern Media was understated. Corrected revenue: 61.2 MUSD (previously reported 58.8 MUSD).",
        ["Ironvale Mining"]  = "The FY2025 net margin of Ironvale Mining was overstated. Corrected net margin: 11.9 % (previously reported 12.6 %).",
    };

    private static readonly List<Doc> Docs = Build();

    private static List<Doc> Build()
    {
        var docs = new List<Doc>();
        for (int i = 0; i < Companies.Length; i++)
        {
            var c = Companies[i];
            string n = (i + 1).ToString("D2");
            docs.Add(new Doc($"DOC-{n}A", $"{c.Name} - company profile",
                $"{c.Name} is headquartered in {c.Hq}. The company was founded in {c.Founded} and employs {c.Employees} people."));
            docs.Add(new Doc($"DOC-{n}B", $"{c.Name} - annual report FY2025",
                $"{c.Name} annual report FY2025. Revenue: {c.Revenue:0.0} MUSD. Net margin: {c.Margin:0.0} %."));
            if (Corrections.TryGetValue(c.Name, out string? text))
                docs.Add(new Doc($"DOC-{n}C", $"{c.Name} - correction notice", text));
        }

        docs.Add(new Doc("DOC-90", "Industry overview 2025", "General commentary on the sector. Contains no company-level figures."));
        docs.Add(new Doc("DOC-91", "Press clippings digest", "Assorted press clippings. Figures quoted here are unaudited and must not be used."));
        return docs;
    }

    [KernelFunction("Search")]
    [Description("Searches the archive by keywords (e.g. a company name, 'annual report', 'correction'). Returns up to 8 matching document ids with their titles.")]
    public string Search([Description("Keywords to look for, e.g. 'Dunmore Shipping'")] string query)
    {
        var words = query.ToLowerInvariant().Split([' ', ',', ';', '-'], StringSplitOptions.RemoveEmptyEntries);
        var hits = Docs
            .Select(d => (Doc: d, Score: words.Count(w => (d.Title + " " + d.Body).Contains(w, StringComparison.OrdinalIgnoreCase))))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Doc.Id)
            .Take(8)
            .ToList();

        if (hits.Count == 0)
            return "No documents found.";

        var sb = new StringBuilder();
        foreach (var (doc, _) in hits)
            sb.AppendLine($"{doc.Id}: {doc.Title}");
        return sb.ToString().TrimEnd();
    }

    [KernelFunction("Read")]
    [Description("Returns the full text of one document by its id, e.g. 'DOC-04B'.")]
    public string Read([Description("Document id as returned by Search")] string documentId)
    {
        var doc = Docs.FirstOrDefault(d => d.Id.Equals(documentId.Trim(), StringComparison.OrdinalIgnoreCase));
        return doc is null ? $"Document '{documentId}' does not exist." : $"{doc.Title}\n{doc.Body}";
    }
}
