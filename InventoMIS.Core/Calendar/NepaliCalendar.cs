using InventoMIS.Core.Common;

namespace InventoMIS.Core.Calendar;

/// <summary>
/// Legacy calendar table: one row per Bikram Sambat year with the AD date it starts on and the
/// day count of each of its 12 months. Storage remains AD DateTime everywhere (D-12); BS is a
/// presentation/value concept.
/// </summary>
public class NepaliCalendarYear : Entity
{
    public int NepaliYear { get; set; }
    /// <summary>AD date of Baishakh 1 of this BS year.</summary>
    public DateTime StartDateAd { get; set; }
    public int M1 { get; set; }
    public int M2 { get; set; }
    public int M3 { get; set; }
    public int M4 { get; set; }
    public int M5 { get; set; }
    public int M6 { get; set; }
    public int M7 { get; set; }
    public int M8 { get; set; }
    public int M9 { get; set; }
    public int M10 { get; set; }
    public int M11 { get; set; }
    public int M12 { get; set; }

    public int DaysInMonth(int month) => month switch
    {
        1 => M1, 2 => M2, 3 => M3, 4 => M4, 5 => M5, 6 => M6,
        7 => M7, 8 => M8, 9 => M9, 10 => M10, 11 => M11, 12 => M12,
        _ => throw new ArgumentOutOfRangeException(nameof(month)),
    };

    public int TotalDays => M1 + M2 + M3 + M4 + M5 + M6 + M7 + M8 + M9 + M10 + M11 + M12;
}

/// <summary>A Bikram Sambat calendar date. Legacy displayed BS as "DD/MM/YYYY".</summary>
public readonly record struct NepaliDate(int Year, int Month, int Day)
{
    public override string ToString() => $"{Day:00}/{Month:00}/{Year:0000}";

    public static readonly string[] MonthNames =
    [
        "Baishakh", "Jesth", "Ashadh", "Shrawan", "Bhadra", "Ashoj",
        "Kartik", "Mangsir", "Paush", "Magh", "Falgun", "Chaitra",
    ];

    public string MonthName => MonthNames[Month - 1];
}

/// <summary>
/// BS ↔ AD conversion, table-driven like legacy common.EngToNepaliDate / NeptoEngDate but
/// implemented as day-offset arithmetic instead of the legacy 12-branch if-chains.
/// </summary>
public class NepaliCalendarConverter
{
    private readonly SortedDictionary<int, NepaliCalendarYear> _years;

    public NepaliCalendarConverter(IEnumerable<NepaliCalendarYear> years)
    {
        _years = new SortedDictionary<int, NepaliCalendarYear>(
            years.ToDictionary(y => y.NepaliYear));
        if (_years.Count == 0)
            throw new DomainRuleException("Nepali calendar data is empty.");
    }

    public NepaliDate ToNepali(DateTime adDate)
    {
        var date = adDate.Date;
        var year = _years.Values.LastOrDefault(y => y.StartDateAd.Date <= date)
            ?? throw new DomainRuleException($"No Nepali calendar data covers {date:yyyy-MM-dd}.");

        var offset = (int)(date - year.StartDateAd.Date).TotalDays;
        if (offset >= year.TotalDays)
            throw new DomainRuleException($"No Nepali calendar data covers {date:yyyy-MM-dd}.");

        var month = 1;
        while (offset >= year.DaysInMonth(month))
        {
            offset -= year.DaysInMonth(month);
            month++;
        }

        return new NepaliDate(year.NepaliYear, month, offset + 1);
    }

    public DateTime ToAd(NepaliDate bs)
    {
        if (!_years.TryGetValue(bs.Year, out var year))
            throw new DomainRuleException($"No Nepali calendar data for BS year {bs.Year}.");
        if (bs.Month is < 1 or > 12)
            throw new DomainRuleException($"Invalid Nepali month {bs.Month}.");
        if (bs.Day < 1 || bs.Day > year.DaysInMonth(bs.Month))
            throw new DomainRuleException(
                $"Invalid day {bs.Day} for {bs.MonthName} {bs.Year} (max {year.DaysInMonth(bs.Month)}).");

        var days = bs.Day - 1;
        for (var m = 1; m < bs.Month; m++)
            days += year.DaysInMonth(m);

        return year.StartDateAd.Date.AddDays(days);
    }

    /// <summary>Parses the legacy "DD/MM/YYYY" BS string format.</summary>
    public static NepaliDate Parse(string bsDate)
    {
        var parts = bsDate.Split('/', '-');
        if (parts.Length != 3
            || !int.TryParse(parts[0], out var day)
            || !int.TryParse(parts[1], out var month)
            || !int.TryParse(parts[2], out var year))
        {
            throw new DomainRuleException($"'{bsDate}' is not a valid BS date (expected DD/MM/YYYY).");
        }

        return new NepaliDate(year, month, day);
    }
}
