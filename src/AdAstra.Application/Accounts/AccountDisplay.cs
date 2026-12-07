using System.Globalization;
using AdAstra.Domain;

namespace AdAstra.Application.Accounts;

/// <summary>The one status the list shows for a row. Only one word per row, strongest first (a deactivated account is never "Locked").</summary>
public enum AccountStatusKind
{
    Active,
    MustChangePassword,
    Locked,
    Deactivated,
}

/// <summary>P04-UI-03: the words the account list shows, as pure functions so they are tested without a browser.</summary>
public static class AccountDisplay
{
    public static AccountStatusKind StatusOf(AccountSummary row) =>
        row.Status == UserStatus.Deactivated ? AccountStatusKind.Deactivated
        : row.IsLocked ? AccountStatusKind.Locked
        : row.MustChangePassword ? AccountStatusKind.MustChangePassword
        : AccountStatusKind.Active;

    /// <summary>"Never", "Today, 07:58", "Yesterday, 13:10", "12 Nov, 10:40" or, from an earlier year, "30 Dec 2025, 09:05" (24-hour clock, PC time zone).</summary>
    public static string LastSignIn(DateTime? utc, DateTime nowUtc, TimeZoneInfo zone)
    {
        if (utc is not { } when) return "Never";
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(when, DateTimeKind.Utc), zone);
        var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone).Date;
        var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (local.Date == today) return $"Today, {time}";
        if (local.Date == today.AddDays(-1)) return $"Yesterday, {time}";
        var day = local.Year == today.Year ? local.ToString("d MMM", CultureInfo.InvariantCulture) : local.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        return $"{day}, {time}";
    }

    /// <summary>"132 accounts", "1 account", "No accounts"; with <paramref name="filtered"/> "2 accounts match", "1 account matches", "No accounts match".</summary>
    public static string CountText(int count, bool filtered) => (count, filtered) switch
    {
        (0, false) => "No accounts",
        (0, true) => "No accounts match",
        (1, false) => "1 account",
        (1, true) => "1 account matches",
        (_, false) => $"{count} accounts",
        _ => $"{count} accounts match",
    };
}

/// <summary>What the row menu of the account list offers for one account (the service still decides what is allowed).</summary>
public sealed record AccountRowActions(bool EditInline, bool ResetInline, bool CanReset, bool CanDeactivate, bool CanReactivate)
{
    /// <summary>
    /// "Reset password" sits inline on a locked row, in place of Edit (a reset also lifts the lock, so there is no separate Unlock; Edit moves
    /// into the menu so the row stays inside the page at 1366 px). A deactivated
    /// account can't be reset (the service refuses). Deactivate is not offered for the account you are signed in with
    /// (the view model refuses it too, with a reason).
    /// </summary>
    public static AccountRowActions For(AccountSummary row, long? currentUserId)
    {
        var active = row.Status == UserStatus.Active;
        var resetInline = active && row.IsLocked;
        return new AccountRowActions(
            EditInline: !resetInline,
            ResetInline: resetInline,
            CanReset: active,
            CanDeactivate: active && row.Id != currentUserId,
            CanReactivate: !active);
    }
}
