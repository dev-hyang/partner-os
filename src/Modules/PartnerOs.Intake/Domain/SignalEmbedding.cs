using Pgvector;

namespace PartnerOs.Intake.Domain;

/// <summary>
/// A signal's embedding with the model that made it, in a pgvector column with an HNSW index (ADR-0008 §1). The
/// model id is stored so a model change can trigger re-embedding (ADR-0008 consequences).
/// </summary>
internal sealed class SignalEmbedding
{
    public const int MaxModelLength = 100;

    /// <summary>Both ADR-0008 candidate models produce 384 dimensions; the fake matches them.</summary>
    public const int Dimensions = 384;

    private SignalEmbedding()
    {
    }

    public Guid SignalId { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string Model { get; private set; } = string.Empty;

    public Vector Embedding { get; private set; } = new(new float[Dimensions]);

    public DateTimeOffset CreatedAt { get; private set; }

    public static SignalEmbedding Create(Guid workspaceId, Guid signalId, string model, float[] vector, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(vector);
        if (vector.Length != Dimensions)
        {
            throw new ArgumentException($"Model '{model}' returned {vector.Length} dimensions; the column holds {Dimensions}.", nameof(vector));
        }

        return new SignalEmbedding
        {
            WorkspaceId = workspaceId,
            SignalId = signalId,
            Model = model.Length > MaxModelLength ? model[..MaxModelLength] : model,
            Embedding = new Vector(vector),
            CreatedAt = now,
        };
    }
}
