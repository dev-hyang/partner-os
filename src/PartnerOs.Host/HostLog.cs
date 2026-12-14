using PartnerOs.Host.Environment;

namespace PartnerOs.Host;

/// <summary>Source-generated log messages for the host.</summary>
internal static partial class HostLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Partner OS instance: {Instance}")]
    public static partial void InstanceStarted(ILogger logger, InstanceKind instance);

    [LoggerMessage(Level = LogLevel.Information, Message = "Migrating module {Module} (schema {Schema})")]
    public static partial void Migrating(ILogger logger, string module, string schema);
}
