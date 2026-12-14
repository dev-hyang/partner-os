using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace PartnerOs.Persistence;

/// <summary>Maps a string dictionary to a jsonb column.</summary>
public static class JsonColumnConverter
{
    public static readonly ValueConverter<Dictionary<string, string>, string> StringMap = new(
        value => JsonSerializer.Serialize(value, JsonSerializerOptions.Default),
        text => JsonSerializer.Deserialize<Dictionary<string, string>>(text, JsonSerializerOptions.Default) ?? new());

    public static readonly ValueComparer<Dictionary<string, string>> StringMapComparer = new(
        (left, right) => left != null && right != null && left.Count == right.Count && !left.Except(right).Any(),
        value => value.Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value)),
        value => new Dictionary<string, string>(value));
}
