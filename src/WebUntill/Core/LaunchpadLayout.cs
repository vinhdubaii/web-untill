using System.Globalization;
using System.Text;

namespace WebUntill;

/// <summary>Search and paging for the Launchpad. No UI types here so it can be tested anywhere.</summary>
public static class LaunchpadLayout
{
    public const double CellWidth = 156;
    public const double CellHeight = 148;
    private const int MaxColumns = 7;
    private const int MaxRows = 5;

    public static (int Columns, int Rows) Grid(double width, double height) => (
        Math.Clamp((int)(width / CellWidth), 1, MaxColumns),
        Math.Clamp((int)(height / CellHeight), 1, MaxRows));

    public static int Pages(int count, int perPage) => Math.Max(1, (count + perPage - 1) / perPage);

    public static bool Matches(WebApp app, string query)
    {
        var wanted = Fold(query);
        return wanted.Length == 0 || Fold(app.Name).Contains(wanted) || Fold(app.Url).Contains(wanted);
    }

    // Lower case without accents, so "doc bao" finds "Đọc Báo".
    private static string Fold(string text)
    {
        var result = new StringBuilder();
        foreach (var c in text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                result.Append(c == 'đ' ? 'd' : c);
        return result.ToString();
    }
}
