using PartnerOs.Host.Environment;
using PartnerOs.Host.Startup;

namespace PartnerOs.Host.Tests;

/// <summary>ADR-0019 condition 1: with PARTNEROS_ENV=work, corrections never go to a path inside a repository.</summary>
public sealed class CorrectionExportPathTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "partneros-export-" + Guid.NewGuid().ToString("N"));

    public CorrectionExportPathTests()
    {
        Directory.CreateDirectory(Path.Combine(Repo, ".git"));
        Directory.CreateDirectory(Outside);
    }

    private string Repo => Path.Combine(root, "repo");

    private string Outside => Path.Combine(root, "profile");

    [Fact]
    public void Work_refuses_every_path_inside_a_repository_including_its_git_ignored_data_folder()
    {
        Assert.NotNull(CorrectionExportPath.Problem(InstanceKind.Work, Path.Combine(Repo, "data", "corrections", "c.jsonl")));
        Assert.NotNull(CorrectionExportPath.Problem(InstanceKind.Work, Path.Combine(Repo, "c.jsonl")));
        Assert.NotNull(CorrectionExportPath.Problem(InstanceKind.Work, Path.Combine(Outside, "..", "repo", "x", "c.jsonl")));
        Assert.Null(CorrectionExportPath.Problem(InstanceKind.Work, Path.Combine(Outside, ".partner-os", "work", "corrections", "c.jsonl")));
    }

    [Fact]
    public void Work_refuses_this_repository_itself()
    {
        var thisRepository = CorrectionExportPath.RepositoryOf(AppContext.BaseDirectory);

        Assert.NotNull(thisRepository);
        var problem = CorrectionExportPath.Problem(InstanceKind.Work, Path.Combine(thisRepository, "data", "corrections.jsonl"));
        Assert.Contains("outside the repository", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Demo_may_use_the_data_folder_and_nothing_else_inside_the_repository()
    {
        Assert.Null(CorrectionExportPath.Problem(InstanceKind.Demo, Path.Combine(Repo, "data", "corrections", "c.jsonl")));
        Assert.NotNull(CorrectionExportPath.Problem(InstanceKind.Demo, Path.Combine(Repo, "eval", "c.jsonl")));
        Assert.NotNull(CorrectionExportPath.Problem(InstanceKind.Demo, Path.Combine(Repo, "database", "c.jsonl")));
    }

    [Fact]
    public void Defaults_put_work_under_the_profile_and_demo_under_data()
    {
        var now = new DateTimeOffset(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

        var work = CorrectionExportPath.Default(InstanceKind.Work, Outside, Repo, now);
        var demo = CorrectionExportPath.Default(InstanceKind.Demo, Outside, Repo, now);

        Assert.Equal(Path.Combine(Outside, ".partner-os", "work", "corrections", "corrections-20261217-093000.jsonl"), work);
        Assert.Equal(Path.Combine(Repo, "data", "corrections", "corrections-20261217-093000.jsonl"), demo);
        Assert.Null(CorrectionExportPath.Problem(InstanceKind.Work, work));
        Assert.Null(CorrectionExportPath.Problem(InstanceKind.Demo, demo));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
