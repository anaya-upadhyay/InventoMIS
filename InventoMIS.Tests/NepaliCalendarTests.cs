using InventoMIS.Core.Calendar;
using InventoMIS.Core.Common;
using InventoMIS.Data.Seeding;

namespace InventoMIS.Tests;

public class NepaliCalendarTests
{
    private static readonly NepaliCalendarConverter Converter =
        new(NepaliCalendarSeedData.GetYears());

    [Fact]
    public void Seed_data_chain_is_consistent()
    {
        // Each BS year must start exactly (previous start + previous total days) — this guards
        // both the legacy-dump transcription and the extended 2081+ rows.
        var years = NepaliCalendarSeedData.GetYears().OrderBy(y => y.NepaliYear).ToList();
        for (var i = 1; i < years.Count; i++)
        {
            var expected = years[i - 1].StartDateAd.AddDays(years[i - 1].TotalDays);
            Assert.Equal(expected, years[i].StartDateAd);
        }
    }

    [Theory]
    // Anchors from the legacy calendar table:
    [InlineData(2072, 1, 1, 2015, 4, 14)]
    [InlineData(2080, 1, 1, 2023, 4, 14)]
    // Real-world anchors for the extended data (Nepali New Year dates):
    [InlineData(2081, 1, 1, 2024, 4, 13)]
    [InlineData(2082, 1, 1, 2025, 4, 14)]
    [InlineData(2083, 1, 1, 2026, 4, 14)]
    public void Bs_to_ad_anchors(int by, int bm, int bd, int ay, int am, int ad)
    {
        Assert.Equal(new DateTime(ay, am, ad), Converter.ToAd(new NepaliDate(by, bm, bd)));
    }

    [Fact]
    public void Round_trip_is_identity_for_every_day_of_a_year()
    {
        var start = Converter.ToAd(new NepaliDate(2082, 1, 1));
        for (var d = 0; d < 365; d++)
        {
            var adDate = start.AddDays(d);
            var bs = Converter.ToNepali(adDate);
            Assert.Equal(adDate, Converter.ToAd(bs));
        }
    }

    [Fact]
    public void Invalid_day_for_month_throws()
    {
        // BS 2082 Baishakh has 30 days in the extended table.
        Assert.Throws<DomainRuleException>(() => Converter.ToAd(new NepaliDate(2082, 1, 31)));
    }

    [Fact]
    public void Out_of_range_date_throws()
    {
        Assert.Throws<DomainRuleException>(() => Converter.ToNepali(new DateTime(1950, 1, 1)));
        Assert.Throws<DomainRuleException>(() => Converter.ToNepali(new DateTime(2090, 1, 1)));
    }

    [Fact]
    public void Legacy_string_format_parses()
    {
        var bs = NepaliCalendarConverter.Parse("05/03/2082");
        Assert.Equal(new NepaliDate(2082, 3, 5), bs);
        Assert.Equal("05/03/2082", bs.ToString());
    }

    [Fact]
    public void Month_names_match_legacy_GetMonthName()
    {
        Assert.Equal("Baishakh", new NepaliDate(2082, 1, 1).MonthName);
        Assert.Equal("Chaitra", new NepaliDate(2082, 12, 1).MonthName);
    }
}
