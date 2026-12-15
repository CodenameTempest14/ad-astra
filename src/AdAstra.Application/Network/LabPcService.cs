using System.Globalization;
using AdAstra.Application.Accounts;
using AdAstra.Application.Data;
using AdAstra.Domain;
using Microsoft.EntityFrameworkCore;

namespace AdAstra.Application.Network;

/// <summary>One line of the lab PC list (F-ADM-15). <see cref="OpenSessions"/> counts sessions not ended and not expired.</summary>
public sealed record LabPcSummary(long Id, string Name, DateTime RegisteredUtc, DateTime? LastSeenUtc, bool IsBlocked, int OpenSessions);

/// <summary>
/// P6 plan step 4 (s92): an administrator sees the lab PCs known to the host and blocks or unblocks one (F-ADM-15,
/// <see cref="Permission.ManageLabPcs"/>). Lab PCs are added by their first successful sign-in
/// (<see cref="NetworkSessionService"/>), not here. Blocking ends every open session on that PC at once, and
/// <see cref="NetworkSessionService.AuthenticateAsync"/> also refuses a blocked PC, so a session cannot outlive the block.
/// Unblocking revives no session: students sign in again. Each change is one audit row.
/// </summary>
public sealed class LabPcService(IAppDbContextFactory factory, Guard guard, TimeProvider clock)
{
    public async Task<IReadOnlyList<LabPcSummary>> ListAsync(Actor? actor)
    {
        await guard.RequireAsync(actor, Permission.ManageLabPcs, "ListLabPcs");

        var now = clock.GetUtcNow().UtcDateTime;
        using var db = factory.Create();
        var rows = await db.LabPcs.AsNoTracking()
            .Select(p => new
            {
                p.Id, p.Name, p.RegisteredUtc, p.LastSeenUtc, p.IsBlocked,
                Open = db.ClientSessions.Count(s => s.LabPcId == p.Id && s.EndedUtc == null && s.ExpiresUtc > now),
            })
            .ToListAsync();
        return rows
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new LabPcSummary(p.Id, p.Name, p.RegisteredUtc, p.LastSeenUtc, p.IsBlocked, p.Open))
            .ToList();
    }

    /// <summary>Blocks or unblocks a lab PC. False when there is no such PC. Setting the state it already has changes nothing.</summary>
    public async Task<bool> SetBlockedAsync(Actor? actor, long labPcId, bool blocked)
    {
        await guard.RequireAsync(actor, Permission.ManageLabPcs, blocked ? "BlockLabPc" : "UnblockLabPc");

        var now = clock.GetUtcNow().UtcDateTime;
        using var db = factory.Create();
        var pc = await db.LabPcs.SingleOrDefaultAsync(p => p.Id == labPcId);
        if (pc is null) return false;
        if (pc.IsBlocked == blocked) return true;

        using var transaction = await db.Database.BeginTransactionAsync();
        pc.IsBlocked = blocked;
        if (blocked)
            await db.ClientSessions.Where(s => s.LabPcId == labPcId && s.EndedUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedUtc, now));
        db.AuditEvents.Add(new AuditEvent
        {
            OccurredUtc = now,
            ActorUserId = actor!.UserId,
            Action = blocked ? "LabPcBlocked" : "LabPcUnblocked",
            TargetType = "LabPc",
            TargetId = labPcId.ToString(CultureInfo.InvariantCulture),
            Outcome = AuditOutcome.Succeeded,
            Details = pc.Name,
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }
}
