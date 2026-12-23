namespace PartnerOs.Intake.Contracts;

/// <summary>The matching rules in use, for the read-only Classification tab (CR-011).</summary>
/// <param name="DuplicateFrom">Similarity (0–1) from which two signals are proposed as the same need.</param>
public sealed record MatchingRules(double DuplicateFrom);
