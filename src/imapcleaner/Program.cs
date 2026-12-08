using System.Globalization;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;

namespace ImapCleaner;

internal static class Program
{
    private const string Usage = """
        Usage: imapcleaner FOLDERS [--username <user>] [--password <pass>]
               imapcleaner <LIST|DELETE> --maxDate <dd-MMM-yyyy> [--limit <n>]
                           [--username <user>] [--password <pass>]
                           [--host <host>] [--port <port>] [--folder <folder>]

          FOLDERS  List the full name of every folder (use these with --folder).
          LIST     List date, sender and subject of up to <limit> emails received on or before maxDate.
          DELETE   PERMANENTLY delete up to <limit> emails received on or before maxDate
                   (shows first/last email and asks you to retype the count to confirm).

        Options (may also be set in a .env file or environment variables):
          --username   IMAP_USERNAME
          --password   IMAP_PASSWORD
          --host       IMAP_HOST     (default imap.gmail.com)
          --port       IMAP_PORT     (default 993, SSL)
          --folder     IMAP_FOLDER   (default INBOX)
          --limit      IMAP_LIMIT    (default 10)
          --maxDate    e.g. 01-Jan-2025 (required for LIST and DELETE)
        """;

    private static async Task<int> Main(string[] args)
    {
        try
        {
            var options = Options.Parse(args);
            return options.Command switch
            {
                "LIST" => await ListAsync(options),
                "FOLDERS" => await FoldersAsync(options),
                "DELETE" => await DeleteAsync(options),
                _ => Fail($"Unknown command '{options.Command}'."),
            };
        }
        catch (ArgumentException ex)
        {
            return Fail(ex.Message);
        }
        catch (MailKit.Security.AuthenticationException ex)
        {
            Console.Error.WriteLine($"Authentication failed: {ex.Message}");
            return 3;
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or IOException or ImapProtocolException or ImapCommandException or FolderNotFoundException)
        {
            Console.Error.WriteLine($"IMAP error: {ex.Message}");
            return 4;
        }
    }

    private static async Task<ImapClient> ConnectAsync(Options o)
    {
        var client = new ImapClient();
        await client.ConnectAsync(o.Host, o.Port, MailKit.Security.SecureSocketOptions.SslOnConnect);
        await client.AuthenticateAsync(o.Username, o.Password);
        return client;
    }

    /// <summary>Returns the UIDs (oldest first) of all messages received on or before maxDate.</summary>
    private static async Task<List<UniqueId>> FindOldMessagesAsync(IMailFolder folder, Options o)
    {
        // IMAP BEFORE is strictly-less-than on the internal (received) date, so add a day
        // to make it "received on or before maxDate".
        var uids = await folder.SearchAsync(SearchQuery.DeliveredBefore(o.MaxDate.AddDays(1)));
        return uids.OrderBy(u => u.Id).ToList();
    }

    private static async Task<int> ListAsync(Options o)
    {
        using var client = await ConnectAsync(o);
        var folder = await client.GetFolderAsync(o.Folder);
        await folder.OpenAsync(FolderAccess.ReadOnly);

        var uids = await FindOldMessagesAsync(folder, o);
        Console.WriteLine($"{uids.Count} message(s) in '{o.Folder}' received on or before {o.MaxDate:dd-MMM-yyyy}. Showing up to {o.Limit}.");

        var selected = uids.Take(o.Limit).ToList();
        if (selected.Count > 0)
        {
            var summaries = await folder.FetchAsync(selected,
                MessageSummaryItems.Envelope | MessageSummaryItems.InternalDate | MessageSummaryItems.UniqueId);

            foreach (var s in summaries.OrderBy(s => s.UniqueId.Id))
                Console.WriteLine(FormatSummary(s));
        }

        await client.DisconnectAsync(true);
        return 0;
    }

