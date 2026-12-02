using System.ComponentModel;
using System.Text;
using AgentConductor.Application.Plugins.Attributes;
using Microsoft.SemanticKernel;

namespace AgentConductor.Application.Plugins.Implementations;

/// <summary>
/// Read-only corpus of real, public documents (IETF RFCs) for the "DocBatch" evaluation scenario. The documents are
/// frozen plain-text snapshots stored in <c>experiments/corpus/docbatch</c> (downloaded once by
/// <c>experiments/fetch_corpus.mjs</c>), so every run reads exactly the same text. The answer key is checked
/// against the snapshot by the same script.
/// </summary>
[Plugin("DocumentCorpus")]
[Description("Corpus of public technical documents (RFCs): lists the documents and returns the full text of one document.")]
public class DocumentCorpusPlugin
{
    private static readonly (string Id, string Title)[] Documents =
    [
        ("RFC-4122", "A Universally Unique IDentifier (UUID) URN Namespace"),
        ("RFC-7519", "JSON Web Token (JWT)"),
        ("RFC-4648", "The Base16, Base32, and Base64 Data Encodings"),
        ("RFC-2104", "HMAC: Keyed-Hashing for Message Authentication"),
        ("RFC-8259", "The JavaScript Object Notation (JSON) Data Interchange Format"),
        ("RFC-3339", "Date and Time on the Internet: Timestamps"),
        ("RFC-1918", "Address Allocation for Private Internets"),
        ("RFC-6585", "Additional HTTP Status Codes"),
        ("RFC-6455", "The WebSocket Protocol"),
        ("RFC-4226", "HOTP: An HMAC-Based One-Time Password Algorithm"),
        ("RFC-6238", "TOTP: Time-Based One-Time Password Algorithm"),
        ("RFC-6902", "JavaScript Object Notation (JSON) Patch"),
        ("RFC-6901", "JavaScript Object Notation (JSON) Pointer"),
        ("RFC-4180", "Common Format and MIME Type for Comma-Separated Values (CSV) Files"),
        ("RFC-3629", "UTF-8, a transformation format of ISO 10646"),
        ("RFC-1321", "The MD5 Message-Digest Algorithm"),
        ("RFC-791", "Internet Protocol"),
        ("RFC-792", "Internet Control Message Protocol"),
        ("RFC-1035", "Domain Names - Implementation and Specification"),
        ("RFC-5322", "Internet Message Format"),
        ("RFC-2045", "MIME Part One: Format of Internet Message Bodies"),
        ("RFC-6750", "The OAuth 2.0 Authorization Framework: Bearer Token Usage"),
        ("RFC-7617", "The 'Basic' HTTP Authentication Scheme"),
        ("RFC-2119", "Key words for use in RFCs to Indicate Requirement Levels"),
        ("RFC-8200", "Internet Protocol, Version 6 (IPv6) Specification"),
        ("RFC-6265", "HTTP State Management Mechanism"),
        ("RFC-6797", "HTTP Strict Transport Security (HSTS)"),
        ("RFC-1950", "ZLIB Compressed Data Format Specification version 3.3"),
        ("RFC-1951", "DEFLATE Compressed Data Format Specification version 1.3"),
        ("RFC-1952", "GZIP file format specification version 4.3"),
        ("RFC-2397", "The 'data' URL scheme"),
        ("RFC-5424", "The Syslog Protocol"),
    ];

    private static string? FindCorpusDirectory()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "experiments", "corpus", "docbatch");
                if (Directory.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
        }
        return null;
    }

    [KernelFunction("ListDocuments")]
    [Description("Lists all documents in the corpus with their id, title and size in characters.")]
    public string ListDocuments()
    {
        var dir = FindCorpusDirectory();
        var sb = new StringBuilder();
        foreach (var (id, title) in Documents)
        {
            var file = dir is null ? null : Path.Combine(dir, id + ".txt");
            var size = file is not null && File.Exists(file) ? new FileInfo(file).Length : 0;
            sb.AppendLine($"{id}: {title} ({size} characters)");
        }
        return sb.ToString().TrimEnd();
    }

    [KernelFunction("ReadDocument")]
    [Description("Returns the complete text of one document by its id, e.g. 'RFC-768'.")]
    public string ReadDocument([Description("Document id, e.g. RFC-768")] string documentId)
    {
        var id = documentId.Trim();
        if (!Documents.Any(d => d.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
            return $"Document '{documentId}' does not exist.";

        var dir = FindCorpusDirectory();
        var file = dir is null ? null : Path.Combine(dir, id.ToUpperInvariant() + ".txt");
        if (file is null || !File.Exists(file))
            return "The corpus is not installed: run 'node experiments/fetch_corpus.mjs' first.";
        return File.ReadAllText(file);
    }
}
