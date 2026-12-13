namespace TaskFlow.Api.Services;

/// <summary>Builds LIKE patterns that treat the user's text literally, so a search for "50%" means "50%".</summary>
internal static class Like
{
    public const string EscapeCharacter = "\\";

    public static string Contains(string text) =>
        "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
