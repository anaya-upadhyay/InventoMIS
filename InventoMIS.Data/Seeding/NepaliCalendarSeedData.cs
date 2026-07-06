using InventoMIS.Core.Calendar;

namespace InventoMIS.Data.Seeding;

/// <summary>
/// Bikram Sambat month tables. BS 2020–2080 are copied verbatim from the legacy calendar table
/// (inventory_MBT_23_Sept.sql). BS 2081–2090 extend coverage using the month data published in
/// the widely used nepali-datetime reference tables; anchors verified against real dates
/// (1 Baishakh 2081 = 2024-04-13, 2082 = 2025-04-14, 2083 = 2026-04-14). A unit test asserts
/// chain consistency (each year's start = previous start + previous total days).
/// </summary>
public static class NepaliCalendarSeedData
{
    private sealed record Row(int Year, DateTime StartAd, params int[] Months);

    private static readonly Row[] Rows =
    [
        // --- Legacy dump data (BS 2020–2080) ---
        new(2020, new DateTime(1963, 4, 14), 31, 31, 31, 32, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2021, new DateTime(1964, 4, 13), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2022, new DateTime(1965, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 30),
        new(2023, new DateTime(1966, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 30, 29, 31),
        new(2024, new DateTime(1967, 4, 14), 31, 31, 31, 32, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2025, new DateTime(1968, 4, 13), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2026, new DateTime(1969, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2027, new DateTime(1970, 4, 14), 30, 32, 31, 32, 31, 30, 30, 30, 29, 30, 29, 31),
        new(2028, new DateTime(1971, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2029, new DateTime(1972, 4, 13), 31, 31, 32, 31, 32, 30, 30, 29, 30, 29, 30, 30),
        new(2030, new DateTime(1973, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2031, new DateTime(1974, 4, 14), 30, 32, 31, 32, 31, 30, 30, 30, 29, 30, 29, 31),
        new(2032, new DateTime(1975, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2033, new DateTime(1976, 4, 13), 31, 31, 32, 32, 31, 30, 30, 29, 30, 29, 30, 30),
        new(2034, new DateTime(1977, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2035, new DateTime(1978, 4, 14), 30, 32, 31, 32, 31, 31, 29, 30, 30, 29, 29, 31),
        new(2036, new DateTime(1979, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2037, new DateTime(1980, 4, 13), 31, 31, 32, 32, 31, 30, 30, 29, 30, 29, 30, 30),
        new(2038, new DateTime(1981, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2039, new DateTime(1982, 4, 14), 31, 31, 31, 32, 31, 31, 29, 30, 30, 29, 30, 30),
        new(2040, new DateTime(1983, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2041, new DateTime(1984, 4, 13), 31, 31, 32, 32, 31, 30, 30, 29, 30, 29, 30, 30),
        new(2042, new DateTime(1985, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2043, new DateTime(1986, 4, 14), 31, 31, 31, 32, 31, 31, 29, 30, 30, 29, 30, 30),
        new(2044, new DateTime(1987, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2045, new DateTime(1988, 4, 13), 31, 32, 31, 32, 31, 30, 30, 29, 30, 29, 30, 30),
        new(2046, new DateTime(1989, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2047, new DateTime(1990, 4, 14), 31, 31, 31, 32, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2048, new DateTime(1991, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2049, new DateTime(1992, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 30),
        new(2050, new DateTime(1993, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 30, 29, 31),
        // Corrected from the legacy dump, which recorded m3=31 (364-day year — impossible;
        // the chain test caught it). Standard tables give Ashadh 2051 = 32 days.
        new(2051, new DateTime(1994, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2052, new DateTime(1995, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2053, new DateTime(1996, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 30),
        new(2054, new DateTime(1997, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 30, 29, 31),
        new(2055, new DateTime(1998, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2056, new DateTime(1999, 4, 14), 31, 31, 32, 31, 32, 30, 30, 29, 30, 29, 30, 30),
        new(2057, new DateTime(2000, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2058, new DateTime(2001, 4, 14), 30, 32, 31, 32, 31, 30, 30, 30, 29, 30, 29, 31),
        new(2059, new DateTime(2002, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2060, new DateTime(2003, 4, 14), 31, 31, 32, 32, 31, 30, 30, 29, 30, 29, 30, 30),
        new(2061, new DateTime(2004, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2062, new DateTime(2005, 4, 14), 30, 32, 31, 32, 31, 31, 29, 30, 29, 30, 29, 31),
        new(2063, new DateTime(2006, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2064, new DateTime(2007, 4, 14), 31, 31, 32, 32, 31, 30, 30, 29, 30, 29, 30, 30),
        new(2065, new DateTime(2008, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2066, new DateTime(2009, 4, 14), 31, 31, 31, 32, 31, 31, 29, 30, 30, 29, 29, 31),
        new(2067, new DateTime(2010, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2068, new DateTime(2011, 4, 14), 31, 31, 32, 32, 31, 30, 30, 29, 30, 29, 30, 30),
        new(2069, new DateTime(2012, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2070, new DateTime(2013, 4, 14), 31, 31, 31, 32, 31, 31, 29, 30, 30, 29, 30, 30),
        new(2071, new DateTime(2014, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2072, new DateTime(2015, 4, 14), 31, 32, 31, 32, 31, 30, 30, 29, 30, 29, 30, 30),
        new(2073, new DateTime(2016, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 31),
        new(2074, new DateTime(2017, 4, 14), 31, 31, 31, 32, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2075, new DateTime(2018, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2076, new DateTime(2019, 4, 14), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 30),
        new(2077, new DateTime(2020, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 30, 29, 31),
        new(2078, new DateTime(2021, 4, 14), 31, 31, 31, 32, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2079, new DateTime(2022, 4, 14), 31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30),
        new(2080, new DateTime(2023, 4, 14), 31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 30),
        // --- Extended data (BS 2081–2090), see class remarks ---
        new(2081, new DateTime(2024, 4, 13), 31, 32, 31, 32, 31, 30, 30, 30, 29, 30, 30, 30),
        new(2082, new DateTime(2025, 4, 14), 30, 32, 31, 32, 31, 30, 30, 30, 29, 30, 30, 30),
        new(2083, new DateTime(2026, 4, 14), 31, 31, 32, 31, 31, 30, 30, 30, 29, 30, 30, 30),
        new(2084, new DateTime(2027, 4, 14), 31, 31, 32, 31, 31, 30, 30, 30, 29, 30, 30, 30),
        new(2085, new DateTime(2028, 4, 13), 31, 32, 31, 32, 30, 31, 30, 30, 29, 30, 30, 30),
        new(2086, new DateTime(2029, 4, 14), 30, 32, 31, 32, 31, 30, 30, 30, 29, 30, 30, 30),
        new(2087, new DateTime(2030, 4, 14), 31, 31, 32, 31, 31, 31, 30, 30, 29, 30, 30, 30),
        new(2088, new DateTime(2031, 4, 15), 30, 31, 32, 32, 30, 31, 30, 30, 29, 30, 30, 30),
        new(2089, new DateTime(2032, 4, 14), 30, 32, 31, 32, 31, 30, 30, 30, 29, 30, 30, 30),
        new(2090, new DateTime(2033, 4, 14), 30, 32, 31, 32, 31, 30, 30, 30, 29, 30, 30, 30),
    ];

    public static IReadOnlyList<NepaliCalendarYear> GetYears() =>
        Rows.Select(r => new NepaliCalendarYear
        {
            NepaliYear = r.Year,
            StartDateAd = r.StartAd,
            M1 = r.Months[0], M2 = r.Months[1], M3 = r.Months[2], M4 = r.Months[3],
            M5 = r.Months[4], M6 = r.Months[5], M7 = r.Months[6], M8 = r.Months[7],
            M9 = r.Months[8], M10 = r.Months[9], M11 = r.Months[10], M12 = r.Months[11],
        }).ToList();
}
