namespace PartnerOs.Intake.Contracts;

/// <summary>Lets the host's environment guard ask whether fixture data was ever ingested (ADR-0011 §5).</summary>
public interface IIntakeSeedProbe
{
    Task<bool> HasFixtureSignalsAsync(CancellationToken cancellationToken);
}
