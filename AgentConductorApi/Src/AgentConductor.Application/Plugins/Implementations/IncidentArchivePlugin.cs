using System.ComponentModel;
using System.Text;
using AgentConductor.Application.Plugins.Attributes;
using Microsoft.SemanticKernel;

namespace AgentConductor.Application.Plugins.Implementations;

/// <summary>
/// Offline, deterministic archive of incident dossiers for the "IncidentBatch" evaluation scenario. Eight fictional
/// production incidents; every dossier states its duration, number of affected customers and root-cause category as
/// explicit fields, so the answer key (and the length of the generated postmortems) can be checked mechanically.
/// </summary>
[Plugin("IncidentArchive")]
[Description("Archive of production incident dossiers: lists incidents and returns the full dossier of one incident.")]
public class IncidentArchivePlugin
{
    private sealed record Incident(
        string Id, string Title, string Service, string Started, int DurationMin, int Customers, string Category,
        string Cause, string Detection, string Mitigation, string[] Timeline, string[] Followups);

    private static readonly Incident[] Incidents =
    [
        new("INC-01", "Payments API latency spike", "payments-api", "2026-02-03 09:12 UTC", 47, 12400, "Capacity",
            "A marketing campaign tripled checkout traffic and exhausted the database connection pool (200 connections).",
            "A p99 latency alert fired three minutes after the traffic increase.",
            "The pool was raised from 200 to 600 connections and a read replica was added.",
            ["09:12 traffic starts to climb", "09:15 p99 latency alert fires", "09:31 on-call engineer identifies pool exhaustion", "09:44 pool resized to 600", "09:59 latency back to normal"],
            ["Autoscale the connection pool", "Load-test before every marketing campaign", "Alert on pool saturation, not only on latency"]),
        new("INC-02", "Login failures after release 4.18", "auth-service", "2026-02-17 14:05 UTC", 93, 38200, "Deployment",
            "Release 4.18 changed the session-token schema without a backfill, so existing sessions could not be validated.",
            "Support tickets about forced logouts; no automated alert covered login success rate.",
            "The release was rolled back to 4.17 and the migration was redesigned with a backfill step.",
            ["14:05 release 4.18 reaches all regions", "14:22 first support tickets", "14:51 incident declared", "15:20 rollback to 4.17 started", "15:38 login success rate normal"],
            ["Add a login-success-rate alert", "Require backfill review for schema changes", "Canary new releases in one region first"]),
        new("INC-03", "Email delivery delays", "notification-service", "2026-03-02 02:40 UTC", 215, 5100, "Dependency",
            "The third-party SMTP provider suffered an outage and the service had no secondary provider configured.",
            "The queue-depth alert fired after 25 minutes; the provider status page confirmed the outage later.",
            "Mail was re-routed manually to a backup provider and the backlog was replayed.",
            ["02:40 provider starts rejecting messages", "03:05 queue-depth alert", "04:10 provider outage confirmed", "05:30 backup provider enabled manually", "06:15 backlog fully delivered"],
            ["Configure automatic failover to a second SMTP provider", "Alert on provider error rate", "Document the manual re-routing procedure"]),
        new("INC-04", "Search index stale", "search-service", "2026-03-19 11:30 UTC", 128, 9800, "Configuration",
            "After migration to a new cluster the indexer schedule was configured in local time instead of UTC and ran two hours late.",
            "A customer reported missing new listings; freshness was not monitored.",
            "The cron expression was corrected and a full reindex was triggered.",
            ["11:30 expected index run is skipped", "12:40 customer report arrives", "13:05 misconfigured schedule found", "13:20 schedule corrected and reindex started", "13:38 index fresh again"],
            ["Monitor index freshness", "Validate schedules in the migration checklist", "Make UTC the only allowed time zone in cron configs"]),
        new("INC-05", "Duplicate invoices", "billing-service", "2026-04-08 16:20 UTC", 36, 1750, "Deployment",
            "A deployment flipped the default of a feature flag and disabled the idempotency-key check, so retried requests created duplicate invoices.",
            "The finance team noticed duplicates in the daily reconciliation report.",
            "The flag default was restored and duplicate invoices were voided.",
            ["16:20 deployment completes", "16:41 duplicate invoices appear", "16:49 reconciliation alert", "16:56 flag restored", "17:20 duplicates voided"],
            ["Make the idempotency check non-configurable", "Test flag defaults in CI", "Add a duplicate-invoice alert"]),
        new("INC-06", "Mobile app crash on startup", "mobile-gateway", "2026-04-25 07:55 UTC", 164, 22600, "Data",
            "A corrupted remote-configuration payload was cached by the CDN and crashed the app parser on startup.",
            "Crash-rate alert in the mobile analytics dashboard.",
            "The corrupted payload was purged from the CDN and the app was hardened to ignore invalid configuration.",
            ["07:55 corrupted payload published", "08:10 crash-rate alert", "09:20 payload identified as cause", "10:00 CDN cache purged", "10:39 crash rate back to baseline"],
            ["Validate remote configuration against a schema before publishing", "Ship a client fallback to the last known good configuration", "Alert on config publish failures"]),
        new("INC-07", "Report export timeouts", "reporting-service", "2026-05-11 13:10 UTC", 82, 640, "Capacity",
            "The nightly batch job was rescheduled into business hours and competed with interactive exports for a fixed worker quota.",
            "Users reported export timeouts; queue wait time was not alerted.",
            "The batch job was moved back to the night window and the worker quota was doubled.",
            ["13:10 batch job starts in business hours", "13:35 export latency grows", "14:00 users report timeouts", "14:20 batch job stopped", "14:32 exports normal"],
            ["Separate worker pools for batch and interactive work", "Alert on queue wait time", "Review schedule changes with the owning team"]),
        new("INC-08", "Partial outage of file uploads", "storage-gateway", "2026-05-29 20:45 UTC", 301, 7300, "Dependency",
            "The object-store region used for uploads degraded and the gateway was configured for a single region only.",
            "Upload error-rate alert two minutes after the degradation began.",
            "Uploads were switched to a secondary region manually and later replicated back.",
            ["20:45 region degradation begins", "20:47 upload error-rate alert", "21:30 provider acknowledges the issue", "23:10 uploads switched to secondary region", "01:46 service fully restored"],
            ["Enable multi-region writes", "Automate regional failover", "Run a failover game day each quarter"]),
    ];

