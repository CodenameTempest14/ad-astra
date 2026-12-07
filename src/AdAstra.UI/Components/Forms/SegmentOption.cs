namespace AdAstra.UI.Components.Forms;

/// <summary>One choice of <c>SegmentedControl</c>: the value it stands for, its words, an optional <c>Icon</c> name drawn before
/// the words, and whether it can be chosen.</summary>
public sealed record SegmentOption<TValue>(TValue Value, string Label, string? Icon = null, bool Disabled = false);
