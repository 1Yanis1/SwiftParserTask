using System.Globalization;
using System.Text;
using SwiftParser.Api.Models;

namespace SwiftParser.Api.Parsing;

public class SwiftParser
{
    public SwiftParseResult Parse(string rawMessage)
    {
        if (string.IsNullOrWhiteSpace(rawMessage))
        {
            return SwiftParseResult.Fail("Message is empty.");
        }

        string normalized = rawMessage.Replace("\r\n", "\n").Replace("\r", "\n").Trim();

        if (!normalized.Contains('{') || !normalized.Contains('}'))
        {
            return SwiftParseResult.Fail("Message does not contain SWIFT block delimiters '{' and '}'.");
        }

        Dictionary<int, string> blocks;
        try
        {
            blocks = ExtractBlocks(normalized);
        }
        catch (Exception ex)
        {
            return SwiftParseResult.Fail(ex.Message);
        }

        if (!blocks.ContainsKey(1) || string.IsNullOrWhiteSpace(blocks[1]))
        {
            return SwiftParseResult.Fail("Block 1 (basic header) is missing or empty.");
        }

        if (!blocks.ContainsKey(2) || string.IsNullOrWhiteSpace(blocks[2]))
        {
            return SwiftParseResult.Fail("Block 2 (application header) is missing or empty.");
        }

        if (!blocks.ContainsKey(4) || string.IsNullOrWhiteSpace(blocks[4]))
        {
            return SwiftParseResult.Fail("Block 4 (text block) is missing or empty.");
        }

        string block1 = blocks[1];
        string block2 = blocks[2];
        string block4 = blocks[4];

        if (!block2.Contains("103"))
        {
            return SwiftParseResult.Fail("Block 2 does not indicate message type 103 (expected MT103 in application header).");
        }

        Dictionary<string, string> tags = ParseBlock4Fields(block4);
        SwiftMessageRecord record = new SwiftMessageRecord();
        record.Block1Raw = block1.Trim();
        record.Block2Raw = block2.Trim();
        record.Block4Raw = block4.Trim();
        record.Sender = ExtractSenderFromBlock1(block1);
        record.Receiver = ExtractReceiverFromBlock2(block2);
        record.Reference = GetTag(tags, "20");
        record.BankOperationCode = GetTag(tags, "23B");
        record.OrderingCustomer = FirstNonEmpty(GetTag(tags, "50K"), GetTag(tags, "50F"), GetTag(tags, "50A"));
        record.Beneficiary = FirstNonEmpty(GetTag(tags, "59"), GetTag(tags, "59A"), GetTag(tags, "59F"));
        record.RemittanceInfo = GetTag(tags, "70");
        record.CreatedAtUtc = DateTimeOffset.UtcNow;

        string valueDate;
        string currency;
        decimal? amount;
        if (TryParseField32A(GetTag(tags, "32A"), out valueDate, out currency, out amount))
        {
            record.ValueDate = valueDate;
            record.Currency = currency;
            record.Amount = amount;
        }

        if (string.IsNullOrWhiteSpace(record.Reference))
        {
            return SwiftParseResult.Fail("Mandatory field :20: (transaction reference) is missing in Block 4.");
        }

        if (string.IsNullOrWhiteSpace(record.Currency) || record.Amount == null)
        {
            return SwiftParseResult.Fail("Mandatory field :32A: (value date, currency, amount) is missing or could not be parsed.");
        }

        return SwiftParseResult.Ok(record);
    }

    private static Dictionary<int, string> ExtractBlocks(string message)
    {
        Dictionary<int, string> blocks = new Dictionary<int, string>();
        int i = 0;
        while (i < message.Length)
        {
            while (i < message.Length && char.IsWhiteSpace(message[i]))
            {
                i++;
            }

            if (i >= message.Length)
            {
                break;
            }

            if (message[i] != '{')
            {
                throw new InvalidOperationException("Expected '{' starting a SWIFT block.");
            }

            i++;
            int blockNumStart = i;
            while (i < message.Length && char.IsDigit(message[i]))
            {
                i++;
            }

            if (i == blockNumStart || i >= message.Length || message[i] != ':')
            {
                throw new InvalidOperationException("Invalid block header.");
            }

            string blockDigits = message.Substring(blockNumStart, i - blockNumStart);
            int blockNumber = int.Parse(blockDigits);
            i++;

            if (blockNumber == 4)
            {
                int textStart = i;
                int endNl = FindEndOfBlock4(message, textStart);
                if (endNl < 0)
                {
                    throw new InvalidOperationException("Block 4 must end with newline, '-', then '}'.");
                }

                string inner = message.Substring(textStart, endNl - textStart).Trim('\n');
                blocks[blockNumber] = inner;
                int j = endNl + 1;
                while (j < message.Length && message[j] != '}')
                {
                    j++;
                }

                if (j >= message.Length)
                {
                    throw new InvalidOperationException("Block 4 missing closing '}'.");
                }

                i = j + 1;
                continue;
            }

            int contentStart = i;
            int nested = 0;
            for (; i < message.Length; i++)
            {
                char c = message[i];
                if (c == '{')
                {
                    nested++;
                }
                else if (c == '}')
                {
                    if (nested > 0)
                    {
                        nested--;
                    }
                    else
                    {
                        blocks[blockNumber] = message.Substring(contentStart, i - contentStart);
                        i++;
                        break;
                    }
                }
            }

            if (!blocks.ContainsKey(blockNumber))
            {
                throw new InvalidOperationException("Unterminated block " + blockNumber + ".");
            }
        }

        return blocks;
    }

