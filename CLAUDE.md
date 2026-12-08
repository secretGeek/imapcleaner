# imapcleaner

## Prompt log (mandatory)

Every single prompt must be appended verbatim to `prompts.md`, immediately and with no exceptions, regardless of whether any code change is needed.

Format: `prompts.md` is a plain numbered list, one prompt per line, CRLF (`\r\n`) line endings, no headings or blank lines:

```
1. First prompt text
2. Second prompt text
```

- Number each new prompt one higher than the last line of the file.
- Always append at the end of the file. Never insert a prompt earlier in the file.
- If a prompt spans multiple lines, join it onto a single line (replace line breaks with spaces) so each list item stays on one line.
- After appending, you MUST read back the end of `prompts.md` to verify the new prompt appears as the last line with the correct number.

## Project

`imapcleaner` is a C# (.NET 10) command-line tool for cleaning old email out of an IMAP mailbox (Gmail by default). It uses MailKit.

Source: `src/imapcleaner/Program.cs` (single file: command dispatch, option parsing, minimal `.env` loader).

Run from `src/imapcleaner`:

```
dotnet run -- <COMMAND> [options]
```

### Commands

- `LIST` — lists date, from address and subject of up to `--limit` emails in `--folder` received on or before `--maxDate` (oldest first). Opens the folder read-only.
- `FOLDERS` — lists the full name of every folder (the values to pass to `--folder`, e.g. `INBOX/Forwarded` on Gmail).
- `DELETE` — **permanently** deletes up to `--limit` emails (oldest first) received on or before `--maxDate`. The goal is to reclaim space, so it must never merely move mail to Trash. Before confirming it prints the count in red, says PERMANENTLY, and shows the first and last email in the set (just one line if only one email). The user must retype the exact count; anything else (including empty input / EOF) cancels with "Not confirmed" and exit code 5.
  - Non-Gmail: flag `\Deleted` + expunge in place (UID EXPUNGE when UIDPLUS is available).
  - Gmail (`X-GM-EXT-1`): `\Deleted`+expunge outside Trash only removes the label (mail stays in All Mail), so it moves the messages to `[Gmail]/Trash`, then flags + UID-expunges exactly those messages (tracked via the UIDPLUS COPYUID map) inside Trash. Refuses to run if Trash or UIDPLUS is missing. If `--folder` is Trash itself, it expunges in place.

### Options

Precedence: command-line flag, then `.env` in the current directory, then environment variable.

| Flag         | Env var         | Default          |
|--------------|-----------------|------------------|
| `--username` | `IMAP_USERNAME` | (required)       |
| `--password` | `IMAP_PASSWORD` | (required)       |
| `--maxDate`  | `IMAP_MAXDATE`  | required for LIST/DELETE; `01-Jan-2025` or `2025-01-01` |
| `--limit`    | `IMAP_LIMIT`    | 10               |
| `--folder`   | `IMAP_FOLDER`   | INBOX            |
| `--host`     | `IMAP_HOST`     | imap.gmail.com   |
| `--port`     | `IMAP_PORT`     | 993 (SSL)        |

### Notes

- "On or before maxDate" is implemented as IMAP `BEFORE maxDate+1` on the internal (received) date.
- `.env` is git-ignored; `.env.example` is the template. Gmail requires an App Password.
- Exit codes: 0 ok, 1 bad arguments, 3 auth failure, 4 IMAP/connection error, 5 delete not confirmed.
- MailKit 5.x: capabilities are checked with `client.Capabilities.Contains(ImapCapability.X)` (not the old flags enum).
