namespace PartnerOs.Intake.Contracts;

/// <summary>Tells the host whose data a database holds: the fixture seed's or a real source's (ADR-0011 §5).</summary>
public interface IIntakeSeedProbe
{
    Task<bool> HasFixtureSignalsAsync(CancellationToken cancellationToken);

    /// <summary>True when any stored signal came from something other than a fixture. The demo reset refuses then.</summary>
    Task<bool> HasRealSignalsAsync(CancellationToken cancellationToken);
}
