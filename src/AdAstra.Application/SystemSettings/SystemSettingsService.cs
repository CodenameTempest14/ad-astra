using System.Globalization;
using AdAstra.Application.Accounts;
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
}

/// <summary>The settings P04-F05 manages today. An empty school name means "none set".</summary>
public sealed record SystemSettingsValues(string SchoolName, int PasswordMinimumLength);

/// <summary>How a save ended.</summary>
public sealed record SystemSettingsResult(SystemSettingsError? Error)
{
    public static readonly SystemSettingsResult Ok = new((SystemSettingsError?)null);

    public bool Succeeded => Error is null;
}

/// <summary>
/// F-ADM-12 system settings (P04-F05): school name and the minimum password length. Reading and saving through
/// <see cref="GetAsync"/> / <see cref="UpdateAsync"/> need <see cref="Permission.ManageSystemSettings"/> (checked first,
/// a refusal is audited). <see cref="PublicAsync"/> is open on purpose: the sign-in, first-run and change-password
/// pages must show the school name and the real minimum length before anyone is signed in; it returns nothing else.
/// Logo, retention rules and default assessment policies are not built yet (owner choice, s57). A save that changes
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

    public async Task<SystemSettingsResult> UpdateAsync(Actor? actor, SystemSettingsValues values)
    {
        await guard.RequireAsync(actor, Permission.ManageSystemSettings, "UpdateSystemSettings");

        var name = (values.SchoolName ?? "").Trim();
        if (name.Length > SchoolNameMaxLength) return new SystemSettingsResult(SystemSettingsError.SchoolNameTooLong);
        if (values.PasswordMinimumLength is < PasswordPolicy.LowestMinimumLength or > HighestMinimumLength)
            return new SystemSettingsResult(SystemSettingsError.MinimumLengthOutOfRange);

        using var db = factory.Create();
        var before = await ReadAsync(db);
        var changed = new List<string>(2);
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

    private static async Task SetAsync(IAppDbContext db, string key, string value)
    {
        var row = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == key);
        if (row is null) db.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
        else row.Value = value;
    }
}
