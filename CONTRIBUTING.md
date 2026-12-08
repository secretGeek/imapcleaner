# Contributing to imapcleaner

Thanks for your interest. Issues and pull requests are welcome.

## Safety first

This tool permanently deletes email. Any change that touches what gets selected or deleted needs extra care.

- **Never weaken the confirmation step.** `DELETE` must keep showing the count (in red, saying PERMANENTLY), the first and last message, and must require the user to retype the exact count. Do not add flags that skip confirmation.
- **Never test against a mailbox you care about.** Use a throwaway account or a local IMAP server with disposable test data.
- **Run `LIST` before `DELETE`** with the same options, and check the results match what you expect.
- **Keep `LIST` read-only.** It opens the folder read-only and must never change the mailbox.
- Describe in your pull request how you tested any change to the delete path, including which server (Gmail or other) you used.

## Getting started

1. Install the .NET 10 SDK.
2. Clone the repository and copy `.env.example` to `.env` with your test account details. Never commit `.env` or any credentials.
3. Build and run from `src/imapcleaner`:

   ```
   dotnet build
   dotnet run -- FOLDERS
   ```

## Pull requests

- Keep changes focused; one feature or fix per pull request.
- Match the existing code style (the tool is deliberately a single `Program.cs`).
- Make sure `dotnet build` succeeds with no new warnings.
- Update `README.md` if you change commands, options, defaults or exit codes.

## Reporting bugs

Open an issue with the command you ran (with your username and password removed), what you expected, what happened, and the server you were connecting to. If a bug caused email to be deleted unexpectedly, say so clearly in the title.

## License

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
