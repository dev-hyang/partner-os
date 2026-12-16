using PartnerOs.Triage.Classification;

namespace PartnerOs.Triage.Redaction;

/// <summary>
/// Redacts a classify request field by field with one session, so the signal and its candidate excerpts share tokens
/// (ADR-0018 §2). Ids, sources and the matcher's numbers are not personal data and stay as they are.
/// </summary>
internal static class RequestRedaction
{
    /// <returns>The redacted request and the share of the body that was code.</returns>
    public static (ClassificationRequest Request, double CodeShare) Apply(RedactionSession session, ClassificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        var author = session.Author(request.Author);
        var (body, codeShare) = session.Redact(request.Body);
        var candidates = request.Candidates.Select(c => c with
        {
            Title = session.Redact(c.Title).Text,
            Excerpt = session.Redact(c.Excerpt).Text,
            Evidence = c.Evidence is null ? null : session.Redact(c.Evidence).Text,
        }).ToList();
        var redacted = request with
        {
            Author = author,
            Title = session.Redact(request.Title).Text,
            Body = body,
            Candidates = candidates,
        };
        return (redacted, codeShare);
    }
}
