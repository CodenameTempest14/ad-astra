namespace AdAstra.Application.Toolchains;

/// <summary>What Ad Astra found for one programming language on this PC (shown by shared-toolchain-status).</summary>
/// <param name="Language">Stable id: "c", "cpp", "java", "python" or "csharp".</param>
/// <param name="DisplayName">Name for people: "C", "C++", "Java", "Python", "C#".</param>
/// <param name="Found">True only when the program was found AND answered with a version.</param>
/// <param name="Path">Full path of the compiler or interpreter that will be used; null when not found.</param>
/// <param name="Version">Version number such as "13.2.0"; null when not found.</param>
/// <param name="Problem">When not found: what is missing, why, and how to fix it.</param>
public sealed record ToolchainStatus(string Language, string DisplayName, bool Found, string? Path, string? Version, UserFacingProblem? Problem);

public interface IToolchainService
{
    /// <summary>Checks all five languages, in the order c, cpp, java, python, csharp. Never throws for a missing program.</summary>
    Task<IReadOnlyList<ToolchainStatus>> DetectAllAsync(CancellationToken ct = default);
}
