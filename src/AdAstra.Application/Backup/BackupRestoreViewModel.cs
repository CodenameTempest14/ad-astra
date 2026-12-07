using System.Globalization;
using AdAstra.Application.Accounts;

namespace AdAstra.Application.Backup;

// P04-UI-04: the state and rules of the backup & restore screen (template teacher-backup-restore), kept out of the Razor
// files so they can be tested without a browser. The SERVICE is the authority (IBackupService refuses anyone without
// ManageBackups and checks every file before a restore); this class adds what only a screen needs: the list with
// plain labels, the typed-word confirmation before the one destructive action, and plain-word messages.

/// <summary>Which dialog is open. Only the restore confirmation exists.</summary>
public enum BackupDialog
{
    None,
    ConfirmRestore,
}

/// <summary>An ordinary backup, or the safety copy a restore leaves behind (its file name ends in -before-restore).</summary>
public enum BackupKind
{
    Backup,
    SafetyCopy,
}

public sealed record BackupRow(BackupFile File, BackupKind Kind)
{
    public string Name => File.Name;
}

public sealed class BackupRestoreViewModel(IBackupService backups, ICurrentSession session)
{
    public const string NotAllowedMessage = "You are not allowed to make or restore backups.";

    /// <summary>The word an administrator types to unlock the restore button.</summary>
    public const string ConfirmWord = "RESTORE";

    public IReadOnlyList<BackupRow> Rows { get; private set; } = [];
    public bool AccessDenied { get; private set; }

    /// <summary>A page-level note above the list. Null = none.</summary>
    public string? Message { get; private set; }
    public bool MessageIsError { get; private set; }

    /// <summary>The what / why / fix of a failed backup or restore, shown as an alert with all three lines. Null = none.</summary>
    public UserFacingProblem? Problem { get; private set; }

    public bool Busy { get; private set; }

    public BackupDialog Dialog { get; private set; }
    public BackupRow? Target { get; private set; }
    public string ConfirmText { get; set; } = "";
    public string? DialogError { get; private set; }

    /// <summary>True once a restore finished. The service has already signed the user out, so the shell sends them to the sign-in page.</summary>
    public bool Restored { get; private set; }

    /// <summary>True when the typed word matches (any case, spaces around it ignored) and a file is chosen.</summary>
    public bool RestoreUnlocked =>
        Target is not null && string.Equals(ConfirmText.Trim(), ConfirmWord, StringComparison.OrdinalIgnoreCase);

    public async Task LoadAsync()
    {
        if (session.Actor is not { } actor || !actor.Can(Permission.ManageBackups))
        {
            Rows = [];
            AccessDenied = true;
            SetMessage(NotAllowedMessage, isError: true);
            return;
        }

        AccessDenied = false;
        try
        {
            Rows = backups.ListBackups().Select(f => new BackupRow(f, KindOf(f))).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Rows = [];
            Problem = new UserFacingProblem(
                "The backup folder could not be read.",
                ex.Message,
                "Check that this Windows user may open the backup folder, then reload the page.");
        }
        await Task.CompletedTask;
    }

    public async Task<bool> CreateBackupAsync()
    {
        if (Busy) return false;
        Busy = true;
        try
        {
            Message = null;
            Problem = null;
            BackupResult result;
            try
            {
                result = await backups.CreateBackupAsync(session.Actor);
            }
            catch (NotAuthorizedException)
            {
                SetMessage(NotAllowedMessage, isError: true);
                return false;
            }

            if (!result.Succeeded)
            {
                Problem = result.Problem;
                return false;
            }

            await LoadAsync();
            SetMessage($"Backup saved as {Path.GetFileName(result.FilePath)}.", isError: false);
            return true;
        }
        finally
        {
            Busy = false;
        }
    }

    public void OpenRestore(string fileName)
    {
        var row = Rows.FirstOrDefault(r => r.Name == fileName);
        if (row is null) return;
        ClearDialog();
        Target = row;
        Dialog = BackupDialog.ConfirmRestore;
    }

    /// <summary>Closes the confirmation by any route (Cancel, X, Escape) and forgets the typed word.</summary>
    public void CloseDialog()
    {
        if (Dialog != BackupDialog.None) Problem = null;
        Dialog = BackupDialog.None;
        ClearDialog();
    }

    public async Task<bool> ConfirmRestoreAsync()
    {
        if (Busy || Target is null) return false;
        if (!RestoreUnlocked)
        {
            DialogError = $"Type {ConfirmWord} to confirm.";
            return false;
        }

        var row = Target;
        Busy = true;
        try
        {
            DialogError = null;
            Problem = null;
            RestoreResult result;
            try
            {
                result = await backups.RestoreAsync(session.Actor, row.File.Path);
            }
            catch (NotAuthorizedException)
            {
                DialogError = NotAllowedMessage;
                return false;
            }

            if (!result.Succeeded)
            {
                Problem = result.Problem;
                return false;
            }

            Restored = true;
            Dialog = BackupDialog.None;
            ClearDialog();
            SetMessage($"Restored from {row.Name}. The data you had before is kept as {Path.GetFileName(result.SafetyCopyPath)}. Sign in again to continue.", isError: false);
            return true;
        }
        finally
        {
            Busy = false;
        }
    }

    public static string SizeText(long bytes) => bytes switch
    {
        < 1024 => $"{bytes.ToString(CultureInfo.InvariantCulture)} B",
        < 1024 * 1024 => $"{(bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)} KB",
        _ => $"{(bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture)} MB",
    };

    private static BackupKind KindOf(BackupFile file) =>
        file.Name.EndsWith("-before-restore.db", StringComparison.OrdinalIgnoreCase) ? BackupKind.SafetyCopy : BackupKind.Backup;

    private void ClearDialog()
    {
        Target = null;
        ConfirmText = "";
        DialogError = null;
    }

    private void SetMessage(string text, bool isError)
    {
        Message = text;
        MessageIsError = isError;
    }
}
