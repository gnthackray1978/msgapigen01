using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using FTMContextNet.Domain.Entities.Persistent.Cache;

namespace MSGSharedData.Data.Imports;

public sealed class CsvImportException : Exception
{
    public long Record { get; }
    public CsvImportException(long record, string message) : base(message) => Record = record;
}

/// <summary>Reads UTF-8 CSV incrementally, including quoted commas, quotes and newlines.</summary>
public static class PersonCsvReader
{
    public static async IAsyncEnumerable<FTMPersonView> ReadAsync(Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        Dictionary<string, int>? headers = null;
        long record = 0;
        await foreach (var fields in ReadRecordsAsync(stream, cancellationToken))
        {
            record++;
            if (headers == null)
            {
                headers = new(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < fields.Length; i++)
                    if (string.IsNullOrWhiteSpace(fields[i]) || !headers.TryAdd(fields[i].Trim(), i))
                        throw new CsvImportException(record, "Headers must be nonempty and unique.");
                foreach (var required in new[] { "PersonId", "Forename", "Surname", "FatherId", "MotherId",
                             "BirthYear", "BirthLocation", "Lat", "Long", "SubTreeName", "Lineage", "SegInfo", "Source", "SubGroup" })
                    if (!headers.ContainsKey(required))
                        throw new CsvImportException(record, $"Missing header: {required}.");
                continue;
            }
            if (fields.Length != headers.Count)
                throw new CsvImportException(record, $"Expected {headers.Count} fields; found {fields.Length}.");

            string Text(string name, int max = int.MaxValue)
            {
                var value = fields[headers[name]].Trim();
                if (value.Length > max)
                    throw new CsvImportException(record, $"{name} exceeds {max} characters.");
                return value;
            }
            int Integer(string name, bool required = false)
            {
                var value = Text(name);
                if (value.Length == 0 && !required) return 0;
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                    || number < 0 || (required && number == 0))
                    throw new CsvImportException(record, $"{name} must be a {(required ? "positive" : "nonnegative")} integer.");
                return number;
            }
            decimal Coordinate(string name, int limit)
            {
                var value = Text(name);
                if (value.Length == 0) return 0;
                if (!decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var number) || number < -limit || number > limit)
                    throw new CsvImportException(record, $"{name} must be a decimal between {-limit} and {limit}.");
                return number;
            }

            decimal? CmAmount()
            {
                if (!headers.ContainsKey("CmAmount") || Text("CmAmount").Length == 0) return null;
                if (!decimal.TryParse(Text("CmAmount"), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var number) || number < 0 || number > 99999999.9999m
                        || decimal.Round(number, 4) != number)
                    throw new CsvImportException(record, "CmAmount must be nonnegative with at most 4 decimal places (maximum 99999999.9999).");
                return number;
            }

            var year = Integer("BirthYear");
            var tree = Text("SubTreeName", 100);
            if ((Text("Lat").Length == 0) != (Text("Long").Length == 0))
                throw new CsvImportException(record, "Supply both Lat and Long, or leave both empty.");
            yield return new FTMPersonView
            {
                PersonId = Integer("PersonId", true), FirstName = Text("Forename", 500), Surname = Text("Surname", 500),
                FatherId = Integer("FatherId"), MotherId = Integer("MotherId"), YearStart = year, YearEnd = year,
                Location = Text("BirthLocation"), Lat = Coordinate("Lat", 90), Lng = Coordinate("Long", 180),
                SubTreeName = tree, CmAmount = CmAmount(), Lineage = Text("Lineage", 100), SegInfo = Text("SegInfo", 100),
                Source = Text("Source", 100), SubGroup = Text("SubGroup", 100),
                // Defaults for fields that have no CSV equivalent.
                Origin = tree, AltLocation = "", AltLocationDesc = "", LinkedLocations = Text("BirthLocation"),
                LocationsCached = Text("Lat").Length > 0 && Text("Long").Length > 0
            };
        }
        if (headers == null) throw new CsvImportException(1, "The CSV is empty.");
    }

    private static async IAsyncEnumerable<string[]> ReadRecordsAsync(Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true, 65536, leaveOpen: true);
        var buffer = new char[65536];
        var field = new StringBuilder();
        var fields = new List<string>();
        bool quoted = false, closedQuote = false, skipLf = false;
        int length = 0;
        long record = 1;
        while (true)
        {
            var count = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (count == 0) break;
            for (var i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var ch = buffer[i];
                if (skipLf) { skipLf = false; if (ch == '\n') continue; }
                if (++length > 65536) throw new CsvImportException(record, "A CSV record exceeds 65,536 characters.");
                if (quoted)
                {
                    if (ch == '"') { quoted = false; closedQuote = true; }
                    else field.Append(ch);
                    continue;
                }
                if (closedQuote && ch == '"')
                {
                    field.Append('"'); quoted = true; closedQuote = false; continue;
                }
                if (ch == ',' || ch == '\r' || ch == '\n')
                {
                    fields.Add(field.ToString()); field.Clear(); closedQuote = false;
                    if (ch == ',') continue;
                    if (fields.Count != 1 || fields[0].Length != 0)
                    {
                        yield return fields.ToArray();
                        record++;
                    }
                    fields.Clear(); length = 0; skipLf = ch == '\r';
                    continue;
                }
                if (closedQuote) throw new CsvImportException(record, "Unexpected character after a closing quote.");
                if (ch == '"')
                {
                    if (field.Length != 0) throw new CsvImportException(record, "A quote must occur at the beginning of a field.");
                    quoted = true;
                }
                else field.Append(ch);
            }
        }
        if (quoted) throw new CsvImportException(record, "Unterminated quoted field.");
        if (length > 0)
        {
            fields.Add(field.ToString());
            yield return fields.ToArray();
        }
    }
}
