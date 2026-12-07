using AdAstra.Application.Accounts;

namespace AdAstra.UI.Components.Forms;

/// <summary>
/// The strength bar of <c>PasswordField</c>. Feedback only: the rule that accepts or refuses a password is
/// <see cref="PasswordPolicy"/> (D-041), and this rating is built from it so the bar and the rule can never disagree.
/// 0 unmet rules = strong (4 segments), 1 = good (3), 2 = fair (2), 3 or more = weak (1). An empty field has no level.
/// </summary>
public readonly record struct PasswordStrength(string? Level, int Segments)
{
    public static PasswordStrength Rate(string? password, int minimumLength)
    {
        if (string.IsNullOrEmpty(password)) return new(null, 0);
        return PasswordPolicy.Check(password, minimumLength).Count switch
        {
            0 => new("strong", 4),
            1 => new("good", 3),
            2 => new("fair", 2),
            _ => new("weak", 1),
        };
    }

    public static string Label(string level) => level switch
    {
        "weak" => "Weak",
        "fair" => "Fair",
        "good" => "Good",
        "strong" => "Strong",
        _ => throw new ArgumentException($"Unknown strength level \"{level}\"."),
    };
}
