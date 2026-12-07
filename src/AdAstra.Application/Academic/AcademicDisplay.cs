using System.Globalization;

namespace AdAstra.Application.Academic;

/// <summary>Words for the academic-structure screen that are not rules: how dates and counts read. Same text on every PC (invariant culture).</summary>
public static class AcademicDisplay
{
    /// <summary>"1 Aug 2026 – 20 Dec 2026". Dates are calendar days, not moments, so no time zone is involved.</summary>
    public static string DateRange(DateOnly from, DateOnly to) =>
        $"{from.ToString("d MMM yyyy", CultureInfo.InvariantCulture)} – {to.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";

    /// <summary>"1 section", "3 sections", "no sections".</summary>
    public static string SectionCount(int n) => n switch { 0 => "no sections", 1 => "1 section", _ => $"{n} sections" };

    /// <summary>"No teacher yet" or the names joined with commas.</summary>
    public static string Teachers(IReadOnlyList<PersonView> teachers) =>
        teachers.Count == 0 ? "No teacher yet" : string.Join(", ", teachers.Select(t => t.DisplayName));
}
