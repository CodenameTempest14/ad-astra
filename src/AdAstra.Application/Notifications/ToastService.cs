namespace AdAstra.Application.Notifications;

public enum ToastKind { Success, Error, Info }

/// <summary>One notification. <see cref="AutoDismissAfter"/> is null when it stays until the user closes it.</summary>
public sealed record ToastMessage(int Id, ToastKind Kind, string Title, string Text, TimeSpan? AutoDismissAfter);

/// <summary>
/// The list of toasts on screen (template `toast`). Anything in the app calls <see cref="Show"/>; the UI's ToastHost shows
/// the list and removes entries when their time is up. Errors do not disappear by themselves: a message the user may
/// need to read or report must not vanish. At most <see cref="MaxVisible"/> toasts are kept; the oldest non-error is dropped first, an error only when all are errors.
/// </summary>
public sealed class ToastService
{
    public const int MaxVisible = 5;
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromSeconds(6);

    private readonly object _gate = new();
    private readonly List<ToastMessage> _messages = [];
    private int _nextId = 1;

    /// <summary>Raised after the list changed. May be raised from any thread.</summary>
    public event Action? Changed;

    public IReadOnlyList<ToastMessage> Messages { get { lock (_gate) return [.. _messages]; } }

    public int Show(ToastKind kind, string text, string? title = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        int id;
        lock (_gate)
        {
            id = _nextId++;
            _messages.Add(new ToastMessage(id, kind, title ?? DefaultTitle(kind), text, kind == ToastKind.Error ? null : DefaultLifetime));
            while (_messages.Count > MaxVisible)
            {
                // Drop the oldest toast that is not an error; only when every toast is an error does the oldest error go.
                var drop = _messages.FindIndex(m => m.Kind != ToastKind.Error);
                _messages.RemoveAt(drop < 0 ? 0 : drop);
            }
        }
        Changed?.Invoke();
        return id;
    }

    public void Dismiss(int id)
    {
        bool removed;
        lock (_gate) removed = _messages.RemoveAll(m => m.Id == id) > 0;
        if (removed) Changed?.Invoke();
    }

    private static string DefaultTitle(ToastKind kind) => kind switch
    {
        ToastKind.Success => "Done",
        ToastKind.Error => "Something went wrong",
        _ => "Note",
    };
}