    private static int FindEndOfBlock4(string message, int textStart)
    {
        for (int idx = textStart; idx < message.Length; idx++)
        {
            if (message[idx] != '\n')
            {
                continue;
            }

            int lineStart = idx + 1;
            if (lineStart >= message.Length)
            {
                continue;
            }

            int nextNl = message.IndexOf('\n', lineStart);
            if (nextNl < 0)
            {
                nextNl = message.Length;
            }

            string line = message.Substring(lineStart, nextNl - lineStart).Trim();
            if (line == "-")
            {
                return idx;
            }
        }

        return -1;
    }

    private static Dictionary<string, string> ParseBlock4Fields(string block4Text)
    {
        string[] lines = block4Text.Split('\n');
        Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string currentTag = "";
        StringBuilder current = new StringBuilder();

        for (int n = 0; n < lines.Length; n++)
        {
            string line = lines[n].TrimEnd('\r');
            string tag;
            string value;
            if (TryParseTagLine(line, out tag, out value))
            {
                if (currentTag.Length > 0)
                {
                    fields[currentTag] = current.ToString().Trim();
                    current.Clear();
                }

                currentTag = tag;
                current.Append(value);
            }
            else if (currentTag.Length > 0)
            {
                if (current.Length > 0)
                {
                    current.Append('\n');
                }

                current.Append(line);
            }
        }

        if (currentTag.Length > 0)
        {
            fields[currentTag] = current.ToString().Trim();
        }

        return fields;
    }

    private static bool TryParseTagLine(string line, out string tag, out string value)
    {
        tag = "";
        value = "";
        if (line.Length < 4)
        {
            return false;
        }

        if (line[0] != ':')
        {
            return false;
        }

        int i = 1;
        while (i < line.Length)
        {
            char c = line[i];
            if (char.IsDigit(c) || (c >= 'A' && c <= 'Z'))
            {
                i++;
            }
            else
            {
                break;
            }
        }

        if (i >= line.Length || line[i] != ':')
        {
            return false;
        }

        tag = line.Substring(1, i - 1);
        value = line.Substring(i + 1);
        return true;
    }

    private static string? GetTag(Dictionary<string, string> tags, string key)
    {
        if (tags.ContainsKey(key))
        {
            return tags[key];
        }

        return null;
    }

    private static string? FirstNonEmpty(string? a, string? b, string? c)
    {
        if (!string.IsNullOrWhiteSpace(a))
        {
            return a.Trim();
        }

        if (!string.IsNullOrWhiteSpace(b))
        {
            return b.Trim();
        }

        if (!string.IsNullOrWhiteSpace(c))
        {
            return c.Trim();
        }

        return null;
    }

    private static string? ExtractSenderFromBlock1(string block1)
    {
        string s = block1.Trim();
        if (s.Length < 14)
        {
            return s;
        }

        string after = s.Substring(3);
        int take = after.Length > 12 ? 12 : after.Length;
        string lt = after.Substring(0, take);
        if (lt.Length >= 11)
        {
            return lt.Substring(0, 11);
        }

        return lt;
    }

    private static string? ExtractReceiverFromBlock2(string block2)
    {
        string s = block2.Trim();
        if (s.StartsWith("I103") && s.Length >= 15)
        {
            string rest = s.Substring(4);
            int take = rest.Length > 12 ? 12 : rest.Length;
            string lt = rest.Substring(0, take);
            if (lt.Length >= 11)
            {
                return lt.Substring(0, 11);
            }

            return lt;
        }

        if (s.StartsWith("O103") && s.Length >= 38)
        {
            string rest = s.Substring(26);
            int take = rest.Length > 12 ? 12 : rest.Length;
            string lt = rest.Substring(0, take);
            if (lt.Length >= 11)
            {
                return lt.Substring(0, 11);
            }

            return lt;
        }

        if (s.Length > 0)
        {
            return s;
        }

        return null;
    }

    private static bool TryParseField32A(string? field32A, out string valueDateIso, out string currency, out decimal? amount)
    {
        valueDateIso = "";
        currency = "";
        amount = null;
        if (string.IsNullOrWhiteSpace(field32A))
        {
            return false;
        }

        string compact = field32A.Replace("\n", "").Replace("\r", "").Trim();
        if (compact.Length < 10)
        {
            return false;
        }

        string yyMmDd = compact.Substring(0, 6);
        currency = compact.Substring(6, 3);
        string amountPart = compact.Substring(9).Replace(",", ".");
        if (!decimal.TryParse(amountPart, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal amt))
        {
            return false;
        }

        try
        {
            int yy = int.Parse(yyMmDd.Substring(0, 2));
            int mm = int.Parse(yyMmDd.Substring(2, 2));
            int dd = int.Parse(yyMmDd.Substring(4, 2));
            int year = yy >= 70 ? 1900 + yy : 2000 + yy;
            DateTime dt = new DateTime(year, mm, dd);
            valueDateIso = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        catch
        {
            valueDateIso = yyMmDd;
        }

        amount = amt;
        return true;
    }
}

public class SwiftParseResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
    public SwiftMessageRecord? Record { get; set; }

    public static SwiftParseResult Ok(SwiftMessageRecord record)
    {
        SwiftParseResult r = new SwiftParseResult();
        r.Success = true;
        r.Record = record;
        r.Error = null;
        return r;
    }

    public static SwiftParseResult Fail(string error)
    {
        SwiftParseResult r = new SwiftParseResult();
        r.Success = false;
        r.Error = error;
        r.Record = null;
        return r;
    }
}
