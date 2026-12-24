using System.Text.Json.Nodes;
using PartnerOs.Intake.Inbox;

namespace PartnerOs.Intake.Tests;

/// <summary>A throwaway inbox with the synthetic samples of docs/inbox to put in it.</summary>
internal sealed class InboxTestFolder : IDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);

    public InboxTestFolder() => Directory.CreateDirectory(Path.Combine(Root, "email"));

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "partneros-inbox-" + Guid.NewGuid().ToString("N"));

    public string Email => Path.Combine(Root, "email");

    public static JsonObject Sample(string source) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Inbox, "samples", $"{source}.json")))!.AsObject();

    public BridgeOptions Options(int keepDays = 0) => new() { InboxPath = Root, KeepIngestedDays = keepDays };

    public DropFolderSource Source(int keepDays = 0, DateTimeOffset? now = null) =>
        new("email", Options(keepDays), new FakeClock(now ?? Now));

    /// <summary>Writes a file as if the export did so ten minutes ago.</summary>
    public void Put(string name, string content, DateTimeOffset? writtenAt = null)
    {
        var path = Path.Combine(Email, name);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, (writtenAt ?? Now.AddMinutes(-10)).UtcDateTime);
    }

    public void PutEmail(string id, Action<JsonObject>? change = null, DateTimeOffset? writtenAt = null)
    {
        var item = Sample("email");
        item["id"] = id;
        change?.Invoke(item);
        Put($"{id}.json", item.ToJsonString(), writtenAt);
    }

    public string[] Files(string folder = "") =>
        Directory.Exists(Path.Combine(Email, folder))
            ? Directory.GetFiles(Path.Combine(Email, folder)).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray()
            : [];

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
