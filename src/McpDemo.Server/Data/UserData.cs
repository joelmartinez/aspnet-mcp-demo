using System.Collections.Concurrent;

namespace McpDemo.Server.Data;

/// <summary>Minimal projection of a notebook note — what tools and HTTP return.</summary>
public sealed record NoteView(int Id, string Text, DateTimeOffset CreatedUtc);

/// <summary>One appended entry in a user's living artifact.</summary>
public sealed record ArtifactEntry(DateTimeOffset AtUtc, string Text);

/// <summary>
/// Minimal projection of a user's living artifact: the evolving document the
/// MCP artifact tools and the /api/artifact HTTP endpoints both operate on.
/// Ownership stays inside the store and is never part of the projection.
/// </summary>
public sealed record ArtifactView(
    string Title,
    string Summary,
    string Status,
    IReadOnlyList<ArtifactEntry> Entries,
    int Version,
    DateTimeOffset UpdatedUtc);

/// <summary>
/// Per-user notebook. The first time a token's user shows up, their notebook
/// is seeded with two notes; after that it is theirs alone — no caller can
/// see another user's notes, because every access is keyed by the
/// authenticated principal's name. In-memory only; a real service would put
/// a database behind the same shape.
/// </summary>
public sealed class NotebookStore
{
    private readonly ConcurrentDictionary<string, UserNotebook> _users = new();

    public IReadOnlyList<NoteView> List(string user) => For(user).List();

    public NoteView Add(string user, string text) => For(user).Add(text);

    private UserNotebook For(string user) => _users.GetOrAdd(user, static u =>
    {
        var notebook = new UserNotebook();
        notebook.Add($"Welcome, {u} — this is your own seeded notebook. Notes here are scoped to your token's user.");
        notebook.Add("Seed note: try the add_note tool, then list_notes again to watch your notebook grow.");
        return notebook;
    });

    private sealed class UserNotebook
    {
        private readonly object _lock = new();
        private readonly List<NoteView> _notes = [];

        public IReadOnlyList<NoteView> List()
        {
            lock (_lock)
            {
                return _notes.ToArray();
            }
        }

        public NoteView Add(string text)
        {
            lock (_lock)
            {
                var note = new NoteView(_notes.Count + 1, text, DateTimeOffset.UtcNow);
                _notes.Add(note);
                return note;
            }
        }
    }
}

/// <summary>
/// Per-user living artifact: one evolving document per token user, seeded on
/// first access, then changed only through the artifact tools or the
/// /api/artifact endpoints — both read and write this same store, so a change
/// made over MCP is visible over HTTP and vice versa.
/// </summary>
public sealed class ArtifactStore
{
    private readonly ConcurrentDictionary<string, UserArtifact> _users = new();

    public ArtifactView Get(string user) => For(user).View();

    public ArtifactView Append(string user, string text) => For(user).Append(text);

    public ArtifactView SetSummary(string user, string summary) => For(user).SetSummary(summary);

    public ArtifactView SetStatus(string user, string status) => For(user).SetStatus(status);

    private UserArtifact For(string user) => _users.GetOrAdd(user, static u => new UserArtifact(u));

    private sealed class UserArtifact(string user)
    {
        private readonly object _lock = new();
        private readonly List<ArtifactEntry> _entries = [new(DateTimeOffset.UtcNow, $"Artifact created for {user}.")];
        private string _summary = $"Seed summary for {user}'s living artifact. Replace it with set_artifact_summary.";
        private string _status = "seed";
        private int _version = 1;
        private DateTimeOffset _updatedUtc = DateTimeOffset.UtcNow;

        public ArtifactView View()
        {
            lock (_lock)
            {
                return Snapshot();
            }
        }

        public ArtifactView Append(string text)
        {
            lock (_lock)
            {
                _entries.Add(new ArtifactEntry(DateTimeOffset.UtcNow, text));
                Touch();
                return Snapshot();
            }
        }

        public ArtifactView SetSummary(string summary)
        {
            lock (_lock)
            {
                _summary = summary;
                Touch();
                return Snapshot();
            }
        }

        public ArtifactView SetStatus(string status)
        {
            lock (_lock)
            {
                _status = status;
                Touch();
                return Snapshot();
            }
        }

        private void Touch()
        {
            _version++;
            _updatedUtc = DateTimeOffset.UtcNow;
        }

        private ArtifactView Snapshot() => new(
            $"{user}'s living artifact", _summary, _status, _entries.ToArray(), _version, _updatedUtc);
    }
}
