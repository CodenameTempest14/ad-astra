namespace AdAstra.UI.Components.Avatar;

/// <summary>Initials for an avatar without a photo: the first letter of the first and of the last word of the name.</summary>
public static class AvatarInitials
{
    public static string From(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var letters = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.FirstOrDefault(char.IsLetter))
            .Where(c => c != '\0')
            .ToList();
        if (letters.Count == 0) return "";
        var first = letters[0];
        return letters.Count == 1 ? char.ToUpperInvariant(first).ToString()
            : string.Concat(char.ToUpperInvariant(first), char.ToUpperInvariant(letters[^1]));
    }
}
