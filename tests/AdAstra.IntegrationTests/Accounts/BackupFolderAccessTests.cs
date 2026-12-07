using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using AdAstra.Application.Accounts;
using AdAstra.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace AdAstra.IntegrationTests.Accounts;

/// <summary>
/// P04-F04 / PHASE_PLAN choice 7: "the ACL of the backup folder is checked" (write-up: SECURITY.md §9). A backup holds every
/// account's password hash and every record, so other Windows users of the PC (a student signed in to the teacher PC)
/// must not be able to read it. Ad Astra sets no ACL itself: the folder inherits from <c>%LOCALAPPDATA%</c>, which Windows
/// gives to the user, SYSTEM and Administrators only. These tests make a real backup under the SAME parent the app uses
/// (<c>%LOCALAPPDATA%\AdAstra-acl-test-…</c>, removed afterwards) and fail if Everyone, Users or Authenticated Users can
/// read the folder or the file. The canary proves the check is able to fail.
/// </summary>
[Trait("Category", "Integration")]
[SupportedOSPlatform("windows")]   // Windows ACLs; the app is Windows-only
public sealed class BackupFolderAccessTests : IDisposable
{
    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdAstra-acl-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static readonly SecurityIdentifier[] Broad =
    [
        new(WellKnownSidType.WorldSid, null),                 // Everyone
        new(WellKnownSidType.BuiltinUsersSid, null),          // BUILTIN\Users: every local user
        new(WellKnownSidType.AuthenticatedUserSid, null),     // Authenticated Users
    ];

    /// <summary>Broad groups that are allowed to read <paramref name="path"/> (folder or file).</summary>
    private static List<string> BroadReaders(FileSystemSecurity acl) =>
        acl.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Where(r => r.AccessControlType == AccessControlType.Allow
                        && (r.FileSystemRights & FileSystemRights.ReadData) != 0
                        && Broad.Contains((SecurityIdentifier)r.IdentityReference))
            .Select(r => ((SecurityIdentifier)r.IdentityReference).Translate(typeof(NTAccount)).Value)
            .ToList();

    private string MakeBackup()
    {
        var db = Path.Combine(_folder, "adastra.db");
        var init = new DatabaseInitializer(db, NullLogger<DatabaseInitializer>.Instance);
        Assert.True(init.Initialize().Success);
        var factory = new AppDbContextFactory(db);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.Zero));
        var service = new SqliteBackupService(db, Path.Combine(_folder, "backups"), new Guard(factory, clock), factory,
            new CurrentSession(), init, clock, NullLogger<SqliteBackupService>.Instance);
        var result = service.CreateScheduledBackupAsync().GetAwaiter().GetResult();
        Assert.True(result.Succeeded, result.Problem?.Why);
        return result.FilePath!;
    }

    [Fact]
    public void A_backup_under_LocalAppData_is_readable_only_by_this_user_SYSTEM_and_Administrators_not_by_other_users()
    {

        var file = MakeBackup();
        var folder = Path.GetDirectoryName(file)!;

        Assert.Empty(BroadReaders(new DirectoryInfo(folder).GetAccessControl()));
        Assert.Empty(BroadReaders(new FileInfo(file).GetAccessControl()));

        var me = WindowsIdentity.GetCurrent().User!;
        Assert.Contains(new FileInfo(file).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>(),
            r => r.IdentityReference.Equals(me) && r.AccessControlType == AccessControlType.Allow);
    }

    [Fact]
    public void Canary_the_check_does_flag_a_folder_that_Users_may_read()
    {

        var file = MakeBackup();
        var folder = new DirectoryInfo(Path.GetDirectoryName(file)!);
        var acl = folder.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
            FileSystemRights.Read, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(acl);

        Assert.NotEmpty(BroadReaders(folder.GetAccessControl()));
    }
}
