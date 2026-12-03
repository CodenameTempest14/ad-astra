using AdAstra.Application;
using AdAstra.Execution.Running;
using Xunit;

namespace AdAstra.UnitTests.Execution;

/// <summary>P03-02: one unique folder per run, deleted afterwards; leftovers from a crash are swept at start-up.</summary>
public sealed class RunWorkspaceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "adastra-tests-" + Guid.NewGuid().ToString("N"), "runs");

    public void Dispose()
    {
        var parent = Path.GetDirectoryName(_root)!;
        if (Directory.Exists(parent)) Directory.Delete(parent, recursive: true);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void AppPaths_has_a_runs_folder_inside_the_data_folder()
        => Assert.Equal(Path.Combine("D:\\data", "runs"), new AppPaths("D:\\data").RunsFolder);

    [Fact]
    [Trait("Category", "Fast")]
    public void Create_makes_a_new_empty_folder_under_the_root()
    {
        using var ws = RunWorkspace.Create(_root);
        Assert.True(Directory.Exists(ws.Folder));
        Assert.Equal(Path.GetFullPath(_root), Path.GetDirectoryName(ws.Folder));
        Assert.Empty(Directory.EnumerateFileSystemEntries(ws.Folder));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Two_runs_never_share_a_folder()
    {
        using var a = RunWorkspace.Create(_root);
        using var b = RunWorkspace.Create(_root);
        Assert.NotEqual(a.Folder, b.Folder);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Dispose_deletes_the_folder_and_everything_in_it()
    {
        var ws = RunWorkspace.Create(_root);
        var sub = Directory.CreateDirectory(Path.Combine(ws.Folder, "bin"));
        File.WriteAllText(Path.Combine(sub.FullName, "Main.class"), "x");
        File.WriteAllText(Path.Combine(ws.Folder, "main.py"), "print(1)");

        ws.Dispose();

        Assert.False(Directory.Exists(ws.Folder));
        Assert.True(ws.CleanedUp);
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Dispose_does_not_throw_when_a_file_stays_locked_and_reports_it()
    {
        var ws = RunWorkspace.Create(_root, retryDelay: TimeSpan.Zero);
        var file = Path.Combine(ws.Folder, "locked.txt");
        using (var held = new FileStream(file, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            ws.Dispose();   // must not throw while the file is held open
            Assert.False(ws.CleanedUp);
        }
        Assert.True(Directory.Exists(ws.Folder));   // left for the start-up sweep
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Sweep_removes_old_leftovers_but_keeps_recent_folders()
    {
        Directory.CreateDirectory(_root);
        var old = Directory.CreateDirectory(Path.Combine(_root, "old"));
        var recent = Directory.CreateDirectory(Path.Combine(_root, "recent"));
        File.WriteAllText(Path.Combine(old.FullName, "a.c"), "int main(){}");
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        Directory.SetLastWriteTimeUtc(old.FullName, now.UtcDateTime.AddHours(-2));
        Directory.SetLastWriteTimeUtc(recent.FullName, now.UtcDateTime.AddMinutes(-1));

        var removed = RunWorkspace.SweepLeftovers(_root, TimeSpan.FromMinutes(10), new FixedClock(now));

        Assert.Equal(1, removed);
        Assert.False(Directory.Exists(old.FullName));
        Assert.True(Directory.Exists(recent.FullName));
    }

    [Fact]
    [Trait("Category", "Fast")]
    public void Sweep_of_a_missing_root_does_nothing()
        => Assert.Equal(0, RunWorkspace.SweepLeftovers(_root, TimeSpan.Zero, TimeProvider.System));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
