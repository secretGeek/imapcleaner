# imapcleaner

A small .NET command-line tool for cleaning old email out of an IMAP mailbox (Gmail by default), to reclaim storage space.

> [!CAUTION]
> **This is a dangerous tool.** It is designed to deliberately and **permanently delete email**. Deleted messages are *not* moved to Trash for later recovery; they are expunged from the server and cannot be brought back.
>
> The software is provided **"as is", without warranty of any kind**, express or implied. The authors accept **no liability** for lost email, lost data or any other damage arising from its use. See [LICENSE](LICENSE).
>
> Use it only on mailboxes you own, only after backing up anything you might want to keep, and always run `LIST` first to see exactly what would be affected.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- An IMAP account. For Gmail you need IMAP enabled and an [App Password](https://support.google.com/accounts/answer/185833) (your normal password will not work).

## Usage

```
.\imapcleaner.exe <COMMAND> [options]
```

### Commands

| Command   | What it does |
|-----------|--------------|
| `FOLDERS` | Lists the full name of every folder (the values to pass to `--folder`, e.g. `INBOX/Forwarded` on Gmail). |
| `LIST`    | Read-only. Lists date, sender and subject of up to `--limit` emails in `--folder` received on or before `--maxDate`, oldest first. |
| `DELETE`  | **Permanently** deletes up to `--limit` emails (oldest first) received on or before `--maxDate`. |

### How DELETE protects you (a little)

Before deleting anything, `DELETE`:

1. prints, **in red**, how many messages will be PERMANENTLY deleted;
2. shows the first and last email in the set (or just the one, if there is only one);
3. asks you to retype the exact count. Anything else, including an empty line, cancels with "Not confirmed" (exit code 5).

These checks reduce the chance of a mistake. They do not eliminate it. Once you confirm, the email is gone.

On Gmail, removing a message from a label (and `inbox` is just a label) does not free space (it stays in All Mail), so `DELETE` moves the messages to `[Gmail]/Trash` and immediately expunges those messages from Trash. On other servers it flags them `\Deleted` and expunges them in place.

### Options

Each option can come from a command-line flag, a `.env` file in the current directory, or an environment variable (in that order of precedence). Copy `.env.example` to `.env` to get started; `.env` is git-ignored.

| Flag         | Env var         | Default |
|--------------|-----------------|---------|
| `--username` | `IMAP_USERNAME` | (required) |
| `--password` | `IMAP_PASSWORD` | (required) |
| `--maxDate`  | `IMAP_MAXDATE`  | required for `LIST`/`DELETE`; `01-Jan-2025` or `2025-01-01` |
| `--limit`    | `IMAP_LIMIT`    | 10 |
| `--folder`   | `IMAP_FOLDER`   | INBOX |
| `--host`     | `IMAP_HOST`     | imap.gmail.com |
| `--port`     | `IMAP_PORT`     | 993 (SSL) |

"On or before `maxDate`" uses the message's received (internal) date.

### Example

```
dotnet run -- LIST   --maxDate 01-Jan-2020 --limit 20
dotnet run -- DELETE --maxDate 01-Jan-2020 --limit 20
```

### Exit codes

| Code | Meaning |
|------|---------|
| 0 | OK |
| 1 | Bad arguments |
| 3 | Authentication failure |
| 4 | IMAP / connection error |
| 5 | Delete not confirmed |

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE). Provided as is, with no warranty.
