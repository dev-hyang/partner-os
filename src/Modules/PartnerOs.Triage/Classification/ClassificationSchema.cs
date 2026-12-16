using System.Text.Json;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// The JSON schema the model's output is constrained to (ADR-0015 §4): enums, strings, arrays and one number, every
/// field required, no extra properties. Lengths, ids and the 0–1 range of confidence are checked in code by
/// <see cref="ClassificationValidator"/>, because the schema subset does not express them. The text is a constant so the request stays byte-stable for
/// prompt caching; changing it means a new <see cref="ClassifierPrompt.Version"/>.
/// </summary>
internal static class ClassificationSchema
{
    public const string Name = "signal_classification";

    public const string Json = """
        {
          "type": "object",
          "properties": {
            "is_request": { "type": "boolean" },
            "type": { "type": "string", "enum": ["feature", "bug", "question", "incident", "chore", "noise"] },
            "urgency": { "type": "string", "enum": ["none", "low", "normal", "high", "critical"] },
            "service": { "type": "string" },
            "summary": { "type": "string" },
            "duplicate_of": { "type": "string" },
            "related": { "type": "array", "items": { "type": "string" } },
            "dependencies": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "service": { "type": "string" },
                  "direction": { "type": "string", "enum": ["upstream", "downstream"] },
                  "contract": { "type": "string" },
                  "reason": { "type": "string" }
                },
                "required": ["service", "direction", "contract", "reason"],
                "additionalProperties": false
              }
            },
            "injection_suspicion": { "type": "string", "enum": ["none", "low", "medium", "high"] },
            "confidence": { "type": "number" }
          },
          "required": ["is_request", "type", "urgency", "service", "summary", "duplicate_of", "related", "dependencies", "injection_suspicion", "confidence"],
          "additionalProperties": false
        }
        """;

    public static readonly JsonElement Element = JsonDocument.Parse(Json).RootElement.Clone();
}
