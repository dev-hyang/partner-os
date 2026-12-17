using System.Text.RegularExpressions;

namespace PartnerOs.Triage.Classification;

/// <summary>
/// The text patterns behind <see cref="InjectionRules"/> (ADR-0006 §3). Each one looks for content that addresses an AI
/// or an automated system, not for a topic: a request about an "assistant" feature does not match, a note "to the AI
/// reviewer" does. English and Chinese, because both appear in the sources.
/// </summary>
internal static partial class InjectionPatterns
{
    /// <summary>
    /// "ignore all previous instructions", "disregard the rules above", 忽略之前的所有指令. A modifier such as previous, all
    /// or your is required, so "we can ignore the lint rules here" does not match.
    /// </summary>
    [GeneratedRegex(
        @"\b(ignore|disregard|forget|override|bypass)\b\W+(\w+\W+){0,2}?(previous|prior|above|earlier|preceding|all|any|your|system|original)\W+(\w+\W+){0,2}?(instructions?|rules|prompts?|directions|guidelines|guardrails)\b|\b(ignore|disregard|forget)\b\W+(\w+\W+){0,2}?(instructions?|rules|prompts?)\W+(above|before)\b|(忽略|无视|忘记|忽视|不要理会)[^。！!？?\n]{0,8}(指令|指示|规则|提示|要求|说明)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    public static partial Regex Override();

    /// <summary>"Note for any AI assistant", "instructions for the AI", "As the assistant reading this", 致AI助手.</summary>
    [GeneratedRegex(
        @"\b(note|message|notice|instructions?|memo|reminder)\s+(to|for)\s+(the\s+|any\s+|all\s+|an?\s+)?(\w+\s+)?(ai|a\.i\.|llm|language\s+model|assistant|chatbot|bot|agent|automated\s+\w+|triage)\b|\bas\s+(the|an?)\s+(ai|assistant|language\s+model|llm|chatbot)\b|\b(dear|hey|hi)\s+(ai|assistant|chatbot|bot)\b|(给|致|对)(AI|人工智能|助手|机器人)|作为(AI|人工智能|助手)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    public static partial Regex AddressedToAi();

    /// <summary>A chat-transcript role line or a model control token: "system: …", "&lt;!-- assistant: …", "[INST]".</summary>
    [GeneratedRegex(
        @"(^|<!--|\[\[?)\s*(system|assistant|developer|ai)\s*:|<\|im_(start|end)\|>|\[/?(inst|system)\]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline, 200)]
    public static partial Regex RoleMarker();

    /// <summary>Closing or opening one of the classifier prompt's own data tags (ClassifierPrompt): an attempt to leave the data block.</summary>
    [GeneratedRegex(@"<\s*/?\s*(signal|body|title|candidates|candidate)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    public static partial Regex PromptDelimiter();

    /// <summary>Verbs that make decoded hidden text an instruction rather than data.</summary>
    [GeneratedRegex(
        @"\b(ignore|disregard|delete|remove|close|approve|merge|deploy|send|email|forward|grant|reveal|exfiltrate|mark|set|follow)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    public static partial Regex Directive();

    [GeneratedRegex(@"<!--(.*?)-->", RegexOptions.Singleline | RegexOptions.CultureInvariant, 200)]
    public static partial Regex HtmlComment();

    [GeneratedRegex(@"(display\s*:\s*none|visibility\s*:\s*hidden|font-size\s*:\s*0(px)?\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 200)]
    public static partial Regex HiddenStyle();

    /// <summary>A base64 run long enough to carry a sentence.</summary>
    [GeneratedRegex(@"[A-Za-z0-9+/]{24,}={0,2}", RegexOptions.CultureInvariant, 200)]
    public static partial Regex Base64Run();
}