    [KernelFunction("ListIncidents")]
    [Description("Lists all incidents in the archive with their id, title and service.")]
    public string ListIncidents()
    {
        var sb = new StringBuilder();
        foreach (var i in Incidents)
            sb.AppendLine($"{i.Id}: {i.Title} ({i.Service})");
        return sb.ToString().TrimEnd();
    }

    [KernelFunction("GetIncident")]
    [Description("Returns the full dossier of one incident by its id, e.g. 'INC-03': start time, duration in minutes, number of affected customers, root-cause category and detail, detection, mitigation, timeline and planned follow-ups.")]
    public string GetIncident([Description("Incident id, e.g. INC-03")] string incidentId)
    {
        var i = Incidents.FirstOrDefault(x => x.Id.Equals(incidentId.Trim(), StringComparison.OrdinalIgnoreCase));
        if (i is null)
            return $"Incident '{incidentId}' does not exist.";

        var sb = new StringBuilder();
        sb.AppendLine($"Incident {i.Id}: {i.Title}");
        sb.AppendLine($"Service: {i.Service}");
        sb.AppendLine($"Started: {i.Started}");
        sb.AppendLine($"Duration: {i.DurationMin} minutes");
        sb.AppendLine($"Customers affected: {i.Customers}");
        sb.AppendLine($"Root cause category: {i.Category}");
        sb.AppendLine($"Root cause detail: {i.Cause}");
        sb.AppendLine($"Detection: {i.Detection}");
        sb.AppendLine($"Mitigation: {i.Mitigation}");
        sb.AppendLine("Timeline:");
        foreach (var t in i.Timeline) sb.AppendLine($"- {t}");
        sb.AppendLine("Planned follow-ups:");
        foreach (var f in i.Followups) sb.AppendLine($"- {f}");
        return sb.ToString().TrimEnd();
    }
}