    private static async Task<int> DeleteAsync(Options o)
    {
        using var client = await ConnectAsync(o);
        var folder = await client.GetFolderAsync(o.Folder);
        await folder.OpenAsync(FolderAccess.ReadWrite);

        var uids = await FindOldMessagesAsync(folder, o);
        var selected = uids.Take(o.Limit).ToList();

        if (selected.Count == 0)
        {
            Console.WriteLine($"No messages in '{o.Folder}' received on or before {o.MaxDate:dd-MMM-yyyy}. Nothing to delete.");
            await client.DisconnectAsync(true);
            return 0;
        }

        // On Gmail, flagging \Deleted + expunge outside Trash (by default) only removes the label;
        // the mail survives in All Mail and still uses space. The only reliable permanent delete
        // is: move to Trash, then flag \Deleted + expunge those messages inside Trash.
        IMailFolder? gmailTrash = null;
        if (client.Capabilities.Contains(ImapCapability.GMailExt1))
        {
            gmailTrash = GetTrashFolder(client)
                ?? throw new ImapProtocolException("Gmail server detected but its Trash folder could not be found; refusing to delete.");
            if (string.Equals(gmailTrash.FullName, folder.FullName, StringComparison.OrdinalIgnoreCase))
                gmailTrash = null; // already in Trash: flag + expunge in place is permanent
            else if (!client.Capabilities.Contains(ImapCapability.UidPlus))
                throw new ImapProtocolException("Gmail server without UIDPLUS; cannot safely track messages into Trash. Refusing to delete.");
        }

        Console.WriteLine($"{uids.Count} message(s) in '{o.Folder}' were received on or before {o.MaxDate:dd-MMM-yyyy} (limit {o.Limit}).");
        Console.WriteLine();
        WriteRed($"WARNING: {selected.Count} message(s) will be PERMANENTLY deleted. This cannot be undone.");

        var ends = selected.Count == 1 ? [selected[0]] : new List<UniqueId> { selected[0], selected[^1] };
        var endSummaries = (await folder.FetchAsync(ends,
                MessageSummaryItems.Envelope | MessageSummaryItems.InternalDate | MessageSummaryItems.UniqueId))
            .ToDictionary(s => s.UniqueId);
        if (selected.Count == 1)
        {
            Console.WriteLine($"  Only:  {FormatSummary(endSummaries.GetValueOrDefault(selected[0]))}");
        }
        else
        {
            Console.WriteLine($"  First: {FormatSummary(endSummaries.GetValueOrDefault(selected[0]))}");
            Console.WriteLine($"  Last:  {FormatSummary(endSummaries.GetValueOrDefault(selected[^1]))}");
        }
        Console.WriteLine();
        Console.Write($"To confirm, type the number {selected.Count} and press Enter (anything else cancels): ");

        var answer = Console.ReadLine();
        if (answer is null || answer.Trim() != selected.Count.ToString(CultureInfo.InvariantCulture))
        {
            Console.WriteLine("Not confirmed. No messages were deleted.");
            await client.DisconnectAsync(true);
            return 5;
        }

        if (gmailTrash is not null)
        {
            var map = await folder.MoveToAsync(selected, gmailTrash);
            var inTrash = map.Destination.ToList();
            await gmailTrash.OpenAsync(FolderAccess.ReadWrite);
            await ExpungeAsync(client, gmailTrash, inTrash);
            if (inTrash.Count != selected.Count)
                Console.Error.WriteLine($"Warning: {selected.Count} moved to Trash but only {inTrash.Count} could be tracked and expunged; check '{gmailTrash.FullName}'.");
            Console.WriteLine($"Permanently deleted {inTrash.Count} message(s).");
        }
        else
        {
            await ExpungeAsync(client, folder, selected);
            Console.WriteLine($"Permanently deleted {selected.Count} message(s).");
        }

        await client.DisconnectAsync(true);
        return 0;
    }

    private static async Task ExpungeAsync(ImapClient client, IMailFolder folder, IList<UniqueId> uids)
    {
        if (uids.Count == 0) return;
        await folder.AddFlagsAsync(uids, MessageFlags.Deleted, silent: true);
        if (client.Capabilities.Contains(ImapCapability.UidPlus))
            await folder.ExpungeAsync(uids); // only expunge the messages we flagged
        else
            await folder.ExpungeAsync();
    }

