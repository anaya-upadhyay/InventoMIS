using InventoMIS.Core.Calendar;
using InventoMIS.Core.Common;
using Microsoft.EntityFrameworkCore;

namespace InventoMIS.Data.Services;

/// <summary>
/// BS↔AD conversion for the UI and documents. Wraps the tested Core converter with a
/// process-wide cache of the calendar table (static reference data, seeded BS 2020–2090),
/// so every page/report can label AD dates in Bikram Sambat without extra queries.
/// </summary>
public class NepaliDateService(AppDbContext db)
{
    private static readonly object Gate = new();
    private static NepaliCalendarConverter? _converter;

    private NepaliCalendarConverter Converter
    {
        get
        {
            if (_converter is null)
            {
                lock (Gate)
                {
                    _converter ??= new NepaliCalendarConverter(
                        db.NepaliCalendarYears.AsNoTracking().ToList());
                }
            }
            return _converter;
        }
    }

    /// <summary>Legacy display format "DD/MM/YYYY" (§4.17); null when out of table range.</summary>
    public string? ToBsString(DateTime? adDate)
    {
        if (adDate is null)
            return null;
        try
        {
            return Converter.ToNepali(adDate.Value).ToString();
        }
        catch (DomainRuleException)
        {
            return null; // date outside the seeded BS table — show nothing rather than fail
        }
    }

    /// <summary>Long form, e.g. "21 Ashadh 2083"; null when out of range.</summary>
    public string? ToBsLong(DateTime? adDate)
    {
        if (adDate is null)
            return null;
        try
        {
            var bs = Converter.ToNepali(adDate.Value);
            return $"{bs.Day} {bs.MonthName} {bs.Year}";
        }
        catch (DomainRuleException)
        {
            return null;
        }
    }
}
