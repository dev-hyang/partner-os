# Inbox file format

The connector bridge ([ADR-0022](../adr/0022-real-source-adapters-work-instance.md)) hands messages to partner-os as files. An export outside this repository writes them, and `DropFolderSource` reads them. This page is the contract between the two.

The schemas in [`schemas/`](schemas) are the ones the code enforces: they are built into the app. The files in [`samples/`](samples) are synthetic.

## Folder

One folder per source under the inbox, by default `%USERPROFILE%\.partner-os\work\inbox`:

```text
inbox\
  email\              one of: email, chat, tracker, mr
    <name>.json       waiting; one item per file
    last-export       touched by the export at the end of every run
    processed\        ingested files, only when they are kept
    rejected\         files that failed the schema, each with <name>.json.reason.txt
```

## Rules for the export

- **Copy, do not interpret.** Fields are copied as the connector returns them. A field the schema does not know is rejected, so a summary or an urgency guess cannot slip in.
- **One file per item version.** The same `id` and `version` always get the same file name. A changed item gets a new `version` and a new file.
- **Write, then rename.** Write to `<name>.json.tmp` and rename it to `<name>.json`. Only `*.json` is read.
- **Touch `last-export` after every successful run**, also when there was nothing new. Without it, a quiet source looks like a stopped export.
- **Limits:** UTF-8, 1 MB per file, no field twice, times in RFC 3339 with an offset.

## Fields

Every file has `schemaVersion` (`1`), `source`, `id`, `version` (version or updated time) and `url` (a link to the item). The rest depends on the source:

| Source | Required | Optional |
|---|---|---|
| `email` | `threadId`, `from`, `receivedAt`, `subject`, `body` | `to`, `headers` (six names the noise filter reads) |
| `chat` | `channel`, `threadId`, `user`, `ts`, `text` | `mentions`, `isBot` |
| `tracker` | `issue.key`, `issue.summary`, `author`, `created`, `body` | `event`, `issue.type`, `issue.priority`, `isBot` |
| `mr` | `project`, `mrIid`, `author`, `createdAt`, `body` | `kind`, `isBot` |

Without `isBot` or `headers`, bot messages and newsletters reach the queue, because the noise filter reads only those fields.

A change that old files would fail needs a new `schemaVersion`.

## What partner-os does with a file

1. A scan reads the waiting files, oldest first, up to 500. Reading changes nothing on disk.
2. Valid files are stored in one database transaction, together with the cursor. An item already stored with the same `id` and `version` is not stored again.
3. After the commit, stored files are deleted, or moved to `processed\` when they are kept.
4. A file that fails the schema moves to `rejected\` with the reason. The run log shows the count only. partner-os never deletes rejected files: fix the export, then delete them or move them back.

If the scan fails before the commit, every file stays and the next scan reads it again. The cursor is for the run log only, so a file that arrives late is still read. The look-back of a first scan does not apply here: the export decides how far back it goes.

## Settings (work instance)

```json
{
  "Intake": { "Sources": [ { "Name": "tracker", "Kind": "drop-folder" } ] },
  "Sources": { "Bridge": { "KeepIngestedDays": 0, "ExportInterval": "01:00:00" } }
}
```

| Setting | Default | Meaning |
|---|---|---|
| `Sources:Bridge:InboxPath` | the folder above | Where the inbox is |
| `Sources:Bridge:KeepIngestedDays` | `0` | Days an ingested file is kept in `processed\`; `0` deletes it |
| `Sources:Bridge:ExportInterval` | 1 hour | How often the export runs. The queue page warns after two missed intervals, except for a source that is switched off |

## Safety

- The `drop-folder` kind is allowed only in the work instance. The demo refuses to start with it.
- The work instance creates missing inbox folders. It refuses to start when anyone but the current user can read the inbox. On Windows, the system account and the machine's administrators are not counted, because folder permissions cannot keep them out.
- File content is untrusted data (ADR-0006).
