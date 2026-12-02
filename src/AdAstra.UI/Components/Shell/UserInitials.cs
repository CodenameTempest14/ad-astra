using System.Globalization;

namespace AdAstra.UI.Components.Shell;

/// <summary>Initials shown in the sidebar avatar when there is no photo: the first letter of the first two words,
/// upper-cased ("Sample Teacher" → "ST"). A blank name gives "?" so the avatar is never empty.</summary>
public static class UserInitials
{
    public static string From(string? name)
    {
        var words = (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "?";
        return string.Concat(words.Take(2).Select(w => char.ToUpper(w[0], CultureInfo.InvariantCulture)));
    }
}
