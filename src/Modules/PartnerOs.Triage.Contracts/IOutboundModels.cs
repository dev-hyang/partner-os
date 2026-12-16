namespace PartnerOs.Triage.Contracts;

/// <summary>
/// The chat endpoints this instance would call, so the host can refuse to start a work instance that would send
/// content off the device unredacted or to an endpoint the instance has not approved (ADR-0016, ADR-0018 §1).
/// </summary>
public interface IOutboundModels
{
    IReadOnlyList<OutboundModel> List();
}

/// <param name="Endpoint">The catalog endpoint name.</param>
/// <param name="Local">True for the in-process fake; everything else leaves the device.</param>
/// <param name="Redacted">The client is wrapped by the redaction layer.</param>
public sealed record OutboundModel(string Role, string Endpoint, string Kind, bool Local, bool Redacted);
