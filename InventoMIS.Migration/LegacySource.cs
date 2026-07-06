using System.Globalization;
using System.Text;
using MySqlConnector;

namespace InventoMIS.Migration;

/// <summary>
/// Uniform read-only view over the legacy database. Two implementations: a live MySQL
/// connection, or a phpMyAdmin .sql dump parsed directly (no MySQL install needed).
/// Rows are column→string dictionaries; typed access via <see cref="Row"/> helpers.
/// </summary>
public interface ILegacySource
{
    Task<bool> TableExistsAsync(string table);
    Task<List<Row>> ReadAsync(string table);
}

/// <summary>One legacy row with tolerant, culture-invariant accessors.</summary>
public class Row(Dictionary<string, string?> values)
{
    private readonly Dictionary<string, string?> _values =
        new(values, StringComparer.OrdinalIgnoreCase);

    public bool Has(string column) => _values.ContainsKey(column);

    public string? Str(string column) =>
        _values.TryGetValue(column, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    public int Int(string column, int fallback = 0) =>
        int.TryParse(Str(column), NumberStyles.Any, CultureInfo.InvariantCulture, out var v)
            ? v : fallback;

    public int? IntOrNull(string column)
    {
        var v = Int(column, int.MinValue);
        return v == int.MinValue ? null : v;
    }

    public decimal Dec(string column, decimal fallback = 0) =>
        decimal.TryParse(Str(column), NumberStyles.Any, CultureInfo.InvariantCulture, out var v)
            ? v : fallback;

    public DateTime? Date(string column)
    {
        var raw = Str(column);
        if (raw is null || raw.StartsWith("0000"))
            return null;
        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt;
        // Legacy forms sometimes wrote yyyyMMddHHmmss strings.
        if (DateTime.TryParseExact(raw, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out dt))
            return dt;
        return null;
    }
}

public class MySqlLegacySource(string connectionString) : ILegacySource, IAsyncDisposable
{
    private MySqlConnection? _connection;

    private async Task<MySqlConnection> OpenAsync()
    {
        if (_connection is null)
        {
            _connection = new MySqlConnection(connectionString);
            await _connection.OpenAsync();
        }
        return _connection;
    }

    public async Task<bool> TableExistsAsync(string table)
    {
        var conn = await OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT COUNT(*) FROM information_schema.tables " +
            "WHERE table_schema = DATABASE() AND table_name = @t";
        cmd.Parameters.AddWithValue("@t", table);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync()) > 0;
    }

    public async Task<List<Row>> ReadAsync(string table)
    {
        var conn = await OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT * FROM `{table}`"; // table names come from our fixed list
        var rows = new List<Row>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var values = new Dictionary<string, string?>();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                values[reader.GetName(i)] = reader.IsDBNull(i)
                    ? null
                    : reader.GetValue(i) switch
                    {
                        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                        bool b => b ? "1" : "0",
                        byte[] bytes => bytes.Length > 0 && bytes[0] != 0 ? "1" : "0", // bit(1)
                        var other => Convert.ToString(other, CultureInfo.InvariantCulture),
                    };
            }
            rows.Add(new Row(values));
        }
        return rows;
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
            await _connection.DisposeAsync();
    }
}

/// <summary>
/// Parses a phpMyAdmin/mysqldump .sql file: `INSERT INTO `t` (`c1`, `c2`, …) VALUES (…), (…);`
/// statements (possibly several per table). Enough for the legacy dumps; not a general SQL parser.
/// </summary>
public class SqlDumpLegacySource : ILegacySource
{
    private readonly Dictionary<string, List<Row>> _tables = new(StringComparer.OrdinalIgnoreCase);

    public SqlDumpLegacySource(string dumpPath)
    {
        var sql = File.ReadAllText(dumpPath);
        Parse(sql);
    }

    public Task<bool> TableExistsAsync(string table) =>
        Task.FromResult(_tables.ContainsKey(table));

    public Task<List<Row>> ReadAsync(string table) =>
        Task.FromResult(_tables.TryGetValue(table, out var rows) ? rows : []);

    private void Parse(string sql)
    {
        var index = 0;
        while (true)
        {
            index = sql.IndexOf("INSERT INTO `", index, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
                break;
            index += "INSERT INTO `".Length;
            var tableEnd = sql.IndexOf('`', index);
            var table = sql[index..tableEnd];
            index = tableEnd + 1;

            // Column list: (`c1`, `c2`, ...)
            var open = sql.IndexOf('(', index);
            var close = sql.IndexOf(')', open);
            var columns = sql[(open + 1)..close]
                .Split(',')
                .Select(c => c.Trim().Trim('`'))
                .ToArray();

            var valuesKeyword = sql.IndexOf("VALUES", close, StringComparison.OrdinalIgnoreCase);
            index = valuesKeyword + "VALUES".Length;

            if (!_tables.TryGetValue(table, out var rows))
                _tables[table] = rows = [];

            // Tuples until the terminating ';'
            while (true)
            {
                while (index < sql.Length && (char.IsWhiteSpace(sql[index]) || sql[index] == ','))
                    index++;
                if (index >= sql.Length || sql[index] == ';')
                {
                    index++;
                    break;
                }
                if (sql[index] != '(')
                    break; // malformed; stop this statement

                var (values, next) = ParseTuple(sql, index);
                index = next;
                var dict = new Dictionary<string, string?>();
                for (var i = 0; i < columns.Length && i < values.Count; i++)
                    dict[columns[i]] = values[i];
                rows.Add(new Row(dict));
            }
        }
    }

    /// <summary>Parses one (v1, 'v2', NULL, …) tuple starting at '('; returns values + next index.</summary>
    private static (List<string?> Values, int Next) ParseTuple(string sql, int start)
    {
        var values = new List<string?>();
        var i = start + 1;
        var current = new StringBuilder();
        var inString = false;

        while (i < sql.Length)
        {
            var ch = sql[i];
            if (inString)
            {
                if (ch == '\\' && i + 1 < sql.Length)
                {
                    // MySQL backslash escapes: keep the escaped char literally.
                    var escaped = sql[i + 1];
                    current.Append(escaped switch
                    {
                        'n' => '\n', 'r' => '\r', 't' => '\t', '0' => '\0',
                        _ => escaped,
                    });
                    i += 2;
                    continue;
                }
                if (ch == '\'')
                {
                    if (i + 1 < sql.Length && sql[i + 1] == '\'')
                    {
                        current.Append('\''); // doubled quote escape
                        i += 2;
                        continue;
                    }
                    inString = false;
                    i++;
                    continue;
                }
                current.Append(ch);
                i++;
                continue;
            }

            switch (ch)
            {
                case '\'':
                    inString = true;
                    // Mark as string value (so empty string differs from NULL).
                    current.Append('\0');
                    i++;
                    break;
                case ',':
                    values.Add(Finish(current));
                    i++;
                    break;
                case ')':
                    values.Add(Finish(current));
                    return (values, i + 1);
                default:
                    if (!char.IsWhiteSpace(ch))
                        current.Append(ch);
                    i++;
                    break;
            }
        }
        return (values, i);

        static string? Finish(StringBuilder sb)
        {
            var raw = sb.ToString();
            sb.Clear();
            if (raw.StartsWith('\0'))
                return raw[1..]; // quoted string (may be empty)
            return raw.Equals("NULL", StringComparison.OrdinalIgnoreCase) || raw.Length == 0
                ? null
                : raw;
        }
    }
}
