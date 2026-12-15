using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Network;

/// <summary>Why a network sign-in was refused. <see cref="Failed"/> covers every account reason alike (D-042).</summary>
public enum NetworkSignInError
{
    /// <summary>Wrong username or password, locked, deactivated, or not a student account: one answer for all (D-042).</summary>
    Failed,
    /// <summary>The lab PC sent a name that breaks <see cref="LabPcName"/>: a client fault, not the student's.</summary>
    InvalidLabPc,
    /// <summary>An administrator blocked this lab PC. Says nothing about the account: checked before it is looked up.</summary>
    LabPcBlocked,
    /// <summary>
    /// The right password of a student whose password was reset (<c>MustChangePassword</c>): change it at the teacher's
    /// PC first (s92 decision 12). Given only after the password checked out, so a guesser learns nothing from it.
    /// </summary>
    PasswordChangeRequired,
}

/// <summary>The result of a network sign-in: a token and who signed in, or one refusal.</summary>
public sealed record NetworkSignInResult(NetworkSignInError? Error, string? Token, DateTime? ExpiresUtc, SignedInUser? User)
{
    public static readonly NetworkSignInResult Failed = new(NetworkSignInError.Failed, null, null, null);
    public static readonly NetworkSignInResult InvalidLabPc = new(NetworkSignInError.InvalidLabPc, null, null, null);
    public static readonly NetworkSignInResult LabPcBlocked = new(NetworkSignInError.LabPcBlocked, null, null, null);
    public static readonly NetworkSignInResult PasswordChangeRequired = new(NetworkSignInError.PasswordChangeRequired, null, null, null);

    public bool Succeeded => Error is null;
}

