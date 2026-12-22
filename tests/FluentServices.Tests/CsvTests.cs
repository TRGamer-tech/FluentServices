using System.Text;

namespace FluentServices.Tests;

public class CsvTests
{
    private static string Text(params string[] fields) => Encoding.UTF8.GetString(Csv.Write(["A"], [fields]))[1..].Split("\r\n", 2)[1];

    [Fact]
    public void TheFile_BeginsWithTheMarkExcelNeeds_AndItsHeader()
    {
        byte[] csv = Csv.Write(["Name", "State"], [["Spooler", "Running"]]);

        Assert.Equal([0xEF, 0xBB, 0xBF], csv[..3]);
        Assert.Equal("Name,State\r\nSpooler,Running\r\n", Encoding.UTF8.GetString(csv[3..]));
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a, b", "\"a, b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("two\r\nlines", "\"two\r\nlines\"")]
    [InlineData("", "")]
    public void AFieldThatWouldBreakTheTable_IsQuoted(string field, string expected) => Assert.Equal(expected + "\r\n", Text(field));

    [Theory]
    [InlineData("=cmd|'/c calc'!A1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@SUM(A1)")]
    public void WhatASpreadsheetWouldRun_StaysText(string field) => Assert.StartsWith("'" + field[0], Text(field).TrimStart('"'));
}
