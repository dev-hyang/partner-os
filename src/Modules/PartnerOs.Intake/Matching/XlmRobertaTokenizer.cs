using Microsoft.ML.Tokenizers;

namespace PartnerOs.Intake.Matching;

/// <summary>
/// The XLM-RoBERTa tokenizer both ADR-0008 candidates use: the SentencePiece model's piece ids, shifted by the
/// fairseq offset of 1, with <c>&lt;s&gt;</c>=0, <c>&lt;pad&gt;</c>=1, <c>&lt;/s&gt;</c>=2 and <c>&lt;unk&gt;</c>=3,
/// as Hugging Face's <c>XLMRobertaTokenizer</c> maps them.
/// </summary>
internal sealed class XlmRobertaTokenizer
{
    public const long Bos = 0;
    public const long Pad = 1;
    public const long Eos = 2;
    public const long Unk = 3;
    private const int FairseqOffset = 1;

    private readonly SentencePieceTokenizer _pieces;

    public XlmRobertaTokenizer(Stream sentencePieceModel) =>
        _pieces = SentencePieceTokenizer.Create(sentencePieceModel, addBeginningOfSentence: false, addEndOfSentence: false);

    /// <returns><c>&lt;s&gt;</c>, the pieces (cut to fit), <c>&lt;/s&gt;</c>: at most <paramref name="maxTokens"/> ids.</returns>
    public long[] Encode(string text, int maxTokens)
    {
        var pieces = _pieces.EncodeToIds(text, addBeginningOfSentence: false, addEndOfSentence: false);
        var count = Math.Min(pieces.Count, maxTokens - 2);
        var ids = new long[count + 2];
        ids[0] = Bos;
        for (var i = 0; i < count; i++)
        {
            ids[i + 1] = pieces[i] == _pieces.UnknownId ? Unk : pieces[i] + FairseqOffset;
        }

        ids[^1] = Eos;
        return ids;
    }
}
