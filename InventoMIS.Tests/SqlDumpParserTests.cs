using InventoMIS.Migration;

namespace InventoMIS.Tests;

public class SqlDumpParserTests
{
    private static SqlDumpLegacySource Parse(string sql)
    {
        var path = Path.Combine(Path.GetTempPath(), $"dump-{Guid.NewGuid():N}.sql");
        File.WriteAllText(path, sql);
        try
        {
            return new SqlDumpLegacySource(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Parses_multi_row_insert_with_nulls_strings_and_numbers()
    {
        var source = Parse("""
            CREATE TABLE `customers` (`CustomerID` int(11));
            INSERT INTO `customers` (`CustomerID`, `CompanyName`, `Contact1`, `District`) VALUES
            (1, 'Bandari Fency', 9847645103, 'parbat'),
            (2, 'O''Brien & Sons', NULL, ''),
            (3, 'Says \'hi\'\nthere', 0, 'Kath, mandu');
            """);

        Assert.True(await source.TableExistsAsync("customers"));
        Assert.False(await source.TableExistsAsync("nope"));
        var rows = await source.ReadAsync("customers");
        Assert.Equal(3, rows.Count);

        Assert.Equal(1, rows[0].Int("CustomerID"));
        Assert.Equal("Bandari Fency", rows[0].Str("CompanyName"));
        Assert.Equal("9847645103", rows[0].Str("Contact1"));

        Assert.Equal("O'Brien & Sons", rows[1].Str("CompanyName"));
        Assert.Null(rows[1].Str("Contact1"));          // NULL literal
        Assert.Null(rows[1].Str("District"));          // empty string → null via Str()

        Assert.Equal("Says 'hi'\nthere", rows[2].Str("CompanyName")); // escapes
        Assert.Equal("Kath, mandu", rows[2].Str("District"));         // comma inside string
    }

    [Fact]
    public async Task Accumulates_multiple_insert_statements_per_table()
    {
        var source = Parse("""
            INSERT INTO `colors` (`ColorId`, `Colors`) VALUES (1, 'Blue'), (2, 'Black');
            INSERT INTO `colors` (`ColorId`, `Colors`) VALUES (3, 'Red');
            """);
        Assert.Equal(3, (await source.ReadAsync("colors")).Count);
    }

    [Fact]
    public async Task Row_helpers_parse_dates_and_decimals_tolerantly()
    {
        var source = Parse("""
            INSERT INTO `t` (`d1`, `d2`, `d3`, `amt`) VALUES
            ('2015-07-08 10:55:11', '0000-00-00 00:00:00', '20150708105511', '1234.56');
            """);
        var row = (await source.ReadAsync("t"))[0];
        Assert.Equal(new DateTime(2015, 7, 8, 10, 55, 11), row.Date("d1"));
        Assert.Null(row.Date("d2"));                     // MySQL zero-date
        Assert.Equal(new DateTime(2015, 7, 8, 10, 55, 11), row.Date("d3")); // yyyyMMddHHmmss
        Assert.Equal(1234.56m, row.Dec("amt"));
        Assert.Equal(0m, row.Dec("missing"));
    }
}
