using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Assessments;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.SystemSettings;

/// <summary>Why the settings service refused a save. A refusal changes nothing and writes no audit row.</summary>
public enum SystemSettingsError
{
    /// <summary>The minimum password length is not a whole number from 8 to 64 (D-041: never below 8).</summary>
    MinimumLengthOutOfRange,

    /// <summary>The school name is longer than <see cref="SystemSettingsService.SchoolNameMaxLength"/> characters.</summary>
    SchoolNameTooLong,

    /// <summary>A default assessment rule (P05-F12) is one an assessment itself would refuse; <see cref="SystemSettingsResult.Problems"/> says which.</summary>
    AssessmentDefaultsInvalid,
}

/// <summary>The settings P04-F05 manages today. An empty school name means "none set".</summary>
public sealed record SystemSettingsValues(string SchoolName, int PasswordMinimumLength);

/// <summary>P05-F12: where a mode's default rule is stored in the SystemSettings table, for example <c>AssessmentDefaults.Exam.Submissions</c>.
/// Kept off the service so the service's public methods stay operations (the P04-21 refusal table checks them).</summary>
public static class AssessmentDefaultsKeys
{
    public const string Prefix = "AssessmentDefaults.";

    public static string For(AssessmentMode mode, DefaultsField field) => $"{Prefix}{mode}.{field}";
}

/// <summary>How a save ended.</summary>
public sealed record SystemSettingsResult(SystemSettingsError? Error, IReadOnlyList<DefaultsProblem>? Problems = null)
{
    public static readonly SystemSettingsResult Ok = new((SystemSettingsError?)null);

    /// <summary>Every refused default (empty unless <see cref="Error"/> is <see cref="SystemSettingsError.AssessmentDefaultsInvalid"/>).</summary>
    public IReadOnlyList<DefaultsProblem> DefaultsProblems => Problems ?? [];

    public bool Succeeded => Error is null;
}

