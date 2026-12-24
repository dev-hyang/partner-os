using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PartnerOs.Intake.Inbox;

/// <summary>The string and integer rules of <see cref="InboxSchema"/>. Messages name the rule, never the value.</summary>
internal static partial class InboxValues
{
    private const int MaxUrlLength = 2000;

    public static string? CheckString(JsonElement value, JsonElement schema, string path)
    {
        if (value.ValueKind != JsonValueKind.String || Read(value) is not { } text)
        {
            return $"{path}: must be text";
        }

        // PostgreSQL text cannot hold NUL, and one such file would fail every scan of its source.
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return $"{path}: must not contain a NUL character";
        }

        if (schema.TryGetProperty("const", out var expected) && expected.GetString() != text)
        {
            return $"{path}: must be '{expected.GetString()}'";
        }

        return CheckLength(text, schema, path) ?? CheckFormat(text, schema, path);
    }

    public static string? CheckInteger(JsonElement value, JsonElement schema, string path)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number))
        {
            return $"{path}: must be a whole number";
        }

        if (schema.TryGetProperty("const", out var expected) && expected.GetInt32() != number)
        {
            return $"{path}: must be {expected.GetInt32().ToString(CultureInfo.InvariantCulture)}";
        }

        var tooSmall = schema.TryGetProperty("minimum", out var min) && number < min.GetInt32();
        var tooLarge = schema.TryGetProperty("maximum", out var max) && number > max.GetInt32();
        return tooSmall || tooLarge ? $"{path}: is out of range" : null;
    }

    private static string? CheckLength(string text, JsonElement schema, string path)
    {
        if (schema.TryGetProperty("minLength", out var min) && text.Length < min.GetInt32())
        {
            return $"{path}: must not be empty";
        }

        return schema.TryGetProperty("maxLength", out var max) && text.Length > max.GetInt32()
            ? $"{path}: is longer than {max.GetInt32().ToString(CultureInfo.InvariantCulture)} characters"
            : null;
    }

    private static string? CheckFormat(string text, JsonElement schema, string path)
    {
        if (!schema.TryGetProperty("format", out var format))
        {
            return null;
        }

        return format.GetString() switch
        {
            "date-time" => IsTime(text) ? null : $"{path}: must be an RFC 3339 time with an offset",
            "http-url" => IsWebLink(text) ? null : $"{path}: must be an http or https link",
            var other => throw new InvalidOperationException($"The inbox schema uses format '{other}', which the validator does not support."),
        };
    }

    private static bool IsTime(string text) =>
        TimePattern().IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>The escaped form is what gets stored, so its length counts.</summary>
    private static bool IsWebLink(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && uri.AbsoluteUri.Length <= MaxUrlLength;

    /// <summary>Null when the text holds a broken escape sequence (half a surrogate pair).</summary>
    private static string? Read(JsonElement value)
    {
        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,9})?(Z|[+-]\d{2}:\d{2})$")]
    private static partial Regex TimePattern();
}
