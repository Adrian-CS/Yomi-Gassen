namespace YomiGassen.Infrastructure;

public sealed class PlayerRow
{
    public Guid Id { get; set; }
    public required string DisplayName { get; set; }
    public bool IsBot { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class MatchRow
{
    public Guid Id { get; set; }
    public required string Mode { get; set; }

    /// <summary>Ajustes de la sala y semilla de los bots, en JSON.</summary>
    public required string Settings { get; set; }
    /// <summary>Solo en las clasificatorias.</summary>
    public int? SeasonId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset EndedAt { get; set; }
    public List<MatchPlayerRow> Players { get; set; } = [];
    public List<MatchEventRow> Events { get; set; } = [];
}

public sealed class MatchPlayerRow
{
    public Guid MatchId { get; set; }
    public Guid PlayerId { get; set; }
    public short FinalRank { get; set; }
    public int Score { get; set; }

    /// <summary>Puntuación visible antes y después; <c>null</c> si la partida no es clasificatoria.</summary>
    public float? RatingBefore { get; set; }
    public float? RatingAfter { get; set; }
}

/// <summary>Lista de eventos de la partida: la base de las repeticiones.</summary>
public sealed class MatchEventRow
{
    public Guid MatchId { get; set; }
    public int Seq { get; set; }

    /// <summary>Milisegundos desde el inicio de la partida.</summary>
    public int AtMs { get; set; }
    public required string Type { get; set; }
    public Guid? PlayerId { get; set; }
    public required string Payload { get; set; }
}
