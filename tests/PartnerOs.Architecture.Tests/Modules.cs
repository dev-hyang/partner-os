using System.Reflection;
using PartnerOs.Access;
using PartnerOs.Access.Contracts;
using PartnerOs.Audit;
using PartnerOs.Audit.Contracts;
using PartnerOs.Intake;
using PartnerOs.Intake.Contracts;
using PartnerOs.Persistence;
using PartnerOs.Scheduling;
using PartnerOs.Scheduling.Contracts;
using PartnerOs.SharedKernel;
using PartnerOs.Triage;
using PartnerOs.Triage.Contracts;

namespace PartnerOs.Architecture.Tests;

/// <summary>The bounded-context modules (ADR-0002, ADR-0014) and the shared assemblies around them.</summary>
internal static class Modules
{
    public static readonly Assembly[] ModuleAssemblies =
    [
        typeof(IntakeModule).Assembly,
        typeof(TriageModule).Assembly,
        typeof(SchedulingModule).Assembly,
        typeof(AccessModule).Assembly,
        typeof(AuditModule).Assembly,
    ];

    public static readonly Assembly[] ContractAssemblies =
        [typeof(ISignalSource).Assembly, typeof(IScanService).Assembly, typeof(ISignalTriage).Assembly, typeof(IAuthorizer).Assembly,
         typeof(AuditRequested).Assembly];

    public static readonly Assembly SharedKernel = typeof(IClock).Assembly;

    public static readonly Assembly Persistence = typeof(DatabaseOptions).Assembly;

    public static TheoryData<string> ModuleNames => new(ModuleAssemblies.Select(Name));

    public static Assembly Module(string name) => ModuleAssemblies.Single(a => Name(a) == name);

    public static string Name(Assembly assembly) => assembly.GetName().Name!;

    public static IEnumerable<string> PartnerOsReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(r => r.Name!)
            .Where(n => n.StartsWith("PartnerOs.", StringComparison.Ordinal));
}
