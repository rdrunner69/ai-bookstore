using System.Text;
using System.Text.RegularExpressions;

namespace AIBookstore.Web.Tests;

/// <summary>
/// S1 T5 (#46): no literal user-visible text in Razor views. Checks text between tags, the
/// alt/title/aria-label/placeholder attributes, ViewData["Title"] literals and string literals
/// chosen by a ternary in text position.
/// </summary>
public class ViewTextGuardTests
{
    // S1 T5
    [Fact]
    public void Views_ContainNoLiteralUserVisibleText()
    {
        var web = Path.Combine(RepositoryRoot.Path, "src", "AIBookstore.Web");
        var views = Directory.EnumerateFiles(web, "*.cshtml", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]"))
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.NotEmpty(views);

        var found = views.SelectMany(f => RazorText.Literals(File.ReadAllText(f))
            .Select(text => $"{Path.GetRelativePath(web, f)}: {text}")).ToArray();

        Assert.True(found.Length == 0,
            $"{found.Length} literal texts in views:{Environment.NewLine}{string.Join(Environment.NewLine, found)}");
    }
}

/// <summary>A small scanner, enough for these views: it drops Razor code and looks at what is left.</summary>
internal static class RazorText
{
    public static IEnumerable<string> Literals(string source)
    {
        var found = new List<string>();
        source = Regex.Replace(source, @"@\*.*?\*@|<!--.*?-->|<(style|script)\b.*?</\1>", " ",
            RegexOptions.Singleline | RegexOptions.IgnoreCase);
        found.AddRange(Regex.Matches(source, @"ViewData\[""Title""\]\s*=\s*\$?""([^""]*\p{L}[^""]*)""")
            .Select(m => m.Groups[1].Value));

        var markup = StripRazor(source, found);

        foreach (Match tag in Regex.Matches(markup, @"<[^<>]*>"))
        {
            found.AddRange(Regex
                .Matches(tag.Value, @"(?<![\w-])(?:alt|title|aria-label|placeholder)\s*=\s*""([^""]*\p{L}[^""]*)""")
                .Select(m => m.Groups[1].Value.Trim()));
        }

        var text = Regex.Replace(markup, @"<[^<>]*>", "\n");
        text = Regex.Replace(text, @"\}\s*else(\s+if\s*\(.*?\))?\s*\{|&#?\w+;", " ");
        found.AddRange(text.Split('\n').Select(l => l.Trim()).Where(l => Regex.IsMatch(l, @"\p{L}")));
        return found;
    }

    private static string StripRazor(string source, List<string> found)
    {
        var output = new StringBuilder();
        var i = 0;
        while (i < source.Length)
        {
            if (source[i] != '@')
            {
                output.Append(source[i++]);
                continue;
            }

            i++;
            if (i >= source.Length) break;
            if (source[i] == '@') { i++; continue; }
            if (source[i] == '{') { i = SkipBalanced(source, i); continue; }
            var start = i;
            if (source[i] == '(')
            {
                i = SkipBalanced(source, i);
            }
            else
            {
                var word = Identifier(source, ref i);
                if (word is "using" or "model" or "inject" or "inherits" or "namespace" or "addTagHelper"
                    && !NextIs(source, i, '('))
                {
                    while (i < source.Length && source[i] != '\n') i++;
                    continue;
                }

                if (word is "if" or "foreach" or "for" or "while" or "switch" or "using" or "lock")
                {
                    while (i < source.Length && source[i] != '(') i++;
                    i = SkipBalanced(source, i);
                    continue;
                }

                if (word is "section" or "await")
                {
                    while (i < source.Length && source[i] == ' ') i++;
                    Identifier(source, ref i);
                }

                SkipMembers(source, ref i);
            }

            var inTag = output.ToString().LastIndexOf('<') > output.ToString().LastIndexOf('>');
            if (!inTag)
            {
                found.AddRange(Regex.Matches(source[start..i], @"[?:]\s*\$?""([^""]*\p{L}[^""]*)""")
                    .Select(m => m.Groups[1].Value.Trim()));
            }
        }

        return output.ToString();
    }

    private static string Identifier(string source, ref int i)
    {
        var start = i;
        while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) i++;
        return source[start..i];
    }

    private static bool NextIs(string source, int i, char expected)
    {
        while (i < source.Length && source[i] == ' ') i++;
        return i < source.Length && source[i] == expected;
    }

    private static void SkipMembers(string source, ref int i)
    {
        while (i < source.Length)
        {
            if (source[i] is '(' or '[') i = SkipBalanced(source, i);
            else if (source[i] is '.' or '?' or '!' && i + 1 < source.Length && char.IsLetter(source[i + 1]))
            {
                i++;
                Identifier(source, ref i);
            }
            else return;
        }
    }

    // From an opening bracket to just past its partner, ignoring brackets inside string literals.
    private static int SkipBalanced(string source, int i)
    {
        var depth = 0;
        for (; i < source.Length; i++)
        {
            var c = source[i];
            if (c is '"' or '\'')
            {
                for (i++; i < source.Length && source[i] != c; i++)
                {
                    if (source[i] == '\\') i++;
                }
            }
            else if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}' && --depth == 0) return i + 1;
        }

        return source.Length;
    }
}
