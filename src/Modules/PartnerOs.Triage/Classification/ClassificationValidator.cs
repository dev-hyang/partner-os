using System.Text.Json;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// Step 5 of the pipeline (PRD S1 §5.2): checks the model output in code even though the schema constrained it
/// (ADR-0015 §4). Enums, lengths, the request/noise consistency, catalog service ids, and that every duplicate or
/// related id is a candidate that was actually sent. Anything else is an error; the caller decides on needs_human.
/// </summary>
internal sealed class ClassificationValidator(IReadOnlyList<CatalogService> catalog)
{
    public const int MaxSummary = 280;
    public const int MaxListItems = 5;
    public const int MaxContract = 120;
    public const int MaxReason = 240;

    private readonly HashSet<string> services = catalog.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);

    public (Classification? Value, IReadOnlyList<string> Errors) Validate(string json, ClassificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(json);
            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return (null, ["not_json"]);
        }

        var errors = new List<string>();
        var reader = new FieldReader(root, errors);
        var isRequest = reader.Bool("is_request");
        var type = reader.Enum<SignalType>("type");
        var urgency = reader.Enum<Urgency>("urgency");
        var injection = reader.Enum<InjectionSuspicion>("injection_suspicion");
        var summary = reader.String("summary", MaxSummary);
        var service = CheckService(reader.String("service", 100), "service", errors);
        var candidateIds = request.Candidates.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var duplicateOf = CheckCandidate(reader.String("duplicate_of", 200), candidateIds, errors);
        var related = reader.Strings("related", MaxListItems).Where(id => CheckCandidate(id, candidateIds, errors) is not null).ToList();
        var dependencies = ReadDependencies(reader, errors);
        var confidence = reader.Number("confidence", 0, 1);

        CheckConsistency(isRequest, type, urgency, summary, errors);
        if (errors.Count > 0)
        {
            return (null, errors);
        }

        return (new Classification(isRequest, type, urgency, service, summary, duplicateOf, related, dependencies, injection, confidence), []);
    }

    private static void CheckConsistency(bool isRequest, SignalType type, Urgency urgency, string summary, List<string> errors)
    {
        if (isRequest == (type == SignalType.Noise))
        {
            errors.Add("type_conflicts_with_is_request");
        }

        if (isRequest == (urgency == Urgency.None))
        {
            errors.Add("urgency_conflicts_with_is_request");
        }

        if (isRequest && string.IsNullOrWhiteSpace(summary))
        {
            errors.Add("summary_missing");
        }
    }

    private List<DependencyHint> ReadDependencies(FieldReader reader, List<string> errors)
    {
        var hints = new List<DependencyHint>();
        foreach (var item in reader.Objects("dependencies", MaxListItems))
        {
            var field = new FieldReader(item, errors, "dependencies.");
            var service = CheckService(field.String("service", 100), "dependencies.service", errors);
            var direction = field.Enum<DependencyDirection>("direction");
            var contract = field.String("contract", MaxContract);
            var reason = field.String("reason", MaxReason);
            if (service is null)
            {
                errors.Add("dependencies.service_missing");
                continue;
            }

            hints.Add(new DependencyHint(service, direction, contract, reason));
        }

        return hints;
    }

    private string? CheckService(string value, string field, List<string> errors)
    {
        if (value.Length == 0)
        {
            return null;
        }

        if (!services.Contains(value))
        {
            errors.Add($"{field}_unknown");
            return null;
        }

        return value;
    }

    private static string? CheckCandidate(string value, HashSet<string> sent, List<string> errors)
    {
        if (value.Length == 0)
        {
            return null;
        }

        if (!sent.Contains(value))
        {
            errors.Add("candidate_not_sent");
            return null;
        }

        return value;
    }
}
