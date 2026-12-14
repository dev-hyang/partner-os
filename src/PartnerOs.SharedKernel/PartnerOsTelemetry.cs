using System.Diagnostics;

namespace PartnerOs.SharedKernel;

/// <summary>
/// The one ActivitySource for pipeline and scan spans (PRD S1 §8 observability). An OpenTelemetry exporter can
/// subscribe to <see cref="SourceName"/>; without one, spans cost nothing.
/// </summary>
public static class PartnerOsTelemetry
{
    public const string SourceName = "PartnerOs";

    public static readonly ActivitySource Source = new(SourceName);

    /// <summary>The current W3C trace id, stored on run events so the UI can link to the trace.</summary>
    public static string? CurrentTraceId => Activity.Current?.TraceId.ToString();
}
