using System.Text;

namespace MailRove.Infrastructure;

public static class TextUtils
{
    /// <summary>Creates a single-line preview: whitespace and line breaks collapsed, length capped.</summary>
    public static string MakePreview(string? text, int maxLength = 200)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var sb = new StringBuilder(Math.Min(text.Length, maxLength + 1));
        bool lastWasSpace = true;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                if (!lastWasSpace) sb.Append(' ');
                lastWasSpace = true;
            }
            else
            {
                sb.Append(ch);
                lastWasSpace = false;
            }
            if (sb.Length >= maxLength) break;
        }
        var s = sb.ToString().TrimEnd();
        if (s.Length >= maxLength && s.Length < text.Length) s += "…";
        return s;
    }

    /// <summary>Splits text into chunks of a maximum length without breaking surrogate pairs.</summary>
    public static IEnumerable<string> Chunk(string text, int chunkSize)
    {
        if (chunkSize < 2) throw new ArgumentOutOfRangeException(nameof(chunkSize));
        int pos = 0;
        while (pos < text.Length)
        {
            int len = Math.Min(chunkSize, text.Length - pos);
            if (pos + len < text.Length && char.IsHighSurrogate(text[pos + len - 1])) len--;
            yield return text.Substring(pos, len);
            pos += len;
        }
    }

    /// <summary>Removes characters not allowed in XML 1.0 (required for XLSX files).</summary>
    public static string RemoveInvalidXmlChars(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        StringBuilder? sb = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool valid;
            if (char.IsHighSurrogate(c))
            {
                valid = i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
                if (valid)
                {
                    sb?.Append(c).Append(text[i + 1]);
                    i++;
                    continue;
                }
            }
            else if (char.IsLowSurrogate(c)) valid = false;
            else valid = c == '\t' || c == '\n' || c == '\r' || (c >= 0x20 && c <= 0xD7FF) || (c >= 0xE000 && c <= 0xFFFD);

            if (!valid)
            {
                sb ??= new StringBuilder(text, 0, i, text.Length);
                continue;
            }
            sb?.Append(c);
        }
        return sb?.ToString() ?? text;
    }
}
