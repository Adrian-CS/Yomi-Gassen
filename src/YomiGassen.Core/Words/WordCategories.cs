namespace YomiGassen.Core.Words;

public static class WordCategories
{
    public const string General = "general";
    public const string Surname = "surname";
    public const string Station = "station";

    public static readonly IReadOnlyList<string> All = [General, Surname, Station];
}
