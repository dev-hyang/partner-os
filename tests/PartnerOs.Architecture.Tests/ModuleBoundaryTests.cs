using System.Xml.Linq;
using NetArchTest.Rules;

namespace PartnerOs.Architecture.Tests;

/// <summary>
/// A module talks to another module only through its contracts assembly or events (ADR-0002 §1);
/// it never references another module's internals, so it cannot read that module's tables.
/// </summary>
public sealed class ModuleBoundaryTests
{
    public static TheoryData<string> ModuleNames => Modules.ModuleNames;

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Compiled_module_references_no_other_module_internals(string module)
    {
        var otherModules = Modules.ModuleAssemblies.Select(Modules.Name).Where(n => n != module).ToHashSet();

        var offending = Modules.PartnerOsReferences(Modules.Module(module)).Where(otherModules.Contains).ToList();

        Assert.Empty(offending);
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Module_project_references_only_contracts_of_other_modules(string module)
    {
        var project = Path.Combine(RepoRoot.Path, "src", "Modules", module, $"{module}.csproj");
        var references = XDocument.Load(project).Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToList();

        var offending = references
            .Where(r => Modules.ModuleAssemblies.Any(a => Modules.Name(a) == r) && r != module)
            .ToList();

        Assert.Empty(offending);
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void No_type_in_a_module_depends_on_a_type_of_another_module(string module)
    {
        var foreignTypes = Modules.ModuleAssemblies
            .Where(a => Modules.Name(a) != module)
            .SelectMany(a => a.GetTypes())
            .Select(t => t.FullName!)
            .Where(n => !n.Contains('<', StringComparison.Ordinal))
            .ToArray();

        var result = Types.InAssembly(Modules.Module(module)).ShouldNot().HaveDependencyOnAny(foreignTypes).GetResult();

        Assert.True(result.IsSuccessful, Failing(result));
    }

    [Theory]
    [MemberData(nameof(ModuleNames))]
    public void Only_the_module_entry_point_is_public(string module)
    {
        var result = Types.InAssembly(Modules.Module(module))
            .That().ArePublic().And().DoNotResideInNamespaceEndingWith(".Migrations")
            .Should().HaveNameEndingWith("Module")
            .GetResult();

        Assert.True(result.IsSuccessful, Failing(result));
    }

    [Fact]
    public void Contracts_depend_only_on_the_shared_kernel()
    {
        Assert.All(Modules.ContractAssemblies, contracts =>
            Assert.All(Modules.PartnerOsReferences(contracts), r => Assert.Equal(Modules.Name(Modules.SharedKernel), r)));
    }

    [Fact]
    public void Shared_kernel_depends_on_nothing_in_the_solution()
    {
        Assert.Empty(Modules.PartnerOsReferences(Modules.SharedKernel));
    }

    [Fact]
    public void Persistence_building_blocks_do_not_know_any_module()
    {
        Assert.All(Modules.PartnerOsReferences(Modules.Persistence), r => Assert.Equal(Modules.Name(Modules.SharedKernel), r));
    }

    private static string Failing(NetArchTest.Rules.TestResult result) =>
        "Offending types: " + string.Join(", ", result.FailingTypeNames ?? []);
}
