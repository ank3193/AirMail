using System.Text.Json;
using AirMail.Core.Abstractions;
using AirMail.Core.Model;
using AirMail.Core.Services;
using Microsoft.Data.Sqlite;

namespace AirMail.Storage;

/// <summary>
/// The local mail database. One connection guarded by a lock: SQLite in WAL mode answers
/// the inbox queries in well under a millisecond per row, so contention is not a concern for v1.
/// </summary>
public sealed class SqliteMailStore : IMailStore, IDisposable
{
    private readonly SqliteConnection _db;
    private readonly Lock _lock = new();
    private SqliteTransaction? _tx;

    /// <param name="path">Database file path, or ":memory:" for tests.</param>
    public SqliteMailStore(string path)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = path == ":memory:" ? SqliteOpenMode.Memory : SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
        };
        _db = new SqliteConnection(builder.ToString());
        _db.Open();
        Execute(Schema.Create);
        Execute($"PRAGMA user_version = {Schema.Version};");
    }

    public void Dispose() => _db.Dispose();

    // ---------- Accounts ----------

    public IReadOnlyList<Account> GetAccounts()
    {
        lock (_lock)
        {
            using var cmd = Command("SELECT id, provider, email, display_name, color, sort_order FROM accounts ORDER BY sort_order, email");
            using var r = cmd.ExecuteReader();
            var list = new List<Account>();
            while (r.Read())
            {
                list.Add(new Account(r.GetString(0), (ProviderKind)r.GetInt32(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5)));
            }

            return list;
        }
    }

    public void SaveAccount(Account account)
    {
        lock (_lock)
        {
            using var cmd = Command("""
                INSERT INTO accounts (id, provider, email, display_name, color, sort_order)
                VALUES ($id, $provider, $email, $name, $color, $sort)
                ON CONFLICT(id) DO UPDATE SET provider = $provider, email = $email, display_name = $name, color = $color, sort_order = $sort
                """);
            cmd.Parameters.AddWithValue("$id", account.Id);
            cmd.Parameters.AddWithValue("$provider", (int)account.Provider);
            cmd.Parameters.AddWithValue("$email", account.Email);
            cmd.Parameters.AddWithValue("$name", account.DisplayName);
            cmd.Parameters.AddWithValue("$color", account.Color);
            cmd.Parameters.AddWithValue("$sort", account.SortOrder);
            cmd.ExecuteNonQuery();
        }
    }

    public void RemoveAccount(string accountId)
    {
        lock (_lock)
        {
            using var tx = Begin();
            ExecuteWith("DELETE FROM messages WHERE account_id = $a", accountId);
            ExecuteWith("DELETE FROM sync_state WHERE account_id = $a", accountId);
            ExecuteWith("DELETE FROM accounts WHERE id = $a", accountId);
            tx.Commit();
        }
    }

    public string? GetSyncCursor(string accountId)
    {
        lock (_lock)
        {
            using var cmd = Command("SELECT cursor FROM sync_state WHERE account_id = $a");
            cmd.Parameters.AddWithValue("$a", accountId);
            return cmd.ExecuteScalar() as string;
        }
    }

    public void SetSyncCursor(string accountId, string? cursor)
    {
        lock (_lock)
        {
            using var cmd = Command("""
                INSERT INTO sync_state (account_id, cursor) VALUES ($a, $c)
                ON CONFLICT(account_id) DO UPDATE SET cursor = $c
                """);
            cmd.Parameters.AddWithValue("$a", accountId);
            cmd.Parameters.AddWithValue("$c", (object?)cursor ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- Messages ----------

    public void UpsertMessage(MailMessage m, string dedupeKey, string conversationKey)
    {
        var refs = m.References.Select(MessageKeys.NormalizeMessageId).OfType<string>().ToList();
        var inReplyTo = MessageKeys.NormalizeMessageId(m.InReplyTo);
        if (inReplyTo is not null && !refs.Contains(inReplyTo))
        {
            refs.Add(inReplyTo);
        }

        lock (_lock)
        {
            using var tx = Begin();
            using (var cmd = Command("""
                INSERT INTO messages (account_id, provider_id, provider_thread_id, message_id_hdr, in_reply_to, dedupe_key,
                    conversation_key, subject, norm_subject, from_addr, from_name, to_list, cc_list, refs, participants,
                    date_utc, snippet, is_read, is_flagged, folder, has_attachments)
                VALUES ($a, $p, $t, $mid, $irt, $dk, $ck, $subj, $nsubj, $faddr, $fname, $to, $cc, $refs, $parts,
                    $date, $snip, $read, $flag, $folder, $att)
                ON CONFLICT(account_id, provider_id) DO UPDATE SET
                    provider_thread_id = $t, message_id_hdr = $mid, in_reply_to = $irt, dedupe_key = $dk,
                    conversation_key = $ck, subject = $subj, norm_subject = $nsubj, from_addr = $faddr, from_name = $fname,
                    to_list = $to, cc_list = $cc, refs = $refs, participants = $parts, date_utc = $date, snippet = $snip,
                    is_read = $read, is_flagged = $flag, folder = $folder, has_attachments = $att
                """))
            {
                cmd.Parameters.AddWithValue("$a", m.AccountId);
                cmd.Parameters.AddWithValue("$p", m.ProviderMessageId);
                cmd.Parameters.AddWithValue("$t", (object?)m.ProviderThreadId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$mid", (object?)MessageKeys.NormalizeMessageId(m.InternetMessageId) ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$irt", (object?)inReplyTo ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$dk", dedupeKey);
                cmd.Parameters.AddWithValue("$ck", conversationKey);
                cmd.Parameters.AddWithValue("$subj", m.Subject);
                cmd.Parameters.AddWithValue("$nsubj", MessageKeys.NormalizeSubject(m.Subject));
                cmd.Parameters.AddWithValue("$faddr", m.From.Address);
                cmd.Parameters.AddWithValue("$fname", (object?)m.From.Name ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$to", JsonSerializer.Serialize(m.To));
                cmd.Parameters.AddWithValue("$cc", JsonSerializer.Serialize(m.Cc));
                cmd.Parameters.AddWithValue("$refs", JsonSerializer.Serialize(m.References));
                cmd.Parameters.AddWithValue("$parts", "|" + string.Join("|", ThreadResolver.Participants(m)) + "|");
                cmd.Parameters.AddWithValue("$date", m.Date.ToUnixTimeMilliseconds());
                cmd.Parameters.AddWithValue("$snip", m.Snippet);
                cmd.Parameters.AddWithValue("$read", m.IsRead ? 1 : 0);
                cmd.Parameters.AddWithValue("$flag", m.IsFlagged ? 1 : 0);
                cmd.Parameters.AddWithValue("$folder", (int)m.Folder);
                cmd.Parameters.AddWithValue("$att", m.HasAttachments ? 1 : 0);
                cmd.ExecuteNonQuery();
            }

            using (var del = Command("DELETE FROM message_refs WHERE account_id = $a AND provider_id = $p"))
            {
                del.Parameters.AddWithValue("$a", m.AccountId);
                del.Parameters.AddWithValue("$p", m.ProviderMessageId);
                del.ExecuteNonQuery();
            }

            foreach (var r in refs)
            {
                using var ins = Command("INSERT OR IGNORE INTO message_refs (account_id, provider_id, ref_id) VALUES ($a, $p, $r)");
                ins.Parameters.AddWithValue("$a", m.AccountId);
                ins.Parameters.AddWithValue("$p", m.ProviderMessageId);
                ins.Parameters.AddWithValue("$r", r);
                ins.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public void RemoveMessages(string accountId, IEnumerable<string> providerMessageIds)
    {
        lock (_lock)
        {
            using var tx = Begin();
            foreach (var id in providerMessageIds)
            {
                using var cmd = Command("DELETE FROM messages WHERE account_id = $a AND provider_id = $p");
                cmd.Parameters.AddWithValue("$a", accountId);
                cmd.Parameters.AddWithValue("$p", id);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public void ClearAccountMessages(string accountId)
    {
        lock (_lock)
        {
            ExecuteWith("DELETE FROM messages WHERE account_id = $a", accountId);
        }
    }

    public MailMessage? GetMessage(string accountId, string providerMessageId)
    {
        lock (_lock)
        {
            using var cmd = Command($"SELECT {MessageColumns} FROM messages WHERE account_id = $a AND provider_id = $p");
            cmd.Parameters.AddWithValue("$a", accountId);
            cmd.Parameters.AddWithValue("$p", providerMessageId);
            using var r = cmd.ExecuteReader();
            return r.Read() ? ReadMessage(r) : null;
        }
    }

    public IReadOnlyList<MailMessage> GetConversation(string conversationKey)
    {
        lock (_lock)
        {
            using var cmd = Command($"SELECT {MessageColumns} FROM messages WHERE conversation_key = $c ORDER BY date_utc");
            cmd.Parameters.AddWithValue("$c", conversationKey);
            using var r = cmd.ExecuteReader();
            var list = new List<MailMessage>();
            while (r.Read())
            {
                list.Add(ReadMessage(r));
            }

            return list;
        }
    }

    // ---------- Merged inbox and search ----------

    public IReadOnlyList<InboxRow> GetInbox(int limit, int offset = 0, string? accountId = null)
    {
        lock (_lock)
        {
            using var cmd = Command($"""
                WITH src AS (
                    SELECT * FROM messages
                    WHERE folder = {(int)FolderRole.Inbox} AND ($acct IS NULL OR account_id = $acct)
                )
                {RowsQuery}
                LIMIT $limit OFFSET $offset
                """);
            cmd.Parameters.AddWithValue("$acct", (object?)accountId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$limit", limit);
            cmd.Parameters.AddWithValue("$offset", offset);
            return ReadRows(cmd);
        }
    }

    public IReadOnlyList<InboxRow> Search(string query, int limit = 50)
    {
        var match = ToFtsQuery(query);
        if (match.Length == 0)
        {
            return [];
        }

        lock (_lock)
        {
            using var cmd = Command($"""
                WITH src AS (
                    SELECT m.* FROM messages_fts f JOIN messages m ON m.rowid = f.rowid
                    WHERE messages_fts MATCH $q AND m.folder NOT IN ({(int)FolderRole.Trash}, {(int)FolderRole.Spam})
                )
                {RowsQuery}
                LIMIT $limit
                """);
            cmd.Parameters.AddWithValue("$q", match);
            cmd.Parameters.AddWithValue("$limit", limit);
            return ReadRows(cmd);
        }
    }

    // ---------- IThreadIndex ----------

    public string? FindConversationByMessageId(string internetMessageId)
    {
        var id = MessageKeys.NormalizeMessageId(internetMessageId);
        if (id is null)
        {
            return null;
        }

        lock (_lock)
        {
            using var cmd = Command("""
                SELECT conversation_key FROM messages WHERE message_id_hdr = $id
                UNION ALL
                SELECT m.conversation_key FROM message_refs r
                    JOIN messages m ON m.account_id = r.account_id AND m.provider_id = r.provider_id
                    WHERE r.ref_id = $id
                LIMIT 1
                """);
            cmd.Parameters.AddWithValue("$id", id);
            return cmd.ExecuteScalar() as string;
        }
    }

    public string? FindConversationByProviderThread(string accountId, string providerThreadId)
    {
        lock (_lock)
        {
            using var cmd = Command("SELECT conversation_key FROM messages WHERE account_id = $a AND provider_thread_id = $t LIMIT 1");
            cmd.Parameters.AddWithValue("$a", accountId);
            cmd.Parameters.AddWithValue("$t", providerThreadId);
            return cmd.ExecuteScalar() as string;
        }
    }

    public string? FindConversationBySubject(string normalizedSubject, IReadOnlyCollection<string> participants, DateTimeOffset around, TimeSpan window)
    {
        lock (_lock)
        {
            using var cmd = Command("""
                SELECT conversation_key, participants FROM messages
                WHERE norm_subject = $s AND date_utc BETWEEN $from AND $to
                ORDER BY date_utc DESC
                """);
            cmd.Parameters.AddWithValue("$s", normalizedSubject);
            cmd.Parameters.AddWithValue("$from", (around - window).ToUnixTimeMilliseconds());
            cmd.Parameters.AddWithValue("$to", (around + window).ToUnixTimeMilliseconds());
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var stored = r.GetString(1);
                if (participants.Any(p => stored.Contains("|" + p + "|", StringComparison.Ordinal)))
                {
                    return r.GetString(0);
                }
            }

            return null;
        }
    }

    // ---------- Helpers ----------

    /// <summary>
    /// Groups the rows of a CTE named "src" into one row per conversation. Copies of the
    /// same email in two accounts count once (DISTINCT dedupe_key) but list both accounts.
    /// </summary>
    private const string RowsQuery = """
        , conv AS (
            SELECT conversation_key,
                   MAX(date_utc) AS latest,
                   COUNT(DISTINCT dedupe_key) AS n,
                   MAX(is_read = 0) AS unread,
                   MAX(is_flagged) AS flagged,
                   GROUP_CONCAT(DISTINCT account_id) AS accts
            FROM src GROUP BY conversation_key
        )
        SELECT c.conversation_key, s.subject, s.from_addr, s.from_name, s.snippet, c.latest, c.n, c.unread, c.flagged, c.accts
        FROM conv c JOIN src s ON s.conversation_key = c.conversation_key AND s.date_utc = c.latest
        GROUP BY c.conversation_key
        ORDER BY c.latest DESC
        """;

    private const string MessageColumns = """
        account_id, provider_id, provider_thread_id, message_id_hdr, in_reply_to, subject, from_addr, from_name,
        to_list, cc_list, refs, date_utc, snippet, is_read, is_flagged, folder, has_attachments
        """;

    private static MailMessage ReadMessage(SqliteDataReader r) => new()
    {
        AccountId = r.GetString(0),
        ProviderMessageId = r.GetString(1),
        ProviderThreadId = r.IsDBNull(2) ? null : r.GetString(2),
        InternetMessageId = r.IsDBNull(3) ? null : r.GetString(3),
        InReplyTo = r.IsDBNull(4) ? null : r.GetString(4),
        Subject = r.GetString(5),
        From = new EmailAddress(r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7)),
        To = JsonSerializer.Deserialize<List<EmailAddress>>(r.GetString(8)) ?? [],
        Cc = JsonSerializer.Deserialize<List<EmailAddress>>(r.GetString(9)) ?? [],
        References = JsonSerializer.Deserialize<List<string>>(r.GetString(10)) ?? [],
        Date = DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(11)),
        Snippet = r.GetString(12),
        IsRead = r.GetInt32(13) != 0,
        IsFlagged = r.GetInt32(14) != 0,
        Folder = (FolderRole)r.GetInt32(15),
        HasAttachments = r.GetInt32(16) != 0,
    };

    private static List<InboxRow> ReadRows(SqliteCommand cmd)
    {
        using var r = cmd.ExecuteReader();
        var rows = new List<InboxRow>();
        while (r.Read())
        {
            rows.Add(new InboxRow(
                ConversationKey: r.GetString(0),
                Subject: r.GetString(1),
                LatestFrom: new EmailAddress(r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3)),
                Snippet: r.GetString(4),
                LatestDate: DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(5)),
                MessageCount: r.GetInt32(6),
                HasUnread: r.GetInt32(7) != 0,
                IsFlagged: r.GetInt32(8) != 0,
                AccountIds: r.GetString(9).Split(',')));
        }

        return rows;
    }

    /// <summary>Turn user words into a safe FTS5 query: every word must match as a prefix.</summary>
    internal static string ToFtsQuery(string query) =>
        string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Replace("\"", ""))
            .Where(w => w.Length > 0)
            .Select(w => $"\"{w}\"*"));

    private SqliteCommand Command(string sql)
    {
        var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = _tx;
        return cmd;
    }

    /// <summary>Start a transaction that every command made inside it joins. Call only while holding the lock.</summary>
    private Tx Begin()
    {
        _tx = _db.BeginTransaction();
        return new Tx(this);
    }

    private readonly struct Tx(SqliteMailStore owner) : IDisposable
    {
        public void Commit() => owner._tx!.Commit();

        public void Dispose()
        {
            owner._tx?.Dispose();
            owner._tx = null;
        }
    }

    private void Execute(string sql)
    {
        using var cmd = Command(sql);
        cmd.ExecuteNonQuery();
    }

    private void ExecuteWith(string sql, string accountId)
    {
        using var cmd = Command(sql);
        cmd.Parameters.AddWithValue("$a", accountId);
        cmd.ExecuteNonQuery();
    }
}
