using Microsoft.Extensions.Options;
using PartnerOs.Scheduling.Contracts;

namespace PartnerOs.Scheduling.RunLog;

internal sealed class RunRetentionLimits(IOptions<SchedulingOptions> options) : IRunRetentionLimits
{
    public int MinDays => SchedulingOptions.MinRetentionDays;

    public int MaxDays => options.Value.RunRetentionDays;
}
