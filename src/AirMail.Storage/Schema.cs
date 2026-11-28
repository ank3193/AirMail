namespace AirMail.Storage;

internal static class Schema
{
    public const int Version = 1;

    public const string Create = """
        PRAGMA journal_mode = WAL;
        PRAGMA synchronous = NORMAL;
        PRAGMA foreign_keys = ON;

        CREATE TABLE IF NOT EXISTS accounts (
            id            TEXT PRIMARY KEY,
            provider      INTEGER NOT NULL,
            email         TEXT NOT NULL,
            display_name  TEXT NOT NULL,
            color         TEXT NOT NULL,
            sort_order    INTEGER NOT NULL DEFAULT 0
        );

        CREATE TABLE IF NOT EXISTS sync_state (
            account_id    TEXT PRIMARY KEY REFERENCES accounts(id) ON DELETE CASCADE,
            cursor        TEXT
        );

        -- One row per copy: the same email in two accounts is two rows with one dedupe_key.
        CREATE TABLE IF NOT EXISTS messages (
            account_id          TEXT NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
            provider_id         TEXT NOT NULL,
            provider_thread_id  TEXT,
            message_id_hdr      TEXT,
            in_reply_to         TEXT,
            dedupe_key          TEXT NOT NULL,
            conversation_key    TEXT NOT NULL,
            subject             TEXT NOT NULL,
            norm_subject        TEXT NOT NULL,
            from_addr           TEXT NOT NULL,
            from_name           TEXT,
            to_list             TEXT NOT NULL,
            cc_list             TEXT NOT NULL,
            refs                TEXT NOT NULL,
            participants        TEXT NOT NULL,
            date_utc            INTEGER NOT NULL,
            snippet             TEXT NOT NULL,
            is_read             INTEGER NOT NULL,
            is_flagged          INTEGER NOT NULL,
            folder              INTEGER NOT NULL,
            has_attachments     INTEGER NOT NULL,
            PRIMARY KEY (account_id, provider_id)
        );

        CREATE INDEX IF NOT EXISTS ix_messages_folder_date ON messages(folder, date_utc DESC);
        CREATE INDEX IF NOT EXISTS ix_messages_conversation ON messages(conversation_key);
        CREATE INDEX IF NOT EXISTS ix_messages_msgid ON messages(message_id_hdr);
        CREATE INDEX IF NOT EXISTS ix_messages_thread ON messages(account_id, provider_thread_id);
        CREATE INDEX IF NOT EXISTS ix_messages_subject ON messages(norm_subject, date_utc);

        -- Every Message-ID a message points at, so a parent that arrives after its reply joins the same conversation.
        CREATE TABLE IF NOT EXISTS message_refs (
            account_id    TEXT NOT NULL,
            provider_id   TEXT NOT NULL,
            ref_id        TEXT NOT NULL,
            PRIMARY KEY (account_id, provider_id, ref_id),
            FOREIGN KEY (account_id, provider_id) REFERENCES messages(account_id, provider_id) ON DELETE CASCADE
        );
        CREATE INDEX IF NOT EXISTS ix_refs_ref ON message_refs(ref_id);

        CREATE VIRTUAL TABLE IF NOT EXISTS messages_fts USING fts5(
            subject, from_name, from_addr, snippet,
            content = 'messages', content_rowid = 'rowid', tokenize = 'unicode61 remove_diacritics 2'
        );

        CREATE TRIGGER IF NOT EXISTS messages_ai AFTER INSERT ON messages BEGIN
            INSERT INTO messages_fts(rowid, subject, from_name, from_addr, snippet)
            VALUES (new.rowid, new.subject, new.from_name, new.from_addr, new.snippet);
        END;
        CREATE TRIGGER IF NOT EXISTS messages_ad AFTER DELETE ON messages BEGIN
            INSERT INTO messages_fts(messages_fts, rowid, subject, from_name, from_addr, snippet)
            VALUES ('delete', old.rowid, old.subject, old.from_name, old.from_addr, old.snippet);
        END;
        CREATE TRIGGER IF NOT EXISTS messages_au AFTER UPDATE ON messages BEGIN
            INSERT INTO messages_fts(messages_fts, rowid, subject, from_name, from_addr, snippet)
            VALUES ('delete', old.rowid, old.subject, old.from_name, old.from_addr, old.snippet);
            INSERT INTO messages_fts(rowid, subject, from_name, from_addr, snippet)
            VALUES (new.rowid, new.subject, new.from_name, new.from_addr, new.snippet);
        END;
        """;
}
