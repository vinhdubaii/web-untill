namespace WebUntill;

/// <summary>Orders names like Explorer and Finder do: "file2" comes before "file10", case does not matter.</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                var (a, b) = (Run(x, ref i, char.IsAsciiDigit), Run(y, ref j, char.IsAsciiDigit));
                var byNumber = CompareNumbers(a, b);
                if (byNumber != 0) return byNumber;
                continue;
            }
            var (left, right) = (Run(x, ref i, c => !char.IsAsciiDigit(c)), Run(y, ref j, c => !char.IsAsciiDigit(c)));
            var byText = string.Compare(left, right, StringComparison.CurrentCultureIgnoreCase);
            if (byText != 0) return byText;
        }
        // One side ran out: the shorter name is first.
        return (x.Length - i).CompareTo(y.Length - j);
    }

    private static string Run(string text, ref int index, Func<char, bool> belongs)
    {
        var start = index;
        while (index < text.Length && belongs(text[index])) index++;
        return text.Substring(start, index - start);
    }

    // Digit runs of any length, without overflowing: drop leading zeros, then longer is bigger.
    private static int CompareNumbers(string a, string b)
    {
        var (x, y) = (a.TrimStart('0'), b.TrimStart('0'));
        if (x.Length != y.Length) return x.Length.CompareTo(y.Length);
        var byDigits = string.CompareOrdinal(x, y);
        if (byDigits != 0) return byDigits;
        return b.Length.CompareTo(a.Length); // "01" before "1": more zeros sort first
    }
}