    private static string FormatSummary(IMessageSummary? s)
    {
        if (s is null) return "(could not fetch message details)";
        var date = s.InternalDate?.ToString("yyyy-MM-dd HH:mm") ?? "????-??-?? ??:??";
        var from = s.Envelope?.From.Mailboxes.FirstOrDefault()?.Address ?? "(unknown sender)";
        return $"{date}  {from,-35}  {s.Envelope?.Subject ?? "(no subject)"}";
    }

    private static IMailFolder? GetTrashFolder(ImapClient client)
    {
        if (!client.Capabilities.Contains(ImapCapability.SpecialUse) &&
            !client.Capabilities.Contains(ImapCapability.XList))
            return null;

        try { return client.GetFolder(SpecialFolder.Trash); }
        catch (NotSupportedException) { return null; }
    }

    private static async Task<int> FoldersAsync(Options o)
    {
        using var client = await ConnectAsync(o);
        var folders = await client.GetFoldersAsync(client.PersonalNamespaces[0]);

        // INBOX is not always returned as a subfolder of the root namespace.
        var names = folders.Select(f => f.FullName).Append(client.Inbox.FullName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase);

        foreach (var name in names)
            Console.WriteLine(name);

        await client.DisconnectAsync(true);
        return 0;
    }

    private static void WriteRed(string message)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Red;
        try { Console.WriteLine(message); }
        finally { Console.ForegroundColor = previous; }
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine($"Error: {message}");
        Console.Error.WriteLine();
        Console.Error.WriteLine(Usage);
        return 1;
    }
}


internal sealed record Options(
    string Command, string Username, string Password, string Host, int Port,
    string Folder, int Limit, DateTime MaxDate)
{
    public static Options Parse(string[] args)
    {
        var env = DotEnv.Load(Path.Combine(Directory.GetCurrentDirectory(), ".env"));
        string? command = null;
        var flags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--"))
            {
                if (i + 1 >= args.Length) throw new ArgumentException($"Missing value for {args[i]}.");
                flags[args[i][2..]] = args[++i];
            }
            else if (command is null) command = args[i].ToUpperInvariant();
            else throw new ArgumentException($"Unexpected argument '{args[i]}'.");
        }

        string? Get(string flag, string envKey) =>
            flags.TryGetValue(flag, out var v) ? v
            : env.TryGetValue(envKey, out var e) ? e
            : Environment.GetEnvironmentVariable(envKey);

        string Required(string flag, string envKey) =>
            Get(flag, envKey) is { Length: > 0 } v ? v
            : throw new ArgumentException($"--{flag} (or {envKey}) is required.");

        if (command is null) throw new ArgumentException("A command (FOLDERS, LIST, or DELETE) is required.");

        var maxDate = DateTime.MinValue;
        if (command != "FOLDERS")
        {
            var maxDateText = Required("maxDate", "IMAP_MAXDATE");
            if (!DateTime.TryParseExact(maxDateText, ["dd-MMM-yyyy", "d-MMM-yyyy", "yyyy-MM-dd"],
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out maxDate))
                throw new ArgumentException($"Invalid maxDate '{maxDateText}'. Use e.g. 01-Jan-2025.");
        }

        var limitText = Get("limit", "IMAP_LIMIT") ?? "10";
        if (!int.TryParse(limitText, out var limit) || limit < 1)
            throw new ArgumentException($"Invalid limit '{limitText}'. Must be a positive integer.");

        var portText = Get("port", "IMAP_PORT") ?? "993";
        if (!int.TryParse(portText, out var port))
            throw new ArgumentException($"Invalid port '{portText}'.");

        return new Options(
            command,
            Required("username", "IMAP_USERNAME"),
            Required("password", "IMAP_PASSWORD"),
            Get("host", "IMAP_HOST") ?? "imap.gmail.com",
            port,
            Get("folder", "IMAP_FOLDER") ?? "INBOX",
            limit,
            maxDate.Date);
    }
}

internal static class DotEnv
{
    public static Dictionary<string, string> Load(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return result;

        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0])
                value = value[1..^1];
            result[key] = value;
        }
        return result;
    }
}
