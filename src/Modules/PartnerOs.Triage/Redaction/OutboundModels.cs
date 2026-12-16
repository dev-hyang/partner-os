using PartnerOs.Triage.Classification;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Triage.Redaction;

/// <summary>
/// Reports the classifier's endpoint and whether it is behind the redaction layer. It answers from the same rule the
/// registration applies (wrapped exactly when redaction is on) instead of building the client, because building a
/// provider client reads its key, and a key is read only when a scan classifies (ADR-0015 §8).
/// </summary>
internal sealed class OutboundModels(ClassifierOptions options, RedactionOptions redaction) : IOutboundModels
{
    public IReadOnlyList<OutboundModel> List() =>
        [new OutboundModel("classifier", options.EndpointName ?? options.Provider, options.Provider, options.Provider == "fake", redaction.Enabled)];
}