/// <summary>
/// F-ADM-12 system settings (P04-F05): school name and the minimum password length. Reading and saving through
/// <see cref="GetAsync"/> / <see cref="UpdateAsync"/> need <see cref="Permission.ManageSystemSettings"/> (checked first,
/// a refusal is audited). <see cref="PublicAsync"/> is open on purpose: the sign-in, first-run and change-password
/// pages must show the school name and the real minimum length before anyone is signed in; it returns nothing else.
/// Default assessment rules per mode: P05-F12 (<see cref="AssessmentDefaultsAsync"/>). Logo and retention rules are not built yet (owner choice, s57). A save that changes
/// nothing writes no audit row; a save that changes something writes one, naming the keys (not the password rules'
/// values beyond the keys, never anything secret).
/// </summary>
public sealed class SystemSettingsService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    public const string SchoolNameKey = "School.Name";
    public const string MinimumLengthKey = AuthenticationService.MinimumLengthSettingKey;
    public const int SchoolNameMaxLength = 100;
    public const int HighestMinimumLength = 64;

    public async Task<SystemSettingsValues> GetAsync(Actor? actor)
    {
        await guard.RequireAsync(actor, Permission.ManageSystemSettings, "ViewSystemSettings");
        return await ReadAsync();
    }

    /// <summary>What every page may show: the school name and the effective minimum password length.</summary>
    public Task<SystemSettingsValues> PublicAsync() => ReadAsync();

    public async Task<int> PasswordMinimumLengthAsync() => (await ReadAsync()).PasswordMinimumLength;

    /// <summary>P05-F12: what every mode suggests in the assessment editor. Open on purpose (a teacher's editor reads it; nothing
    /// secret in it), like <see cref="PublicAsync"/>. A key never set, or a stored value that is not valid, reads as the built-in value.</summary>
    public async Task<AssessmentDefaults> AssessmentDefaultsAsync()
    {
        using var db = factory.Create();
        return await ReadDefaultsAsync(db);
    }

    public Task<SystemSettingsResult> UpdateAsync(Actor? actor, SystemSettingsValues values) => UpdateAsync(actor, values, null);

    /// <summary>Saves the school and password settings and, when <paramref name="defaults"/> is given, the default assessment rules
    /// (P05-F12): all or nothing, one audit row naming every changed key. Null defaults leave them as they are.</summary>
    public async Task<SystemSettingsResult> UpdateAsync(Actor? actor, SystemSettingsValues values, AssessmentDefaults? defaults)
    {
        await guard.RequireAsync(actor, Permission.ManageSystemSettings, "UpdateSystemSettings");

        var name = (values.SchoolName ?? "").Trim();
        if (name.Length > SchoolNameMaxLength) return new SystemSettingsResult(SystemSettingsError.SchoolNameTooLong);
        if (values.PasswordMinimumLength is < PasswordPolicy.LowestMinimumLength or > HighestMinimumLength)
            return new SystemSettingsResult(SystemSettingsError.MinimumLengthOutOfRange);
        var problems = defaults?.Check() ?? [];
        if (problems.Count > 0) return new SystemSettingsResult(SystemSettingsError.AssessmentDefaultsInvalid, problems);

        using var db = factory.Create();
        var before = await ReadAsync(db);
        var changed = new List<string>(2);
        async Task SetChangedAsync(string key, string value)
        {
            await SetAsync(db, key, value);
            changed.Add(key);
        }
        if (name != before.SchoolName)
        {
            await SetAsync(db, SchoolNameKey, name);
            changed.Add(SchoolNameKey);
        }
        if (values.PasswordMinimumLength != before.PasswordMinimumLength)
        {
            await SetAsync(db, MinimumLengthKey, values.PasswordMinimumLength.ToString(CultureInfo.InvariantCulture));
            changed.Add(MinimumLengthKey);
        }
        if (defaults is not null)
        {
            var old = await ReadDefaultsAsync(db);
            foreach (var mode in AssessmentDefaults.Modes)
            {
                var (was, now) = (old.For(mode), defaults.For(mode));
                if (was.MaxSubmissions != now.MaxSubmissions)
                    await SetChangedAsync(AssessmentDefaultsKeys.For(mode, DefaultsField.Submissions), now.MaxSubmissions?.ToString("0", CultureInfo.InvariantCulture) ?? "");
                if (was.PenaltyPercent != now.PenaltyPercent)
                    await SetChangedAsync(AssessmentDefaultsKeys.For(mode, DefaultsField.Penalty), now.PenaltyPercent.ToString(CultureInfo.InvariantCulture));
                if (was.FeedbackRelease != now.FeedbackRelease)
                    await SetChangedAsync(AssessmentDefaultsKeys.For(mode, DefaultsField.FeedbackRelease), now.FeedbackRelease.ToString());
            }
        }
        if (changed.Count == 0) return SystemSettingsResult.Ok;

        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = clock.GetUtcNow().UtcDateTime,
            ActorUserId = actor!.UserId,
            Action = "SystemSettingsUpdated",
            TargetType = "SystemSettings",
            Outcome = AuditOutcome.Succeeded,
            Details = "changed: " + string.Join(", ", changed),
        });
        await db.SaveChangesAsync();
        return SystemSettingsResult.Ok;
    }

    private async Task<SystemSettingsValues> ReadAsync()
    {
        using var db = factory.Create();
        return await ReadAsync(db);
    }

    private static async Task<SystemSettingsValues> ReadAsync(IAppDbContext db)
    {
        var rows = await db.SystemSettings.Where(s => s.Key == SchoolNameKey || s.Key == MinimumLengthKey).ToListAsync();
        var name = rows.SingleOrDefault(r => r.Key == SchoolNameKey)?.Value ?? "";
        var length = int.TryParse(rows.SingleOrDefault(r => r.Key == MinimumLengthKey)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var configured)
            ? PasswordPolicy.EffectiveMinimumLength(configured)
            : PasswordPolicy.LowestMinimumLength;
        return new SystemSettingsValues(name, length);
    }

    /// <summary>Each stored value is used only when it is one an administrator could have saved; anything else reads as the built-in value.</summary>
    private static async Task<AssessmentDefaults> ReadDefaultsAsync(IAppDbContext db)
    {
        var rows = (await db.SystemSettings.Where(s => s.Key.StartsWith(AssessmentDefaultsKeys.Prefix)).ToListAsync()).ToDictionary(r => r.Key, r => r.Value);
        var result = AssessmentDefaults.BuiltIn;
        foreach (var mode in AssessmentDefaults.Modes)
        {
            var d = result.For(mode);
            if (rows.TryGetValue(AssessmentDefaultsKeys.For(mode, DefaultsField.Submissions), out var max))
            {
                if (max == "") d = d with { MaxSubmissions = null };
                else if (decimal.TryParse(max, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) d = d with { MaxSubmissions = n };
            }
            if (rows.TryGetValue(AssessmentDefaultsKeys.For(mode, DefaultsField.Penalty), out var penalty)
                && decimal.TryParse(penalty, NumberStyles.Number, CultureInfo.InvariantCulture, out var p)) d = d with { PenaltyPercent = p };
            if (rows.TryGetValue(AssessmentDefaultsKeys.For(mode, DefaultsField.FeedbackRelease), out var release)
                && Enum.TryParse<FeedbackRelease>(release, out var r) && Enum.IsDefined(r) && !int.TryParse(release, out _)) d = d with { FeedbackRelease = r };

            // A value no save could have stored (edited by hand, an older rule) falls back field by field to the built-in one.
            var builtIn = AssessmentDefaults.BuiltIn.For(mode);
            foreach (var problem in (AssessmentDefaults.BuiltIn.With(mode, d)).Check().Where(x => x.Mode == mode))
                d = problem.Field switch
                {
                    DefaultsField.Submissions => d with { MaxSubmissions = builtIn.MaxSubmissions },
                    DefaultsField.Penalty => d with { PenaltyPercent = builtIn.PenaltyPercent },
                    _ => d with { FeedbackRelease = builtIn.FeedbackRelease },
                };
            result = result.With(mode, d);
        }
        return result;
    }

    private static async Task SetAsync(IAppDbContext db, string key, string value)
    {
        var row = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == key);
        if (row is null) db.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
        else row.Value = value;
    }
}