/// <summary>
/// P6 plan step 4 (s92): how a student on a lab PC signs in through the host and how each later request proves who it is
/// (D-047). The rules:
/// <list type="bullet">
/// <item>The password is checked by <see cref="AuthenticationService"/> with a <see cref="SignInChannel"/>: the same
/// lockout, dummy check and generic failure (D-042) as the desktop, the lab PC named in the audit row, students only.</item>
/// <item>The token is 32 random bytes (<see cref="RandomNumberGenerator"/>) in base64url. Only its SHA-256 is stored
/// (<see cref="ClientSession.TokenHash"/>): a copy of the database cannot act as a student. Plain SHA-256, not PBKDF2:
/// the token is random and long, slow hashing is for passwords people choose (s91 decision 6).</item>
/// <item>Each use moves the expiry to <see cref="IdleTimeout"/> from now, never beyond <see cref="MaxLifetime"/> from the sign-in.</item>
/// <item>A session belongs to one lab PC. The same token from another lab PC is refused AND ended (a copied token is burned).
/// Honest limit: the lab PC reports its own name, so this stops a token carried to another PC, not a forger who also
/// sends the right name. The pinned HTTPS link (D-046) is what keeps the token from being read on the wire.</item>
/// <item>One open session per student: a new sign-in ends the others, so one account cannot work on two PCs at once.</item>
/// <item>A lab PC is registered at its first SUCCESSFUL sign-in (a wrong password adds no row). A blocked lab PC is
/// refused before the account is looked up, so the answer says nothing about the account and counts no failure.</item>
/// </list>
/// The token only says WHO is acting: every endpoint still calls a service method that checks the
/// <see cref="Actor"/> with <see cref="Guard"/> (D-047). Times from <see cref="TimeProvider"/> (D-030), the host's clock.
/// </summary>
public sealed class NetworkSessionService(IAppDbContextFactory factory, AuthenticationService authentication, TimeProvider clock)
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromHours(8);

    private const int TokenBytes = 32;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<NetworkSignInResult> SignInAsync(SignInRequest request)
    {
        var name = request.LabPcName;
        if (!LabPcName.IsValid(name)) return NetworkSignInResult.InvalidLabPc;

        using (var db = factory.Create())
        {
            var known = await db.LabPcs.AsNoTracking().SingleOrDefaultAsync(p => p.Name == name);   // NOCASE column
            if (known is { IsBlocked: true })
            {
                // No account is looked up, so the username typed is not stored (it may be a mistyped password).
                db.AuditEvents.Add(Audit("NetworkSignInRefused", AuditOutcome.Refused, null, $"lab PC {known.Name} is blocked"));
                await db.SaveChangesAsync();
                return NetworkSignInResult.LabPcBlocked;
            }
        }

        var signIn = await authentication.SignInAsync(request.UserName, request.Password,
            new SignInChannel($"lab PC {name}", StudentsOnly: true, RefuseWhilePasswordMustChange: true));
        if (signIn.IsPasswordChangeRequired) return NetworkSignInResult.PasswordChangeRequired;
        if (!signIn.Succeeded) return NetworkSignInResult.Failed;
        var user = signIn.User!;

        var labPcId = await RegisterAsync(name);
        var token = NewToken();
        var now = Now;
        var expires = now + IdleTimeout;

        using (var db = factory.Create())
        {
            using var transaction = await db.Database.BeginTransactionAsync();
            await db.ClientSessions.Where(s => s.UserId == user.UserId && s.EndedUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedUtc, now));
            db.ClientSessions.Add(new ClientSession
            {
                UserId = user.UserId,
                LabPcId = labPcId,
                TokenHash = HashToken(token),
                CreatedUtc = now,
                LastUsedUtc = now,
                ExpiresUtc = expires,
            });
            await db.LabPcs.Where(p => p.Id == labPcId).ExecuteUpdateAsync(s => s.SetProperty(p => p.LastSeenUtc, now));
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        return new NetworkSignInResult(null, token, expires, user);
    }

    /// <summary>
    /// Who is behind a token sent from a lab PC, or null: unknown, ended, expired, from another lab PC (then also ended
    /// and audited), the lab PC blocked, or the account no longer an active student. One answer for all, so the caller
    /// learns nothing about why. A good token's expiry slides and its lab PC is marked as seen.
    /// </summary>
    public async Task<Actor?> AuthenticateAsync(string? token, string? labPcName)
    {
        if (string.IsNullOrEmpty(token) || !LabPcName.IsValid(labPcName)) return null;
        var hash = HashToken(token);
        var now = Now;

        using var db = factory.Create();
        var session = await db.ClientSessions.SingleOrDefaultAsync(s => s.TokenHash == hash);
        if (session is null || session.EndedUtc is not null || session.ExpiresUtc <= now) return null;
        var pc = await db.LabPcs.SingleAsync(p => p.Id == session.LabPcId);

        if (!string.Equals(pc.Name, labPcName, StringComparison.OrdinalIgnoreCase))
        {
            session.EndedUtc = now;
            db.AuditEvents.Add(Audit("SessionRefused", AuditOutcome.Refused, session.UserId,
                $"token of lab PC {pc.Name} sent from lab PC {labPcName}; session ended"));
            await db.SaveChangesAsync();
            return null;
        }
        if (pc.IsBlocked) return null;

        var account = await db.Users.AsNoTracking()
            .Where(u => u.Id == session.UserId)
            .Select(u => new { u.Status, Roles = u.Roles.Select(r => r.Role).ToList() })
            .SingleAsync();
        if (account.Status != UserStatus.Active || !account.Roles.Contains(Role.Student)) return null;

        session.LastUsedUtc = now;
        session.ExpiresUtc = Min(now + IdleTimeout, session.CreatedUtc + MaxLifetime);
        pc.LastSeenUtc = now;
        await db.SaveChangesAsync();
        return new Actor(session.UserId, account.Roles.ToHashSet());
    }

    /// <summary>Ends the session of a token sent from its own lab PC. False (and nothing changed) for anything else.</summary>
    public async Task<bool> SignOutAsync(string? token, string? labPcName)
    {
        if (string.IsNullOrEmpty(token) || !LabPcName.IsValid(labPcName)) return false;
        var hash = HashToken(token);

        using var db = factory.Create();
        var session = await db.ClientSessions.SingleOrDefaultAsync(s => s.TokenHash == hash && s.EndedUtc == null);
        if (session is null) return false;
        var pcName = await db.LabPcs.Where(p => p.Id == session.LabPcId).Select(p => p.Name).SingleAsync();
        if (!string.Equals(pcName, labPcName, StringComparison.OrdinalIgnoreCase)) return false;

        session.EndedUtc = Now;
        db.AuditEvents.Add(Audit("SignOut", AuditOutcome.Succeeded, session.UserId, $"lab PC {pcName}"));
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>SHA-256 of the token's UTF-8 bytes as 64 lower-case hex characters: what <see cref="ClientSession.TokenHash"/> holds.</summary>
    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    private static DateTime Min(DateTime a, DateTime b) => a <= b ? a : b;

    /// <summary>
    /// The id of the lab PC with this name, adding it if it is new. Two first sign-ins on a new PC at the same moment
    /// both try to add it; the unique name index refuses the second, which then finds the first one's row.
    /// </summary>
    private async Task<long> RegisterAsync(string name)
    {
        using (var db = factory.Create())
        {
            var id = await db.LabPcs.Where(p => p.Name == name).Select(p => (long?)p.Id).SingleOrDefaultAsync();
            if (id is { } known) return known;

            var pc = new LabPc { Name = name, RegisteredUtc = Now };
            db.LabPcs.Add(pc);
            try
            {
                await db.SaveChangesAsync();
                return pc.Id;
            }
            catch (DbUpdateException)
            {
                // Lost the race to another request: its row is there now.
            }
        }

        using var again = factory.Create();
        return await again.LabPcs.Where(p => p.Name == name).Select(p => p.Id).SingleAsync();
    }

    private AuditEvent Audit(string action, AuditOutcome outcome, long? actorUserId, string details) => new()
    {
        OccurredUtc = Now,
        ActorUserId = actorUserId,
        Action = action,
        TargetType = actorUserId is null ? null : "User",
        TargetId = actorUserId?.ToString(CultureInfo.InvariantCulture),
        Outcome = outcome,
        Details = details,
    };
}

/// <summary>
/// The rule for a lab PC's name (usually its Windows computer name): 1 to <see cref="MaxLength"/> characters of
/// A–Z, a–z, 0–9, '-', '_' and '.', starting with a letter or digit. Nothing else is accepted, so a name is safe to
/// store, audit and show; letter case is ignored when names are compared (the column is NOCASE).
/// </summary>
public static class LabPcName
{
    public const int MaxLength = 63;

    public static bool IsValid(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxLength || !char.IsAsciiLetterOrDigit(name[0])) return false;
        foreach (var c in name)
            if (!char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_' && c != '.') return false;
        return true;
    }
}
