using SaaSFEA.Web.Components.Spreadsheets;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies Excel TSV and RFC 4180 CSV clipboard parsing and formatting in <see cref="SpreadsheetClipboardCodec"/>.
/// </summary>
public sealed class SpreadsheetClipboardCodecTests
{
    [Fact]
    public void ParseDelimitedGrid_ExcelTsvWithTrailingNewline_PreservesExactCellsAndEmptyColumns()
    {
        string tsv = "N1\t0\t0\t0\r\nN2\t12.5\t\t0\r\n";

        IReadOnlyList<IReadOnlyList<string>> rows = SpreadsheetClipboardCodec.ParseDelimitedGrid(tsv);

        Assert.Equal(2, rows.Count);
        Assert.Equal(["N1", "0", "0", "0"], rows[0]);
        Assert.Equal(["N2", "12.5", "", "0"], rows[1]);
    }

    [Fact]
    public void ParseDelimitedGrid_CsvWithQuotedCommasAndEscapedQuotes_ParsesCorrectly()
    {
        string csv = "\"MAT-1\",\"Steel, \"\"A992\"\"\",Steel,29000\n\"MAT-2\",Concrete,Concrete,3605";

        IReadOnlyList<IReadOnlyList<string>> rows = SpreadsheetClipboardCodec.ParseDelimitedGrid(csv);

        Assert.Equal(2, rows.Count);
        Assert.Equal(["MAT-1", "Steel, \"A992\"", "Steel", "29000"], rows[0]);
        Assert.Equal(["MAT-2", "Concrete", "Concrete", "3605"], rows[1]);
    }

    [Fact]
    public void ParseDelimitedGrid_SingleColumnThousandsFormattedNumbers_DoesNotSplitOnCommas()
    {
        string raw = "1,250.50\r\n29,000\r\n";

        IReadOnlyList<IReadOnlyList<string>> rows = SpreadsheetClipboardCodec.ParseDelimitedGrid(raw);

        Assert.Equal(2, rows.Count);
        Assert.Single(rows[0]);
        Assert.Equal("1,250.50", rows[0][0]);
        Assert.Equal("29,000", rows[1][0]);
    }

    [Fact]
    public void FormatTsv_RoundTripsSpecialCharacters()
    {
        IReadOnlyList<IReadOnlyList<string>> input =
        [
            ["ID", "Notes"],
            ["M1", "Beam \"A\"\tMain"],
            ["M2", "Line1\nLine2"],
        ];

        string tsv = SpreadsheetClipboardCodec.FormatTsv(input);
        IReadOnlyList<IReadOnlyList<string>> roundTrip = SpreadsheetClipboardCodec.ParseDelimitedGrid(tsv);

        Assert.Equal(3, roundTrip.Count);
        Assert.Equal("Beam \"A\"\tMain", roundTrip[1][1]);
        Assert.Equal("Line1\nLine2", roundTrip[2][1]);
    }
}
