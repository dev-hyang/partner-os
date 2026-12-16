using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PartnerOs.Intake.Contracts;
using PartnerOs.Intake.Domain;
using PartnerOs.Intake.Fixtures;
using PartnerOs.Intake.Persistence;
using PartnerOs.SharedKernel;

namespace PartnerOs.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class IntakePersistenceTests(PostgresFixture db)
{
    [Fact]
    public async Task All_60_fixture_signals_are_stored_untrusted_with_attributes()
    {
        var workspace = Guid.NewGuid();
        await using var services = TestServices.Build(db.ConnectionString);
        await using (var scope = services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IntakeDbContext>();
            foreach (var source in new[] { "email", "chat", "tracker", "mr" })
            {
                var page = await new FixtureSource(source, Path.Combine(RepoPaths.Sources, $"{source}.json"), new SystemClock(), 100)
                    .PollAsync(null, TestContext.Current.CancellationToken);
                context.Signals.AddRange(page.Signals.Select(s => Signal.From(s, workspace)));
            }

            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var read = services.CreateAsyncScope();
        var signals = await read.ServiceProvider.GetRequiredService<IntakeDbContext>().Signals
            .Where(s => s.WorkspaceId == workspace).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(90, signals.Count);
        Assert.All(signals, s => Assert.True(s.Untrusted));
        Assert.Equal("auto-replied", signals.Single(s => s.SourceId == "e06").Attributes["header.Auto-Submitted"]);
        Assert.True(await read.ServiceProvider.GetRequiredService<IIntakeSeedProbe>().HasFixtureSignalsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_same_source_item_version_cannot_be_stored_twice()
    {
        var workspace = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;
        var normalized = new NormalizedSignal(
            new SourceProvenance("email", "dup-1", "1", new Uri("fixture://email/dup-1"), at, SignalOrigins.Fixture),
            "a@example.com", at, "t", "b", new Dictionary<string, string>());
        await using var services = TestServices.Build(db.ConnectionString);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IntakeDbContext>();

        context.Signals.Add(Signal.From(normalized, workspace));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        context.Signals.Add(Signal.From(normalized, workspace));

        await Db.AssertRejectedAsync(context, PostgresErrorCodes.UniqueViolation);
    }
}
