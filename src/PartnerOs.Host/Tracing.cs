using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PartnerOs.SharedKernel;

namespace PartnerOs.Host;

/// <summary>
/// Traces for scans and pipeline steps (PRD S1 §8, ADR-0009 §5). The tracer always samples the PartnerOs source,
/// so run events carry a trace id; spans leave the process only when OTEL_EXPORTER_OTLP_ENDPOINT is configured
/// (for example a local Jaeger or Aspire dashboard). Span tags carry ids and counts, never source text.
/// </summary>
internal static class Tracing
{
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static IServiceCollection AddPartnerOsTracing(this IServiceCollection services, IConfiguration configuration)
    {
        var endpoint = configuration[OtlpEndpointKey];
        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("partner-os"))
            .WithTracing(tracing =>
            {
                tracing.AddSource(PartnerOsTelemetry.SourceName).SetSampler(new AlwaysOnSampler());
                if (!string.IsNullOrWhiteSpace(endpoint))
                {
                    tracing.AddOtlpExporter();
                }
            });
        return services;
    }
}
